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

            var existing = PlayniteApi.Database.Games
                .Where(g => g.PluginId == Id)
                .GroupBy(g => g.GameId)
                .ToDictionary(g => g.Key, g => g.First().Name);

            var newIds = lib.Saved.Where(id => !existing.ContainsKey(id)).ToList();
            Dictionary<string, CatalogEntry> catalog = null;
            if (newIds.Count > 0)
            {
                catalog = CatalogClient.Fetch(newIds);
                if (catalog == null)
                {
                    logger.Warn("Catalog unavailable, new RecompLauncher games will be added on the next update.");
                }
            }

            foreach (var id in lib.Saved)
            {
                var installed = lib.Installed.TryGetValue(id, out var path);
                var meta = new GameMetadata
                {
                    GameId = id,
                    Source = new MetadataNameProperty("RecompLauncher"),
                    Platforms = new HashSet<MetadataProperty> { new MetadataSpecProperty("pc_windows") },
                    IsInstalled = installed,
                    InstallDirectory = installed && !string.IsNullOrEmpty(path) ? path : null
                };

                if (existing.TryGetValue(id, out var existingName))
                {
                    meta.Name = existingName;
                }
                else
                {
                    if (catalog == null)
                    {
                        continue;
                    }
                    FillFromCatalog(meta, id, catalog.TryGetValue(id, out var entry) ? entry : null, Settings.ReleaseDateSource);
                }

                games.Add(meta);
            }

            return games;
        }

        internal static void FillFromCatalog(GameMetadata meta, string id, CatalogEntry entry, ReleaseDateSource dateSource)
        {
            meta.Name = !string.IsNullOrWhiteSpace(entry?.Game) ? entry.Game
                      : !string.IsNullOrWhiteSpace(entry?.Name) ? entry.Name
                      : id;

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
            var releaseDate = ParseDate(chosen) ?? ParseDate(entry.Released);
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
            var publishers = ToProperties(entry.Publisher);
            if (publishers != null) meta.Publishers = publishers;
            var series = ToProperties(entry.Series, false);
            if (series != null) meta.Series = series;

            if (entry.Rating.HasValue)
            {
                meta.CommunityScore = (int)Math.Round(Math.Max(0, Math.Min(100, entry.Rating.Value)));
            }

            if (!string.IsNullOrEmpty(entry.Icon)) meta.Icon = new MetadataFile(entry.Icon);
            if (!string.IsNullOrEmpty(entry.Cover)) meta.CoverImage = new MetadataFile(entry.Cover);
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
            DownloadMissingLogos();

            var saved = lastSavedIds;
            if (saved == null)
            {
                return;
            }

            var savedSet = new HashSet<string>(saved, StringComparer.Ordinal);

            // Games that came back no longer need to be remembered as "keep".
            var changed = Settings.IgnoredRemovals.RemoveAll(savedSet.Contains) > 0;

            var removed = PlayniteApi.Database.Games
                .Where(g => g.PluginId == Id && !savedSet.Contains(g.GameId) && !Settings.IgnoredRemovals.Contains(g.GameId))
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

        // ---------------------------------------------------------------- logos

        /// <summary>Saves catalog logos as ExtraMetadata\games\&lt;id&gt;\Logo.png for games that don't have one yet.</summary>
        private void DownloadMissingLogos()
        {
            try
            {
                var baseDir = System.IO.Path.Combine(PlayniteApi.Paths.ConfigurationPath, "ExtraMetadata", "games");
                var missing = PlayniteApi.Database.Games
                    .Where(g => g.PluginId == Id)
                    .Select(g => new { g.GameId, Dir = System.IO.Path.Combine(baseDir, g.Id.ToString()) })
                    .Where(g => !System.IO.File.Exists(System.IO.Path.Combine(g.Dir, "Logo.png")))
                    .ToList();
                if (missing.Count == 0)
                {
                    return;
                }

                System.Threading.Tasks.Task.Run(() =>
                {
                    var catalog = CatalogClient.GetAllCached();
                    if (catalog == null)
                    {
                        logger.Warn("Catalog unavailable, logos will be downloaded on the next update.");
                        return;
                    }
                    foreach (var game in missing)
                    {
                        if (catalog.TryGetValue(game.GameId, out var entry) && !string.IsNullOrEmpty(entry.Logo))
                        {
                            LogoDownloader.Download(entry.Logo, game.Dir);
                        }
                    }
                });
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to schedule logo downloads");
            }
        }

        // ---------------------------------------------------------------- actions

        public override IEnumerable<InstallController> GetInstallActions(GetInstallActionsArgs args)
        {
            if (args.Game.PluginId != Id) yield break;
            yield return new RecompInstallController(args.Game);
        }

        public override IEnumerable<UninstallController> GetUninstallActions(GetUninstallActionsArgs args)
        {
            if (args.Game.PluginId != Id) yield break;
            yield return new RecompUninstallController(args.Game);
        }

        public override IEnumerable<PlayController> GetPlayActions(GetPlayActionsArgs args)
        {
            if (args.Game.PluginId != Id) yield break;
            yield return new AutomaticPlayController(args.Game)
            {
                Name = "Play with RecompLauncher",
                Type = AutomaticPlayActionType.File,
                Path = Settings.LauncherExe,
                Arguments = "--play " + args.Game.GameId,
                WorkingDir = Settings.ResolvedLocation
            };
        }
    }
}
