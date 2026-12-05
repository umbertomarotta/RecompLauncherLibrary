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
        private static readonly ILogger logger = LogManager.GetLogger();
        private readonly CancellationTokenSource cts = new CancellationTokenSource();

        public RecompInstallController(Game game) : base(game)
        {
            Name = "Install with RecompLauncher";
        }

        public override void Install(InstallActionArgs args)
        {
            var id = Game.GameId;
            try
            {
                LauncherUri.Open("recomplauncher://install/" + LibraryFile.BaseId(id));
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to open RecompLauncher install URI");
                return;
            }

            Task.Run(async () =>
            {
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
        private static readonly ILogger logger = LogManager.GetLogger();
        private readonly CancellationTokenSource cts = new CancellationTokenSource();

        public RecompUninstallController(Game game) : base(game)
        {
            Name = "Uninstall with RecompLauncher";
        }

        public override void Uninstall(UninstallActionArgs args)
        {
            var id = Game.GameId;
            try
            {
                LauncherUri.Open("recomplauncher://uninstall/" + LibraryFile.BaseId(id));
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to open RecompLauncher uninstall URI");
                return;
            }

            Task.Run(async () =>
            {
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
