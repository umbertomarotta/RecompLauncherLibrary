using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Playnite.SDK;

namespace RecompLauncherLibrary
{
    public class CatalogEntry
    {
        public string Id { get; set; }
        public string Game { get; set; }
        public string Name { get; set; }
        public string Released { get; set; }
        public string First { get; set; }
        public string OriginalReleased { get; set; }
        public string Icon { get; set; }
        public string Cover { get; set; }
        /// <summary>Catalog "grid" cover (not every game has one).</summary>
        public string Grid { get; set; }
        public string Hero { get; set; }
        public string Logo { get; set; }
        public string Repo { get; set; }
        public string Author { get; set; }
        public string Description { get; set; }
        public List<string> Features { get; } = new List<string>();
        public List<string> Tags { get; } = new List<string>();

        // From the "about" section
        public string IgdbUrl { get; set; }
        public string Developer { get; set; }
        public string Publisher { get; set; }
        public string Series { get; set; }
        public string Summary { get; set; }
        public double? Rating { get; set; }

        /// <summary>Sub-games of an app such as "cogbox" (entries of its "games" list, with full ids like "cogbox--gow1").</summary>
        public List<CatalogEntry> SubGames { get; } = new List<CatalogEntry>();

        /// <summary>
        /// For sub-games: the parent app's "name" (the recomp project title, e.g. "COGBox"). A sub-game's own
        /// "name" is the title of the game it runs (e.g. "Gears of War 2"). Null for regular apps.
        /// </summary>
        public string ParentName { get; set; }

        /// <summary>Catalog "origin": id of the platform the game was recompiled from (e.g. "n64"). Sub-games inherit their parent's.</summary>
        public string Origin { get; set; }

        /// <summary>Expanded <see cref="Origin"/> from the catalog's top-level "origins" list (e.g. "Nintendo 64"). Null if unknown.</summary>
        public string OriginName { get; set; }

        /// <summary>
        /// Fills every metadata field this entry lacks from its parent app. Only the identity fields
        /// (Id, Game, Name) are left alone, so a sub-game keeps its own name.
        /// </summary>
        internal void FillMissingFrom(CatalogEntry parent)
        {
            Origin = Or(Origin, parent.Origin);
            Released = Or(Released, parent.Released);
            First = Or(First, parent.First);
            OriginalReleased = Or(OriginalReleased, parent.OriginalReleased);
            Icon = Or(Icon, parent.Icon);
            Cover = Or(Cover, parent.Cover);
            Grid = Or(Grid, parent.Grid);
            Hero = Or(Hero, parent.Hero);
            Logo = Or(Logo, parent.Logo);
            Repo = Or(Repo, parent.Repo);
            Author = Or(Author, parent.Author);
            Description = Or(Description, parent.Description);
            IgdbUrl = Or(IgdbUrl, parent.IgdbUrl);
            Developer = Or(Developer, parent.Developer);
            Publisher = Or(Publisher, parent.Publisher);
            Series = Or(Series, parent.Series);
            Summary = Or(Summary, parent.Summary);
            Rating = Rating ?? parent.Rating;
            if (Features.Count == 0) Features.AddRange(parent.Features);
            if (Tags.Count == 0) Tags.AddRange(parent.Tags);
        }

