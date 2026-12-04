using System;
using System.Collections.Generic;
using System.IO;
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
        public string Description { get; set; }

        // From the "about" section
        public string IgdbUrl { get; set; }
        public string Developer { get; set; }
        public string Publisher { get; set; }
        public string Series { get; set; }
        public string Summary { get; set; }
        public double? Rating { get; set; }
    }

    public static class CatalogClient
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        public const string CatalogUrl = "https://recomplauncher.com/pc-catalog.json";

        private static readonly object cacheLock = new object();
        private static Dictionary<string, CatalogEntry> cache;
        private static DateTime cacheTime;

        /// <summary>All catalog entries, cached for 10 minutes. Null if the catalog is unavailable.</summary>
        public static Dictionary<string, CatalogEntry> GetAllCached()
        {
            lock (cacheLock)
            {
                if (cache != null && DateTime.UtcNow - cacheTime < TimeSpan.FromMinutes(10))
                {
                    return cache;
                }
                var all = Fetch(null);
                if (all != null)
                {
                    cache = all;
                    cacheTime = DateTime.UtcNow;
                }
                return all ?? cache;
            }
        }

        /// <summary>
        /// Streams the (large) catalog and returns the entries of the "apps" section matching the given ids.
        /// Returns null if the catalog could not be downloaded or parsed.
        /// </summary>
        public static Dictionary<string, CatalogEntry> Fetch(ICollection<string> ids)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var result = new Dictionary<string, CatalogEntry>(StringComparer.Ordinal);

                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) })
                using (var stream = http.GetStreamAsync(CatalogUrl).GetAwaiter().GetResult())
                using (var sr = new StreamReader(stream))
                using (var reader = new JsonTextReader(sr))
                {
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
                            var about = app["about"] as JObject;
                            if (id != null && (ids == null || ids.Contains(id)))
                            {
                                result[id] = new CatalogEntry
                                {
                                    Id = id,
                                    Game = app.Value<string>("game"),
                                    Name = app.Value<string>("name"),
                                    Released = app.Value<string>("released"),
                                    First = app.Value<string>("first"),
                                    OriginalReleased = about?.Value<string>("released"),
                                    Icon = app.Value<string>("icon"),
                                    Cover = app.Value<string>("cover"),
                                    Hero = app.Value<string>("hero"),
                                    Logo = app.Value<string>("logo"),
                                    Repo = app.Value<string>("repo"),
                                    Description = app.Value<string>("description"),
                                    IgdbUrl = about?.Value<string>("url"),
                                    Developer = about?.Value<string>("developer"),
                                    Publisher = about?.Value<string>("publisher"),
                                    Series = about?.Value<string>("series"),
                                    Summary = about?.Value<string>("summary"),
                                    Rating = about == null ? null : (double?)about["rating"]
                                };
                                if (ids != null && result.Count == ids.Count)
                                {
                                    return result; // found everything, no need to read the rest
                                }
                            }
                        }
                        break;
                    }
                }

                return result;
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to fetch RecompLauncher catalog");
                return null;
            }
        }
    }
}
