using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Input;
using Playnite.SDK;
using Playnite.SDK.Data;

namespace RecompLauncherLibrary
{
    public enum ReleaseDateSource
    {
        /// <summary>Catalog "released": date of the latest release of the port.</summary>
        LastUpdate = 0,
        /// <summary>Catalog "first": date of the port's first release.</summary>
        FirstRelease = 1,
        /// <summary>Catalog "about.released": release date of the original game (IGDB).</summary>
        Original = 2
    }

    public enum CoverSource
    {
        /// <summary>Catalog "cover" (vertical cover art), falling back to "grid".</summary>
        Cover = 0,
        /// <summary>Catalog "grid", falling back to "cover" when the game has none.</summary>
        Grid = 1
    }

    public enum FeaturesSource
    {
        /// <summary>Catalog "features".</summary>
        Features = 0,
        /// <summary>Catalog "tags".</summary>
        Tags = 1
    }

    public enum GameNameFormat
    {
        /// <summary>Catalog "game": the original game's name.</summary>
        Game = 0,
        /// <summary>Catalog "name": the recomp project's title.</summary>
        Name = 1,
        /// <summary>"name" ("game"), e.g. Ship of Harkinian (The Legend of Zelda: Ocarina of Time).</summary>
        NameThenGame = 2,
        /// <summary>"game" ("name"), e.g. The Legend of Zelda: Ocarina of Time (Ship of Harkinian).</summary>
        GameThenName = 3,
        /// <summary>"game" ("origin"), e.g. The Legend of Zelda: Ocarina of Time (Nintendo 64). "origin" is the catalog's origin id expanded through its "origins" list.</summary>
        GameThenOrigin = 4
    }

    public class RecompLauncherLibrarySettings : ObservableObject
    {
        public const string DefaultLocation = @"%LOCALAPPDATA%\RecompLauncher\";

        private string launcherLocation = DefaultLocation;

        /// <summary>RecompLauncher install folder. May contain environment variables.</summary>
        public string LauncherLocation
        {
            get => launcherLocation;
            set { launcherLocation = value; OnPropertyChanged(); }
        }

        private ReleaseDateSource releaseDateSource = ReleaseDateSource.LastUpdate;

        public ReleaseDateSource ReleaseDateSource
        {
            get => releaseDateSource;
            set { releaseDateSource = value; OnPropertyChanged(); OnPropertyChanged(nameof(ReleaseDateSourceIndex)); }
        }

        /// <summary>Index used by the settings combo box.</summary>
        [DontSerialize]
        public int ReleaseDateSourceIndex
        {
            get => (int)ReleaseDateSource;
            set { ReleaseDateSource = (ReleaseDateSource)value; }
        }

        private CoverSource preferredCover = CoverSource.Cover;

        /// <summary>Which catalog image is imported as the Playnite cover.</summary>
        public CoverSource PreferredCover
        {
            get => preferredCover;
            set { preferredCover = value; OnPropertyChanged(); OnPropertyChanged(nameof(PreferredCoverIndex)); }
        }

        /// <summary>Index used by the settings combo box.</summary>
        [DontSerialize]
        public int PreferredCoverIndex
        {
            get => (int)PreferredCover;
            set { PreferredCover = (CoverSource)value; }
        }

        private FeaturesSource featuresSource = FeaturesSource.Features;

        /// <summary>Which catalog list is imported as Playnite features.</summary>
        public FeaturesSource FeaturesSource
        {
            get => featuresSource;
            set { featuresSource = value; OnPropertyChanged(); OnPropertyChanged(nameof(FeaturesSourceIndex)); }
        }

        /// <summary>Index used by the settings combo box.</summary>
        [DontSerialize]
        public int FeaturesSourceIndex
        {
            get => (int)FeaturesSource;
            set { FeaturesSource = (FeaturesSource)value; }
        }

        private GameNameFormat nameFormat = GameNameFormat.Game;

        /// <summary>How the Playnite game name is built from the catalog "game" and "name" fields.</summary>
        public GameNameFormat NameFormat
        {
            get => nameFormat;
            set { nameFormat = value; OnPropertyChanged(); OnPropertyChanged(nameof(NameFormatIndex)); }
        }

        /// <summary>Index used by the settings combo box.</summary>
        [DontSerialize]
        public int NameFormatIndex
        {
            get => (int)NameFormat;
            set { NameFormat = (GameNameFormat)value; }
        }

        /// <summary>Games the user chose to keep in Playnite although they were removed from RecompLauncher.</summary>
        public List<string> IgnoredRemovals { get; set; } = new List<string>();

        [DontSerialize]
        public string ResolvedLocation =>
            Environment.ExpandEnvironmentVariables(string.IsNullOrWhiteSpace(LauncherLocation) ? DefaultLocation : LauncherLocation.Trim());

        [DontSerialize]
        public string LauncherExe => Path.Combine(ResolvedLocation, "recomplauncher.exe");
    }

    public class RecompLauncherLibrarySettingsViewModel : ObservableObject, ISettings
    {
        private readonly RecompLauncherLibrary plugin;
        private RecompLauncherLibrarySettings editingClone;
        private RecompLauncherLibrarySettings settings;

        public RecompLauncherLibrarySettings Settings
        {
            get => settings;
            set { settings = value; OnPropertyChanged(); }
        }

        public ICommand BrowseCommand { get; }

        public RecompLauncherLibrarySettingsViewModel(RecompLauncherLibrary plugin)
        {
            this.plugin = plugin;
            Settings = plugin.LoadPluginSettings<RecompLauncherLibrarySettings>() ?? new RecompLauncherLibrarySettings();
            BrowseCommand = new SimpleCommand(() =>
            {
                var folder = plugin.PlayniteApi.Dialogs.SelectFolder();
                if (!string.IsNullOrEmpty(folder))
                {
                    Settings.LauncherLocation = folder;
                }
            });
        }

        public void BeginEdit() => editingClone = Serialization.GetClone(Settings);

        public void CancelEdit() => Settings = editingClone;

        public void EndEdit() => plugin.SavePluginSettings(Settings);

        public bool VerifySettings(out List<string> errors)
        {
            errors = new List<string>();
            return true;
        }
    }

    internal class SimpleCommand : ICommand
    {
        private readonly Action action;
        public SimpleCommand(Action action) { this.action = action; }
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object parameter) => true;
        public void Execute(object parameter) => action();
    }
}
