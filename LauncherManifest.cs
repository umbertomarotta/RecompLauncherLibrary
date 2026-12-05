using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace RecompLauncherLibrary
{
    /// <summary>
    /// Reads the recomplauncher.json some apps (such as COGBox) ship in their install folder. Its "games" list can use
    /// different sub-game ids than the catalog, e.g. catalog "cogbox--gowj" is "cogbox--judgment" for the launcher.
    /// </summary>
    public static class LauncherManifest
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        public class SubGame
        {
            public string Id { get; set; }
            public string Name { get; set; }
        }

        /// <summary>The "games" list of install folder's recomplauncher.json, or null if there is none.</summary>
        public static List<SubGame> ReadGames(string installDir)
        {
            if (string.IsNullOrWhiteSpace(installDir))
            {
                return null;
            }
            try
            {
                var path = Path.Combine(installDir, "recomplauncher.json");
                if (!File.Exists(path))
                {
                    return null;
                }
                JObject root;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                using (var jr = new JsonTextReader(sr))
                {
                    root = JObject.Load(jr);
                }

                var games = (root["games"] as JArray)?.OfType<JObject>()
                    .Select(g => new SubGame { Id = g.Value<string>("id"), Name = g.Value<string>("name") })
                    .Where(g => !string.IsNullOrEmpty(g.Id))
                    .ToList();
                return games != null && games.Count > 0 ? games : null;
            }
            catch (Exception e)
            {
                logger.Warn(e, "Failed to read recomplauncher.json in " + installDir);
                return null;
            }
        }

        /// <summary>
        /// The full id RecompLauncher uses for this game ("cogbox--judgment" for "cogbox--gowj"). It is the Playnite
        /// game id unless the game is an installed sub-game whose install folder has a recomplauncher.json that
        /// names it differently.
        /// </summary>
        public static string ResolveLauncherId(Game game)
        {
            var gameId = game.GameId;
            if (!game.IsInstalled || gameId == null || LibraryFile.BaseId(gameId) == gameId)
            {
                return gameId;
            }

            var games = ReadGames(game.InstallDirectory);
            if (games == null)
            {
                return gameId;
            }

            var app = LibraryFile.BaseId(gameId);
            var subId = gameId.Substring(app.Length + LibraryFile.SubGameSeparator.Length);

            // 1. Same id already.
            if (games.Any(g => g.Id == subId))
            {
                return gameId;
            }

            // 2. Match by name: the Playnite name first (no catalog needed), then the catalog name.
            var match = FindByName(games, game.Name);
            if (match == null)
            {
                var catalog = CatalogClient.GetAllCached();
                if (catalog != null && catalog.TryGetValue(gameId, out var entry))
                {
                    match = FindByName(games, entry.Name);
                }

                // 3. Same position in the list, when both lists have the same length.
                if (match == null && catalog != null && catalog.TryGetValue(app, out var parent)
                    && parent.SubGames.Count == games.Count)
                {
                    var index = parent.SubGames.FindIndex(s => s.Id == gameId);
                    if (index >= 0)
                    {
                        match = games[index];
                    }
                }
            }

            return match != null ? app + LibraryFile.SubGameSeparator + match.Id : gameId;
        }

        private static SubGame FindByName(List<SubGame> games, string name)
        {
            var wanted = Normalize(name);
            return wanted.Length == 0 ? null : games.FirstOrDefault(g => Normalize(g.Name) == wanted);
        }

        private static string Normalize(string name)
        {
            return string.IsNullOrWhiteSpace(name)
                ? string.Empty
                : string.Join(" ", name.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        }
    }
}