        private static string Or(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    public static class CatalogClient
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        public const string CatalogUrl = "https://recomplauncher.com/pc-catalog.json";

        private static readonly object cacheLock = new object();
        private static Dictionary<string, CatalogEntry> cache;
        private static DateTime cacheTime;

        /// <summary>
        /// All catalog entries keyed by id, cached for 10 minutes. Sub-games are included under their full id
        /// (for example "cogbox--gow1") besides being listed in their parent's SubGames.
        /// Null if the catalog is unavailable.
        /// </summary>
        public static Dictionary<string, CatalogEntry> GetAllCached()
        {
            lock (cacheLock)
            {
                if (cache != null && DateTime.UtcNow - cacheTime < TimeSpan.FromMinutes(10))
                {
                    return cache;
                }
                var all = Fetch();
                if (all != null)
                {
                    cache = all;
                    cacheTime = DateTime.UtcNow;
                }
                return all ?? cache;
            }
        }

        /// <summary>Downloads the online catalog (bypassing the local copy) and caches it. Null if unavailable.</summary>
        public static Dictionary<string, CatalogEntry> GetOnline()
        {
            lock (cacheLock)
            {
                var all = Download();
                if (all != null)
                {
                    cache = all;
                    cacheTime = DateTime.UtcNow;
                }
                return all;
            }
        }

        /// <summary>Local copies kept by RecompLauncher itself, in order of preference (portable data folder first).</summary>
        public static IEnumerable<string> LocalCachePaths()
        {
            yield return Path.Combine(LibraryFile.DataDir, "cache", "pc-catalog.json");
            yield return Path.Combine(LibraryFile.AppDataDir, "cache", "pc-catalog.json");
        }

        /// <summary>
        /// Reads RecompLauncher's local catalog copy, and downloads the online catalog only if no local copy
        /// can be read. Returns null if no catalog could be read.
        /// </summary>
        private static Dictionary<string, CatalogEntry> Fetch()
        {
            return ReadLocal() ?? Download();
        }

        private static Dictionary<string, CatalogEntry> ReadLocal()
        {
            foreach (var path in LocalCachePaths().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (!File.Exists(path))
                    {
                        continue;
                    }
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs))
                    using (var reader = new JsonTextReader(sr))
                    {
                        var result = ReadApps(reader);
                        if (result.Count > 0)
                        {
                            return result;
                        }
                    }
                }
                catch (Exception e)
                {
                    logger.Warn(e, "Failed to read local RecompLauncher catalog " + path);
                }
            }
            return null;
        }

        private static Dictionary<string, CatalogEntry> Download()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) })
                using (var stream = http.GetStreamAsync(CatalogUrl).GetAwaiter().GetResult())
                using (var sr = new StreamReader(stream))
                using (var reader = new JsonTextReader(sr))
                {
                    return ReadApps(reader);
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to fetch RecompLauncher catalog");
                return null;
            }
        }

        /// <summary>
        /// Streams the (large) catalog and collects the entries of the "apps" array, sub-games included, and of the
        /// "apps_min" groups (<c>{ "apps": [...], "min": "&lt;launcher version&gt;" }</c>) that hold apps for newer
        /// launcher versions, such as "longshot". An app listed in both is taken from "apps".
        /// </summary>
        private static Dictionary<string, CatalogEntry> ReadApps(JsonTextReader reader)
        {
            var result = new Dictionary<string, CatalogEntry>(StringComparer.Ordinal);
            // The top-level "origins" list ({ "id": "n64", "name": "Nintendo 64" }) comes after the apps in the file,
            // so the names are resolved once everything has been read.
            var origins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (reader.Read())
            {
                if (reader.TokenType != JsonToken.PropertyName)
                {
                    continue;
                }

                var property = (string)reader.Value;
                if (property == "origins")
                {
                    if (reader.Read() && reader.TokenType == JsonToken.StartArray)
                    {
                        while (reader.Read() && reader.TokenType == JsonToken.StartObject)
                        {
                            var item = JObject.Load(reader);
                            var originId = item.Value<string>("id");
                            var originName = item.Value<string>("name");
                            if (!string.IsNullOrWhiteSpace(originId) && !string.IsNullOrWhiteSpace(originName))
                            {
                                origins[originId.Trim()] = originName.Trim();
                            }
                        }
                    }
                }
                else if (property == "apps")
                {
                    if (reader.Read() && reader.TokenType == JsonToken.StartArray)
                    {
                        ReadAppArray(reader, result, true);
                    }
                }
                else if (property == "apps_min")
                {
                    if (reader.Read() && reader.TokenType == JsonToken.StartArray)
                    {
                        while (reader.Read() && reader.TokenType == JsonToken.StartObject)
                        {
                            ReadMinGroup(reader, result);
                        }
                    }
                }
                else
                {
                    reader.Skip();
                }
            }

            foreach (var entry in result.Values)
            {
                if (!string.IsNullOrWhiteSpace(entry.Origin) && origins.TryGetValue(entry.Origin.Trim(), out var expanded))
                {
                    entry.OriginName = expanded;
                }
            }
            return result;
        }

        /// <summary>Reads one "apps_min" group, positioned on its StartObject, and collects the apps of its "apps" array.</summary>
        private static void ReadMinGroup(JsonTextReader reader, Dictionary<string, CatalogEntry> result)
        {
            var depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.TokenType == JsonToken.EndObject && reader.Depth == depth)
                {
                    return;
                }
                if (reader.TokenType != JsonToken.PropertyName)
                {
                    continue;
                }

                if ((string)reader.Value == "apps")
                {
                    if (reader.Read() && reader.TokenType == JsonToken.StartArray)
                    {
                        ReadAppArray(reader, result, false);
                    }
                }
                else
                {
                    reader.Skip();
                }
            }
        }

        /// <summary>
        /// Reads app objects from an array, positioned on its StartArray. With <paramref name="overwrite"/> false,
        /// apps whose id is already in <paramref name="result"/> are skipped.
        /// </summary>
        private static void ReadAppArray(JsonTextReader reader, Dictionary<string, CatalogEntry> result, bool overwrite)
        {
            while (reader.Read() && reader.TokenType == JsonToken.StartObject)
            {
                var app = JObject.Load(reader);
                var id = app.Value<string>("id");
                if (id == null || (!overwrite && result.ContainsKey(id)))
                {
                    continue;
                }

                var entry = ParseEntry(app, id);
                var subGames = app["games"] as JArray;
                if (subGames != null)
                {
                    foreach (var item in subGames.OfType<JObject>())
                    {
                        var subId = item.Value<string>("id");
                        if (string.IsNullOrEmpty(subId))
                        {
                            continue;
                        }
                        // Sub-games may have little or no metadata: whatever they lack comes from the parent app.
                        var sub = ParseEntry(item, id + LibraryFile.SubGameSeparator + subId);
                        sub.FillMissingFrom(entry);
                        sub.ParentName = entry.Name;
                        entry.SubGames.Add(sub);
                        result[sub.Id] = sub;
                    }
                }
                result[id] = entry;
            }
        }

        private static CatalogEntry ParseEntry(JObject o, string id)
        {
            var about = o["about"] as JObject;
            var entry = new CatalogEntry
            {
                Id = id,
                Game = o.Value<string>("game"),
                Name = o.Value<string>("name"),
                Origin = o.Value<string>("origin"),
                Released = o.Value<string>("released"),
                First = o.Value<string>("first"),
                OriginalReleased = about?.Value<string>("released"),
                Icon = o.Value<string>("icon"),
                Cover = o.Value<string>("cover"),
                Grid = o.Value<string>("grid"),
                Hero = o.Value<string>("hero"),
                Logo = o.Value<string>("logo"),
                Repo = o.Value<string>("repo"),
                Author = o.Value<string>("author"),
                Description = o.Value<string>("description"),
                IgdbUrl = about?.Value<string>("url"),
                Developer = about?.Value<string>("developer"),
                Publisher = about?.Value<string>("publisher"),
                Series = about?.Value<string>("series"),
                Summary = about?.Value<string>("summary"),
                Rating = about == null ? null : (double?)about["rating"]
            };
            ReadStrings(o["features"] as JArray, entry.Features);
            ReadStrings(o["tags"] as JArray, entry.Tags);
            return entry;
        }

        private static void ReadStrings(JArray array, List<string> target)
        {
            if (array == null)
            {
                return;
            }
            target.AddRange(array
                .Where(f => f.Type == JTokenType.String)
                .Select(f => f.Value<string>().Trim())
                .Where(f => f.Length > 0));
        }
    }
}
