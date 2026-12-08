using System.IO;
using Playnite.SDK;

namespace RecompLauncherLibrary
{
    /// <summary>Makes recomplauncher.exe show up in Playnite's "3rd Party Clients" menu.</summary>
    public class RecompLauncherClient : LibraryClient
    {
        private readonly RecompLauncherLibrary plugin;

        public RecompLauncherClient(RecompLauncherLibrary plugin)
        {
            this.plugin = plugin;
        }

        public override string Icon => plugin.LibraryIcon;

        public override bool IsInstalled => File.Exists(plugin.LauncherSettings.LauncherExe);

        public override void Open()
        {
            // Playnite's fullscreen mode is meant for controllers and TVs: open RecompLauncher in big screen mode.
            plugin.StartLauncher(plugin.IsFullscreen);
        }
    }
}
