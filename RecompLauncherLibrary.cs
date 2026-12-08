using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;

namespace RecompLauncherLibrary
{
    public class RecompLauncherLibrary : LibraryPlugin
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private RecompLauncherLibrarySettingsViewModel SettingsVm { get; }
        private RecompLauncherLibrarySettings Settings => SettingsVm.Settings;
        internal RecompLauncherLibrarySettings LauncherSettings => SettingsVm.Settings;

        public override LibraryClient Client { get; }

        // Saved ids seen during the last successful GetGames; null if library.json could not be read.
        private List<string> lastSavedIds;

        public override Guid Id { get; } = Guid.Parse("223e27df-6997-401f-b6b7-28bd63a20ed8");
        public override string Name => "RecompLauncher";

        public override string LibraryIcon { get; } =
            System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(RecompLauncherLibrary).Assembly.Location), "icon.png");

        public RecompLauncherLibrary(IPlayniteAPI api) : base(api)
        {
            SettingsVm = new RecompLauncherLibrarySettingsViewModel(this);
            LibraryFile.LauncherDir = () => SettingsVm.Settings.ResolvedLocation;
            Client = new RecompLauncherClient(this);
            Properties = new LibraryPluginProperties
            {
                CanShutdownClient = false,
                HasSettings = true
            };
        }

        public override ISettings GetSettings(bool firstRunSettings) => SettingsVm;

        public override UserControl GetSettingsView(bool firstRunSettings) => new RecompLauncherLibrarySettingsView();

        // ---------------------------------------------------------------- import

        public override IEnumerable<GameMetadata> GetGames(LibraryGetGamesArgs args)
        {
            var games = new List<GameMetadata>();

            var lib = LibraryFile.Read();
            if (lib == null)
            {
                lastSavedIds = null; // never prompt for removals based on an unreadable file
                return games;
            }
            lastSavedIds = lib.Saved.ToList();

            var existingGames = PlayniteApi.Database.Games
                .Where(g => g.PluginId == Id)
                .GroupBy(g => g.GameId)
                .ToDictionary(g => g.Key, g => g.First().Name);

            var catalog = CatalogClient.GetAllCached();
            if (catalog == null)
            {
                logger.Warn("Catalog unavailable, new RecompLauncher games will be added on the next update.");
            }

            // The local catalog copy may be older than the library: if a game that is not in Playnite yet
            // is missing from it, try the online catalog.
            if (catalog != null)
            {
                var unknown = lib.Saved.Any(id => !catalog.ContainsKey(id) && !existingGames.Keys.Any(k => LibraryFile.BaseId(k) == id));
                if (unknown)
                {
                    catalog = CatalogClient.GetOnline() ?? catalog;
                }
            }

            foreach (var appId in lib.Saved)
            {
                // Apps with sub-games (such as "cogbox") become one Playnite game per sub-game, never the app itself.
                var gameIds = new List<string>();
                if (catalog != null && catalog.TryGetValue(appId, out var app) && app.SubGames.Count > 0)
                {
                    gameIds.AddRange(app.SubGames.Select(s => s.Id));
                }
                foreach (var existingId in existingGames.Keys)
                {
                    if (LibraryFile.BaseId(existingId) == appId && !gameIds.Contains(existingId))
                    {
                        gameIds.Add(existingId);
                    }
                }
                if (gameIds.Count == 0)
                {
                    gameIds.Add(appId);
                }

                var installed = lib.Installed.TryGetValue(appId, out var path);
                foreach (var gameId in gameIds)
                {
                    var meta = new GameMetadata
                    {
                        GameId = gameId,
                        Source = new MetadataNameProperty("RecompLauncher"),
                        Platforms = new HashSet<MetadataProperty> { new MetadataSpecProperty("pc_windows") },
                        IsInstalled = installed,
                        InstallDirectory = installed && !string.IsNullOrEmpty(path) ? path : null
                    };

                    if (existingGames.TryGetValue(gameId, out var existingName))
                    {
                        meta.Name = existingName;
                    }
                    else
                    {
                        if (catalog == null)
                        {
                            continue;
                        }
                        FillFromCatalog(meta, gameId, catalog.TryGetValue(gameId, out var entry) ? entry : null, Settings);
                    }

                    games.Add(meta);
                }
            }

            return games;
        }

        /// <summary>
        /// Builds the Playnite name from the catalog "game" (original game) and "name" (recomp project) fields.
        /// A sub-game without its own "game" (e.g. cogbox's "Gears of War 2") uses its "name" as the game and
        /// the parent app's "name" (e.g. "COGBox") as the project; since the project name alone would be the same
        /// for every sub-game, the "name" format falls back to "name" ("game") for them. When one field is missing
        /// the other is used alone, and when both are identical the value is not repeated in parentheses.
        /// Falls back to the id when both are missing.
        /// </summary>
        internal static string BuildName(string id, CatalogEntry entry, GameNameFormat format)
        {
            var game = entry?.Game?.Trim();
            var name = entry?.Name?.Trim();
            if (entry != null && !string.IsNullOrEmpty(entry.ParentName) && string.IsNullOrEmpty(game))
            {
                game = name;
                name = entry.ParentName.Trim();
                if (format == GameNameFormat.Name) format = GameNameFormat.NameThenGame;
            }
            if (format == GameNameFormat.GameThenOrigin)
            {
                // Same game title as the "game" format ("name" when there is no "game"), then the expanded origin.
                var title = !string.IsNullOrEmpty(game) ? game : name;
                if (string.IsNullOrEmpty(title)) return id;
                var origin = entry?.OriginName?.Trim();
                return string.IsNullOrEmpty(origin) ? title : $"{title} ({origin})";
            }

            var hasGame = !string.IsNullOrEmpty(game);
            var hasName = !string.IsNullOrEmpty(name);

            if (!hasGame && !hasName) return id;
            if (!hasName) return game;
            if (!hasGame) return name;
            if (string.Equals(game, name, StringComparison.OrdinalIgnoreCase)) return game;

            switch (format)
            {
                case GameNameFormat.Name: return name;
                case GameNameFormat.NameThenGame: return $"{name} ({game})";
                case GameNameFormat.GameThenName: return $"{game} ({name})";
                default: return game;
            }
        }

        internal static void FillFromCatalog(GameMetadata meta, string id, CatalogEntry entry, RecompLauncherLibrarySettings settings)
        {
            var dateSource = settings.ReleaseDateSource;
            meta.Name = BuildName(id, entry, settings.NameFormat);

            meta.Links = new List<Link>
            {
                new Link("RecompLauncher Website", "https://recomplauncher.com/game/" + id),
                new Link("Open in RecompLauncher", "recomplauncher://game/" + id)
            };

            if (entry == null)
            {
                return;
            }

            var chosen = dateSource == ReleaseDateSource.FirstRelease ? entry.First
                       : dateSource == ReleaseDateSource.Original ? entry.OriginalReleased
                       : entry.Released;
            // Sub-games have no "released" and use their parent's "first" instead; apps always have "released".
            var releaseDate = ParseDate(chosen) ?? ParseDate(entry.Released) ?? ParseDate(entry.First) ?? ParseDate(entry.OriginalReleased);
            if (releaseDate.HasValue)
            {
                meta.ReleaseDate = new ReleaseDate(releaseDate.Value);
            }
            if (!string.IsNullOrWhiteSpace(entry.Repo))
            {
                meta.Links.Add(new Link("GitHub Page", "https://github.com/" + entry.Repo.Trim().Trim('/')));
            }
            if (!string.IsNullOrWhiteSpace(entry.IgdbUrl))
            {
                meta.Links.Add(new Link("IGDB", entry.IgdbUrl));
            }

            // "description" first; fall back to the IGDB summary when it is empty.
            var description = !string.IsNullOrWhiteSpace(entry.Description) ? entry.Description : entry.Summary;
            if (!string.IsNullOrWhiteSpace(description)) meta.Description = description;

            // about.developer (IGDB) plus the catalog author as an additional developer.
            var developers = ToProperties(entry.Developer);
            var author = entry.Author?.Trim();
            if (!string.IsNullOrEmpty(author))
            {
                if (developers == null)
                {
                    developers = new HashSet<MetadataProperty>();
                }
                if (!developers.OfType<MetadataNameProperty>().Any(d => string.Equals(d.Name, author, StringComparison.OrdinalIgnoreCase)))
                {
                    developers.Add(new MetadataNameProperty(author));
                }
            }
            if (developers != null) meta.Developers = developers;
            var publishers = ToProperties(CleanPublisher(entry.Publisher));
            if (publishers != null) meta.Publishers = publishers;
            var features = settings.FeaturesSource == FeaturesSource.Tags ? entry.Tags : entry.Features;
            if (features.Count > 0)
            {
                meta.Features = new HashSet<MetadataProperty>(
                    features.Distinct(StringComparer.OrdinalIgnoreCase).Select(f => (MetadataProperty)new MetadataNameProperty(f)));
            }
            var series = ToProperties(entry.Series, false);
            if (series != null) meta.Series = series;

            if (entry.Rating.HasValue)
            {
                meta.CommunityScore = (int)Math.Round(Math.Max(0, Math.Min(100, entry.Rating.Value)));
            }

            if (!string.IsNullOrEmpty(entry.Icon)) meta.Icon = new MetadataFile(entry.Icon);
            // The preferred cover, or the other one when the game doesn't have it.
            var cover = settings.PreferredCover == CoverSource.Grid
                ? (!string.IsNullOrEmpty(entry.Grid) ? entry.Grid : entry.Cover)
                : (!string.IsNullOrEmpty(entry.Cover) ? entry.Cover : entry.Grid);
            if (!string.IsNullOrEmpty(cover)) meta.CoverImage = new MetadataFile(cover);
            if (!string.IsNullOrEmpty(entry.Hero)) meta.BackgroundImage = new MetadataFile(entry.Hero);
        }

        private static DateTime? ParseDate(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }
            if (DateTime.TryParseExact(value.Trim(), new[] { "yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm:ss'Z'" },
                    CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date))
            {
                return date.Date;
            }
            return null;
        }

        /// <summary>Drops "Inc." and "Ltd." from publisher names ("Foo Co., Ltd., Bar, Inc." gives "Foo Co., Bar").</summary>
        private static string CleanPublisher(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
            return System.Text.RegularExpressions.Regex.Replace(
                value, @"\s*,?\s*\b(?:Inc|Ltd)\b\.?", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        private static HashSet<MetadataProperty> ToProperties(string value, bool split = true)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }
            var names = split ? value.Split(',') : new[] { value };
            var set = new HashSet<MetadataProperty>(
                names.Select(n => n.Trim()).Where(n => n.Length > 0).Select(n => (MetadataProperty)new MetadataNameProperty(n)));
            return set.Count > 0 ? set : null;
        }

        public override LibraryMetadataProvider GetMetadataDownloader() => new RecompLauncherMetadataProvider(this);

        // ---------------------------------------------------------------- removed games

        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args)
        {
            DownloadMissingExtraMetadata();
            SyncLauncherLinks(null);

            var saved = lastSavedIds;
            if (saved == null)
            {
                return;
            }

            var savedSet = new HashSet<string>(saved, StringComparer.Ordinal);

            // Games that came back no longer need to be remembered as "keep".
            var changed = Settings.IgnoredRemovals.RemoveAll(id => savedSet.Contains(LibraryFile.BaseId(id))) > 0;

            var removed = PlayniteApi.Database.Games
                .Where(g => g.PluginId == Id && !savedSet.Contains(LibraryFile.BaseId(g.GameId)) && !Settings.IgnoredRemovals.Contains(g.GameId))
                .ToList();

            if (removed.Count > 0)
            {
                PlayniteApi.MainView.UIDispatcher.Invoke(() =>
                {
                    foreach (var game in removed)
                    {
                        var answer = PlayniteApi.Dialogs.ShowMessage(
                            $"\"{game.Name}\" was removed from RecompLauncher.\n\nDo you want to remove it from Playnite as well?",
                            "RecompLauncher",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question);

                        if (answer == MessageBoxResult.Yes)
                        {
                            PlayniteApi.Database.Games.Remove(game);
                        }
                        else
                        {
                            Settings.IgnoredRemovals.Add(game.GameId);
                            changed = true;
                        }
                    }
                });
            }

            if (changed)
            {
                SavePluginSettings(Settings);
            }
        }

        // ---------------------------------------------------------------- extra metadata (logo, covers)

        /// <summary>
        /// Saves ExtraMetadata\games\&lt;id&gt;\Logo.png (catalog "logo"), Vertical.png ("cover") and Cover.png ("grid")
        /// for every game, overwriting existing files.
        /// </summary>
        private void DownloadMissingExtraMetadata()
        {
            try
            {
                var baseDir = System.IO.Path.Combine(PlayniteApi.Paths.ConfigurationPath, "ExtraMetadata", "games");
                var games = PlayniteApi.Database.Games
                    .Where(g => g.PluginId == Id)
                    .Select(g => new { g.GameId, Dir = System.IO.Path.Combine(baseDir, g.Id.ToString()) })
                    .ToList();
                if (games.Count == 0)
                {
                    return;
                }

                System.Threading.Tasks.Task.Run(() =>
                {
                    var catalog = CatalogClient.GetAllCached();
                    if (catalog == null)
                    {
                        logger.Warn("Catalog unavailable, logos and covers will be downloaded on the next update.");
                        return;
                    }
                    foreach (var game in games)
                    {
                        if (!catalog.TryGetValue(game.GameId, out var entry))
                        {
                            continue;
                        }
                        foreach (var file in ExtraFiles)
                        {
                            var url = file.GetUrl(entry);
                            if (!string.IsNullOrEmpty(url))
                            {
                                ExtraMetadataDownloader.Download(url, game.Dir, file.FileName);
                            }
                        }
                    }
                });
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to schedule logo and cover downloads");
            }
        }

        private class ExtraFile
        {
            public string FileName;
            public Func<CatalogEntry, string> GetUrl;
        }

        private static readonly List<ExtraFile> ExtraFiles = new List<ExtraFile>
        {
            new ExtraFile { FileName = "Logo.png", GetUrl = e => e.Logo },
            new ExtraFile { FileName = "Vertical.png", GetUrl = e => e.Cover },
            new ExtraFile { FileName = "Cover.png", GetUrl = e => e.Grid }
        };

        // ---------------------------------------------------------------- install state of sub-games

        public override void OnGameInstalled(OnGameInstalledEventArgs args)
        {
            SyncSiblings(args.Game, true);
        }

        public override void OnGameUninstalled(OnGameUninstalledEventArgs args)
        {
            SyncSiblings(args.Game, false);
        }

        /// <summary>
        /// Sub-games of one app (cogbox--gow1, cogbox--gow2, ...) are installed together: mirror the install state
        /// of the game that was just installed or uninstalled to its siblings, then refresh their launcher links.
        /// </summary>
        private void SyncSiblings(Game game, bool installed)
        {
            try
            {
                if (game == null || game.PluginId != Id)
                {
                    return;
                }

                var app = LibraryFile.BaseId(game.GameId);
                string path = null;
                if (installed)
                {
                    path = !string.IsNullOrEmpty(game.InstallDirectory)
                        ? game.InstallDirectory
                        : LibraryFile.Read()?.GetInstallPath(game.GameId);
                }

                var siblings = PlayniteApi.Database.Games
                    .Where(g => g.PluginId == Id && g.Id != game.Id && LibraryFile.BaseId(g.GameId) == app)
                    .ToList();
                foreach (var sibling in siblings)
                {
                    var directory = installed ? path : null;
                    if (sibling.IsInstalled == installed && (!installed || sibling.InstallDirectory == directory))
                    {
                        continue;
                    }
                    sibling.IsInstalled = installed;
                    sibling.InstallDirectory = directory;
                    PlayniteApi.Database.Games.Update(sibling);
                }

                SyncLauncherLinks(app);
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to sync sub-game install state");
            }
        }

        /// <summary>
        /// Points each game's "Open in RecompLauncher" link at the id RecompLauncher uses: the id from the install
        /// folder's recomplauncher.json while installed, the catalog id otherwise.
        /// </summary>
        private void SyncLauncherLinks(string appId)
        {
            try
            {
                var games = PlayniteApi.Database.Games
                    .Where(g => g.PluginId == Id && (appId == null || LibraryFile.BaseId(g.GameId) == appId))
                    .ToList();
                foreach (var game in games)
                {
                    var index = game.Links == null ? -1 : game.Links.ToList().FindIndex(l => l.Name == "Open in RecompLauncher");
                    if (index < 0)
                    {
                        continue;
                    }

                    var desired = "recomplauncher://game/" + LauncherManifest.ResolveLauncherId(game);
                    if (game.Links[index].Url != desired)
                    {
                        game.Links[index] = new Link("Open in RecompLauncher", desired);
                        PlayniteApi.Database.Games.Update(game);
                    }
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to update RecompLauncher links");
            }
        }

        // ---------------------------------------------------------------- launching RecompLauncher

        /// <summary>True when Playnite runs in fullscreen mode (controller / TV use).</summary>
        internal bool IsFullscreen => PlayniteApi.ApplicationInfo.Mode == ApplicationMode.Fullscreen;

        /// <summary>Starts recomplauncher.exe from its folder, optionally in big screen mode (--bigpicture).</summary>
        internal bool StartLauncher(bool bigPicture)
        {
            var settings = LauncherSettings;
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(settings.LauncherExe)
                {
                    Arguments = bigPicture ? "--bigpicture" : string.Empty,
                    WorkingDirectory = settings.ResolvedLocation,
                    UseShellExecute = false
                });
                return true;
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to start RecompLauncher");
                return false;
            }
        }

        // ---------------------------------------------------------------- actions

        public override IEnumerable<InstallController> GetInstallActions(GetInstallActionsArgs args)
        {
            if (args.Game.PluginId != Id) yield break;
            yield return new RecompInstallController(args.Game, this);
        }

        public override IEnumerable<UninstallController> GetUninstallActions(GetUninstallActionsArgs args)
        {
            if (args.Game.PluginId != Id) yield break;
            yield return new RecompUninstallController(args.Game, this);
        }

        public override IEnumerable<PlayController> GetPlayActions(GetPlayActionsArgs args)
        {
            if (args.Game.PluginId != Id) yield break;
            yield return new AutomaticPlayController(args.Game)
            {
                Name = "Play with RecompLauncher",
                Type = AutomaticPlayActionType.File,
                Path = Settings.LauncherExe,
                Arguments = "--play " + LauncherManifest.ResolveLauncherId(args.Game),
                WorkingDir = Settings.ResolvedLocation
            };
        }
    }
}
