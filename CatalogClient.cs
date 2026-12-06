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
        public string Hero { get; set; }
        public string Logo { get; set; }
        public string Repo { get; set; }
        public string Author { get; set; }
        public string Description { get; set; }
        public List<string> Features { get; } = new List<string>();

        // From the "about" section
        public string IgdbUrl { get; set; }
        public string Developer { get; set; }
        public string Publisher { get; set; }
        public string Series { get; set; }
        public string Summary { get; set; }
        public double? Rating { get; set; }

        /// <summary>Sub-games of an app such as "cogbox" (entries of its "games" list, with full ids like "cogbox--gow1").</summary>
        public List<CatalogEntry> SubGames { get; } = new List<CatalogEntry>();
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

        /// <summary>Streams the (large) catalog and collects the entries of the "apps" array, sub-games included.</summary>
        private static Dictionary<string, CatalogEntry> ReadApps(JsonTextReader reader)
        {
            var result = new Dictionary<string, CatalogEntry>(StringComparer.Ordinal);
            while (reader.Read())
            {
                if (reader.TokenType != JsonToken.PropertyName || (string)reader.Value != "apps")
                {
                    continue;
                }

                reader.Read(); // StartArray
                while (reader.Read() && reader.TokenType == JsonToken.StartObject)
                {
                    var app = JObject.Load(reader);
                    var id = app.Value<string>("id");
                    if (id == null)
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
                            // Metadata comes from the sub-game item, except icon, GitHub repo and author,
                            // which are taken from the parent app (as are features and the release dates).
                            var sub = ParseEntry(item, id + LibraryFile.SubGameSeparator + subId);
                            if (string.IsNullOrEmpty(sub.Icon)) sub.Icon = entry.Icon;
                            if (string.IsNullOrEmpty(sub.Repo)) sub.Repo = entry.Repo;
                            if (string.IsNullOrEmpty(sub.Author)) sub.Author = entry.Author;
                            if (sub.Features.Count == 0) sub.Features.AddRange(entry.Features);
                            if (string.IsNullOrEmpty(sub.First)) sub.First = entry.First;
                            if (string.IsNullOrEmpty(sub.Released)) sub.Released = entry.Released;
                            entry.SubGames.Add(sub);
                            result[sub.Id] = sub;
                        }
                    }
                    result[id] = entry;
                }
                break;
            }
            return result;
        }

        private static CatalogEntry ParseEntry(JObject o, string id)
        {
            var about = o["about"] as JObject;
            var entry = new CatalogEntry
            {
                Id = id,
                Game = o.Value<string>("game"),
                Name = o.Value<string>("name"),
                Released = o.Value<string>("released"),
                First = o.Value<string>("first"),
                OriginalReleased = about?.Value<string>("released"),
                Icon = o.Value<string>("icon"),
                Cover = o.Value<string>("cover"),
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
            var features = o["features"] as JArray;
            if (features != null)
            {
                entry.Features.AddRange(features
                    .Where(f => f.Type == JTokenType.String)
                    .Select(f => f.Value<string>().Trim())
                    .Where(f => f.Length > 0));
            }
            return entry;
        }
    }
}
