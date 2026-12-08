# RecompLauncher Library for Playnite

A [Playnite](https://playnite.link) library plugin that imports the games saved in
[RecompLauncher](https://recomplauncher.com) and lets you install, uninstall and play them from Playnite.

## Features

- Imports every game saved in RecompLauncher, using the RecompLauncher game id (e.g. `2ship2harkinian`) as the Playnite game id.
- Marks games as installed or not installed, and sets the installation folder, from RecompLauncher's `library.json`.
- Asks before removing a game from Playnite when it is removed from RecompLauncher.
- Install, uninstall and play actions that drive RecompLauncher.
- Adds RecompLauncher to Playnite's **3rd Party Clients** menu (started with `--bigpicture` when Playnite is in fullscreen mode).
- Provides an "Official Store" source for Playnite's **Download Metadata**.
- Downloads each game's logo and cover images into Playnite's ExtraMetadata folder.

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
| Game name format | How the Playnite name is built from `game` (the original game) and `name` (the recomp project): `game` (default), `name`, `name (game)`, `game (name)` or `game (origin)`, where `origin` is the catalog's `origin` id expanded through its top-level `origins` list (e.g. `n64` becomes `Nintendo 64`; no parentheses if the origin is missing or unknown). For sub-games (e.g. `cogbox--gears2`), `game` is the sub-game's own `name` and `name` is the parent app's `name`, so `name` alone would be identical for all of them and falls back to `name (game)`, e.g. `COGBox (Gears of War 2)`. If one of the two is missing the other is used alone. |
| Release date metadata origin | Which date becomes the release date: last update (`released`), first release (`first`) or the original game (`about.released`, from IGDB). Falls back to `released` if the chosen date is missing. |
| Preferred cover | Which catalog image becomes the cover: `cover` (default) or `grid`. The other one is used when the preferred one is missing. |
| Features metadata origin | Which catalog list becomes Playnite's features: `features` (default) or `tags`. |

## How it works

### Library import

The plugin reads `%APPDATA%\com.recomplauncher.app\library.json`. For a portable RecompLauncher it reads
`data\library.json` beside `recomplauncher.exe` instead (in the folder set as RecompLauncher location), when that file exists:

- Saved games are read from `settings.ui.saved` (`settings.saved` is also accepted, as an object or a list of ids).
- Games listed in `installed` are marked installed, with the install folder taken from their `path` field.
- Games that are saved but not in `installed` are marked not installed.

A game is added only if it is not already in Playnite. For new games the plugin reads the `apps` section (and the `apps` of every `apps_min` group, where apps for newer launcher versions such as `longshot` are listed) of
`cache\pc-catalog.json` in the same data folder (RecompLauncher's own copy, checked in the portable `data` folder, then `%APPDATA%\com.recomplauncher.app`), falling back to
`https://recomplauncher.com/pc-catalog.json` if the local file is missing, unreadable or lacks a requested game (streamed in both cases, because the file is large) and sets:

| Playnite field | Catalog source |
| --- | --- |
| Name | `game` and `name`, per the setting (falls back to whichever exists, then the id) |
| Release date | `released`, `first` or `about.released`, per the setting |
| Icon / Cover / Background | `icon` / `cover` or `grid` (per the setting) / `hero` |
| Links | RecompLauncher website (`https://recomplauncher.com/game/<id>`), `recomplauncher://game/<id>`, GitHub page from `repo`, IGDB page from `about.url` |
| Developers | `about.developer` plus `author` as an additional developer |
| Publishers | `about.publisher`, with "Inc." and "Ltd." removed |
| Series | `about.series` |
| Features | `features` or `tags`, per the setting |
| Community score | `about.rating` |
| Description | `description`, or `about.summary` if empty |
| Platform | PC (Windows) |
| Source | RecompLauncher |

If the catalog cannot be downloaded, new games are skipped until the next library update. If a game is missing from
the catalog, it is added with its id as the name and the website and RecompLauncher links.

### Apps with sub-games (e.g. COGBox)

Some catalog apps, such as `cogbox`, have a `games` list. For these:

- Saved or installed ids with `--` (`cogbox--gow1`, `cogbox--gow2`) count as the single app `cogbox`.
- When the app is saved or installed, the plugin adds one Playnite game per sub-game, with the full id (`cogbox--gow1`),
  and never adds the app itself.
- The name comes from the sub-game item. Every other metadata field (covers, hero, logo, icon, description, `about`,
  `features`, `tags`, `repo`, `author`, release dates) is taken from the sub-game item when it has it, and from the
  parent app when it does not. Sub-games often have only an id and a name, so they then show the parent's metadata.
- Every sub-game of an installed app is marked installed, with the app's `path` as installation folder.
- Install and uninstall use `recomplauncher://install/<app id>` / `uninstall/<app id>` (for example `cogbox`) and poll
  the app's entry in `library.json`. Play runs `recomplauncher.exe --play <full id>` (for example `cogbox--gow1`).
- If the app is removed from RecompLauncher, the removal prompt is shown for each of its sub-games.
Some apps ship a `recomplauncher.json` in their install folder whose `games` ids differ from the catalog (for COGBox,
catalog `gowj` is `judgment` there). While such a game is installed:

- The sub-game is matched to the entry of that list with the same name (or the same position if the lists have the same
  length), and Play runs `recomplauncher.exe --play cogbox--judgment`.
- The "Open in RecompLauncher" link becomes `recomplauncher://game/cogbox--judgment`. After uninstalling it reverts to
  `recomplauncher://game/cogbox--gowj`.
- Installing or uninstalling one sub-game immediately marks all other sub-games of the app as installed or not
  installed, with the same installation folder, and updates their links too.


### Removed games

After each library update, games from this plugin that are no longer saved in RecompLauncher trigger a prompt asking
whether to remove them from Playnite. Answering No remembers the choice so you are not asked again. Nothing is
prompted when `library.json` is missing or unreadable.

### Actions

In Playnite's fullscreen mode, install and uninstall append `?mode=bigpicture` to the URI (for example `recomplauncher://install/2ship2harkinian?mode=bigpicture`) so RecompLauncher opens in big screen mode.

| Action | Behavior |
| --- | --- |
| Install | Opens `recomplauncher://install/<id>` and polls `library.json` every 2 seconds until the game is installed |
| Uninstall | Opens `recomplauncher://uninstall/<id>` and polls `library.json` every 2 seconds until the game is no longer installed |
| Play | Runs `recomplauncher.exe --play <id>` with the RecompLauncher folder as working directory |

### Metadata and logos

- **Download Metadata:** RecompLauncher appears as "Official Store" and returns the same catalog data as the import.
  Playnite's field priorities decide whether it wins over other sources such as IGDB or SteamGridDB, so reorder
  them in Playnite's metadata settings if needed.
- **Logos and covers:** after each library update, every game gets these files saved under
  `ExtraMetadata\games\<database id>\` in Playnite's configuration folder: `Logo.png` (catalog `logo`),
  `Vertical.png` (`cover`) and `Cover.png` (`grid`). Existing files are overwritten on each update. The images are saved as
  downloaded, whatever their original format.

## Limitations

- Library import only applies metadata when a game is first added. Use Download Metadata to refresh existing games.
- Playnite tracks the process it starts for Play. If `recomplauncher.exe` hands the game off and exits, playtime may not be tracked correctly.
