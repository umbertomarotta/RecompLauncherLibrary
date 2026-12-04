using System.Diagnostics;
using System.IO;
using Playnite.SDK;

namespace RecompLauncherLibrary
{
    /// <summary>Makes recomplauncher.exe show up in Playnite's "3rd Party Clients" menu.</summary>
    public class RecompLauncherClient : LibraryClient
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private readonly RecompLauncherLibrary plugin;

        public RecompLauncherClient(RecompLauncherLibrary plugin)
        {
            this.plugin = plugin;
        }

        public override string Icon => plugin.LibraryIcon;

        public override bool IsInstalled => File.Exists(plugin.LauncherSettings.LauncherExe);

        public override void Open()
        {
            var settings = plugin.LauncherSettings;
            try
            {
                Process.Start(new ProcessStartInfo(settings.LauncherExe)
                {
                    WorkingDirectory = settings.ResolvedLocation,
                    UseShellExecute = false
                });
            }
            catch (System.Exception e)
            {
                logger.Error(e, "Failed to start RecompLauncher");
            }
        }
    }
}
