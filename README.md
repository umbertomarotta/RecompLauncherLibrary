# RecompLauncher Library for Playnite

A [Playnite](https://playnite.link) library plugin that imports the games saved in
[RecompLauncher](https://recomplauncher.com) and lets you install, uninstall and play them from Playnite.

## Features

- Imports every game saved in RecompLauncher, using the RecompLauncher game id (e.g. `2ship2harkinian`) as the Playnite game id.
- Marks games as installed or not installed, and sets the installation folder, from RecompLauncher's `library.json`.
- Asks before removing a game from Playnite when it is removed from RecompLauncher.
- Install, uninstall and play actions that drive RecompLauncher.
- Adds RecompLauncher to Playnite's **3rd Party Clients** menu.
- Provides an "Official Store" source for Playnite's **Download Metadata**.
- Downloads each game's logo into Playnite's ExtraMetadata folder.

## Requirements

- Playnite 10 (plugin SDK 6.x)
- RecompLauncher installed (default location: `%LOCALAPPDATA%\RecompLauncher\`)

## Building and installing

1. Build with Visual Studio or `dotnet build -c Release`.
2. Copy `RecompLauncherLibrary.dll`, `extension.yaml` and `icon.png` from the build output into
   `%APPDATA%\Playnite\Extensions\RecompLauncherLibrary\` (or the `Extensions` folder of a portable install).
3. Restart Playnite.

If Playnite refuses to load the plugin because of an SDK version mismatch, lower the `PlayniteSDK` version in
`RecompLauncherLibrary.csproj` to the one your Playnite ships.

## Settings

| Setting | Description |
| --- | --- |
| RecompLauncher location | Folder containing `recomplauncher.exe`. Environment variables are supported. Default: `%LOCALAPPDATA%\RecompLauncher\` |
| Release date metadata origin | Which date becomes the release date: last update (`released`), first release (`first`) or the original game (`about.released`, from IGDB). Falls back to `released` if the chosen date is missing. |

## How it works

### Library import

The plugin reads `%APPDATA%\com.recomplauncher.app\library.json`. For a portable RecompLauncher it reads
`data\library.json` beside `recomplauncher.exe` instead (in the folder set as RecompLauncher location), when that file exists:

- Saved games are read from `settings.ui.saved` (`settings.saved` is also accepted, as an object or a list of ids).
- Games listed in `installed` are marked installed, with the install folder taken from their `path` field.
- Games that are saved but not in `installed` are marked not installed.

A game is added only if it is not already in Playnite. For new games the plugin reads the `apps` section of
`cache\pc-catalog.json` in the same data folder (RecompLauncher's own copy, checked in the portable `data` folder, then `%APPDATA%\com.recomplauncher.app`), falling back to
`https://recomplauncher.com/pc-catalog.json` if the local file is missing, unreadable or lacks a requested game (streamed in both cases, because the file is large) and sets:

| Playnite field | Catalog source |
| --- | --- |
| Name | `game` (falls back to `name`, then the id) |
| Release date | `released`, `first` or `about.released`, per the setting |
| Icon / Cover / Background | `icon` / `cover` / `hero` |
| Links | RecompLauncher website (`https://recomplauncher.com/game/<id>`), `recomplauncher://game/<id>`, GitHub page from `repo`, IGDB page from `about.url` |
| Developers | `about.developer` plus `author` as an additional developer |
| Publishers / Series | `about.publisher` / `about.series` |
| Community score | `about.rating` |
| Description | `description`, or `about.summary` if empty |
| Platform | PC (Windows) |
| Source | RecompLauncher |

If the catalog cannot be downloaded, new games are skipped until the next library update. If a game is missing from
the catalog, it is added with its id as the name and the website and RecompLauncher links.

### Removed games

After each library update, games from this plugin that are no longer saved in RecompLauncher trigger a prompt asking
whether to remove them from Playnite. Answering No remembers the choice so you are not asked again. Nothing is
prompted when `library.json` is missing or unreadable.

### Actions

| Action | Behavior |
| --- | --- |
| Install | Opens `recomplauncher://install/<id>` and polls `library.json` every 2 seconds until the game is installed |
| Uninstall | Opens `recomplauncher://uninstall/<id>` and polls `library.json` every 2 seconds until the game is no longer installed |
| Play | Runs `recomplauncher.exe --play <id>` with the RecompLauncher folder as working directory |

### Metadata and logos

- **Download Metadata:** RecompLauncher appears as "Official Store" and returns the same catalog data as the import.
  Playnite's field priorities decide whether it wins over other sources such as IGDB or SteamGridDB, so reorder
  them in Playnite's metadata settings if needed.
- **Logos:** after each library update, games without a logo get their catalog `logo` saved as
  `ExtraMetadata\games\<database id>\Logo.png` under Playnite's configuration folder. Existing logos are never overwritten.

## Limitations

- Library import only applies metadata when a game is first added. Use Download Metadata to refresh existing games.
- Playnite tracks the process it starts for Play. If `recomplauncher.exe` hands the game off and exits, playtime may not be tracked correctly.
