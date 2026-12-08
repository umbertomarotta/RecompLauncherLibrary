using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;

namespace RecompLauncherLibrary
{
    internal static class LauncherUri
    {
        public static void Open(string uri)
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }

        /// <summary>
        /// Opens a RecompLauncher URI. In Playnite's fullscreen mode "?mode=bigpicture" is appended so RecompLauncher
        /// opens in big screen mode. Returns false if the URI could not be opened.
        /// </summary>
        public static bool OpenForMode(RecompLauncherLibrary plugin, string uri)
        {
            try
            {
                Open(plugin.IsFullscreen ? uri + "?mode=bigpicture" : uri);
                return true;
            }
            catch (Exception e)
            {
                LogManager.GetLogger().Error(e, "Failed to open RecompLauncher URI " + uri);
                return false;
            }
        }

        /// <summary>Polls library.json every 2 seconds until the predicate holds. Returns the matching snapshot, or null if cancelled.</summary>
        public static async Task<LibrarySnapshot> WaitFor(Func<LibrarySnapshot, bool> predicate, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                var snap = LibraryFile.Read();
                if (snap != null && predicate(snap))
                {
                    return snap;
                }
                try { await Task.Delay(2000, token).ConfigureAwait(false); }
                catch (TaskCanceledException) { return null; }
            }
            return null;
        }
    }

    public class RecompInstallController : InstallController
    {
        private readonly CancellationTokenSource cts = new CancellationTokenSource();

        private readonly RecompLauncherLibrary plugin;

        public RecompInstallController(Game game, RecompLauncherLibrary plugin) : base(game)
        {
            this.plugin = plugin;
            Name = "Install with RecompLauncher";
        }

        public override void Install(InstallActionArgs args)
        {
            var id = Game.GameId;
            Task.Run(async () =>
            {
                if (!LauncherUri.OpenForMode(plugin, "recomplauncher://install/" + LibraryFile.BaseId(id)))
                {
                    return;
                }

                var snap = await LauncherUri.WaitFor(s => s.IsInstalled(id), cts.Token).ConfigureAwait(false);
                if (snap != null)
                {
                    InvokeOnInstalled(new GameInstalledEventArgs(new GameInstallationData
                    {
                        InstallDirectory = snap.GetInstallPath(id)
                    }));
                }
            });
        }

        public override void Dispose()
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    public class RecompUninstallController : UninstallController
    {
        private readonly CancellationTokenSource cts = new CancellationTokenSource();

        private readonly RecompLauncherLibrary plugin;

        public RecompUninstallController(Game game, RecompLauncherLibrary plugin) : base(game)
        {
            this.plugin = plugin;
            Name = "Uninstall with RecompLauncher";
        }

        public override void Uninstall(UninstallActionArgs args)
        {
            var id = Game.GameId;
            Task.Run(async () =>
            {
                if (!LauncherUri.OpenForMode(plugin, "recomplauncher://uninstall/" + LibraryFile.BaseId(id)))
                {
                    return;
                }

                var snap = await LauncherUri.WaitFor(s => !s.IsInstalled(id), cts.Token).ConfigureAwait(false);
                if (snap != null)
                {
                    InvokeOnUninstalled(new GameUninstalledEventArgs());
                }
            });
        }

        public override void Dispose()
        {
            cts.Cancel();
            cts.Dispose();
        }
    }
}
