using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;

namespace RecompLauncherLibrary
{
    /// <summary>Lets Playnite's "Download Metadata" use the RecompLauncher catalog for RecompLauncher games.</summary>
    public class RecompLauncherMetadataProvider : LibraryMetadataProvider
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private readonly RecompLauncherLibrary plugin;

        public RecompLauncherMetadataProvider(RecompLauncherLibrary plugin)
        {
            this.plugin = plugin;
        }

        public override GameMetadata GetMetadata(Game game)
        {
            logger.Info($"RecompLauncher metadata requested for '{game?.Name}' (GameId={game?.GameId})");
            var meta = new GameMetadata();
            var catalog = CatalogClient.GetAllCached();
            if (catalog == null)
            {
                logger.Warn("RecompLauncher catalog unavailable, returning no metadata for " + game.GameId);
                return meta;
            }

            if (!catalog.TryGetValue(game.GameId, out var entry))
            {
                logger.Warn($"'{game.GameId}' not found in RecompLauncher catalog ({catalog.Count} entries loaded)");
                return meta;
            }

            RecompLauncherLibrary.FillFromCatalog(meta, game.GameId, entry, plugin.LauncherSettings);
            logger.Info($"RecompLauncher metadata for {game.GameId}: cover={entry.Cover}, grid={entry.Grid}, icon={entry.Icon}, hero={entry.Hero}");
            return meta;
        }
    }
}
