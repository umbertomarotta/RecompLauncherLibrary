# AGENTS.md

Guidance for AI coding agents working on this repository.

## What this is

A Playnite 10 **library plugin** (`Type: GameLibrary` in `extension.yaml`) for RecompLauncher. It targets .NET Framework 4.6.2 with WPF, built against PlayniteSDK 6.x. See `README.md` for behavior and settings.

## Build

- `dotnet build -c Release` on Windows (WPF, net462).
- No tests exist and none are wanted unless asked.
- Output must contain `RecompLauncherLibrary.dll`, `extension.yaml` and `icon.png`. Playnite supplies its own Newtonsoft.Json (10.0.3); never copy it next to the plugin (`ExcludeAssets=runtime` in the csproj).
- Keep the plugin id GUID in `extension.yaml` and `RecompLauncherLibrary.cs` identical: `223e27df-6997-401f-b6b7-28bd63a20ed8`. Changing it orphans every imported game.

## Layout

| File | Role |
| --- | --- |
| `RecompLauncherLibrary.cs` | The plugin: `GetGames`, removal prompt (`OnLibraryUpdated`), logo scheduling, install/uninstall/play actions, `FillFromCatalog` |
| `Controllers.cs` | Install and uninstall controllers; polling of `library.json` |
| `LibraryFile.cs` | Reads `library.json` from `<launcher folder>\data` (portable) or `%APPDATA%\com.recomplauncher.app` |
| `CatalogClient.cs` | Streams the catalog (local `%APPDATA%\com.recomplauncher.app\cache\pc-catalog.json` first, then `https://recomplauncher.com/pc-catalog.json`), caches it in memory for 10 minutes |
| `MetadataProvider.cs` | `LibraryMetadataProvider` ("Official Store" in Download Metadata) |
| `Client.cs` | `LibraryClient`, the "3rd Party Clients" menu entry |
| `ExtraMetadataDownloader.cs` | Saves an image (`Logo.png`, `Vertical.png`, `Cover.png`) into ExtraMetadata |
| `LauncherManifest.cs` | Reads an install folder's `recomplauncher.json` and resolves launcher ids for sub-games |
| `Settings.cs`, `SettingsView.xaml(.cs)` | Settings model, view model and page |

## Data formats

**`library.json`** (RecompLauncher): `installed` is an object keyed by game id, each value having `path`. Saved games are in `settings.ui.saved`, an object of `id -> timestamp`. The file is large (about 1.3 MB, mostly `seen_apps`) and may be rewritten by the launcher at any time, so always open it with `FileShare.ReadWrite | FileShare.Delete` and retry on `IOException`.

**`pc-catalog.json`**: about 8 MB, so never load it with `WebFetch`, `Read` or a full string. Stream it as `CatalogClient` does. `apps` is an array; `apps_min` is an array of groups `{ "apps": [...], "min": "<launcher version>" }` holding more apps (e.g. `longshot`), which `CatalogClient` reads as well (an id in both comes from `apps`); `min` is ignored. Fields used: `id`, `name`, `game`, `released`, `first`, `description`, `icon`, `cover`, `grid` (optional), `hero`, `logo`, `repo`, `features`, `tags`, and under `about`: `url`, `developer`, `publisher`, `series`, `rating`, `summary`, `released`. A small sample is in the conversation history as `pc-catalog-small.json` if it was kept; otherwise fetch the catalog with a streaming reader.

## Sub-games

Catalog apps may have a `games` list (e.g. `cogbox` with `gow1`, `gow2`, `gow3`, `gowj`). Their Playnite game ids are `<app>--<sub>` (`cogbox--gow1`). `LibraryFile.BaseId` maps any such id to the app id; `library.json` saved/installed entries are normalized to app ids when read, and `CatalogClient` exposes sub-games as entries keyed by their full id, with metadata from the sub-game item; every field it lacks (all but id, `game` and `name`) falls back to the parent app's (`CatalogEntry.FillMissingFrom`). Sub-games may have nothing but an id and a name. Install/uninstall URIs use the app id; play and the website/RecompLauncher links use the full id. These id conventions for the URIs and `--play` were assumed, not confirmed against RecompLauncher.

## Launcher ids in the install folder

An installed app may contain `recomplauncher.json` whose `games` ids differ from the catalog's (`gowj` vs `judgment`). `LauncherManifest.ResolveLauncherId(game)` returns the id to hand to RecompLauncher (play arguments and the "Open in RecompLauncher" link), matching by name, then by list position. It is evaluated at play time and by `SyncLauncherLinks` (library update, install, uninstall). `OnGameInstalled`/`OnGameUninstalled` mirror the install state to sibling sub-games. The match rules (name, then position) are an assumption; the website link keeps the catalog id.

## Playnite API pitfalls (learned the hard way)

- Manifest type for library plugins is `GameLibrary`, not `GenericPlugin`. The wrong type crashes Playnite with an `InvalidCastException`.
- Install/uninstall controllers signal completion with `InvokeOnInstalled(...)` / `InvokeOnUninstalled(...)`, not `OnInstalled`.
- `LibraryPlugin.Properties` is assigned in the constructor.
- The "3rd Party Clients" entry takes its icon from `LibraryClient.Icon`, not from `LibraryPlugin.LibraryIcon`.
- Playnite applies imported metadata only to **new** games. Existing games only get install state updates, so metadata changes need Download Metadata to reach them.
- Adding a metadata downloader makes the plugin an "Official Store" source, which can win over the user's other sources depending on their field priorities. This is expected behavior, not a bug.
- Do not call another plugin's metadata provider (for example IGDB). The SDK has no supported way to do it.
- Games get a database id only after import, so anything keyed on `Game.Id` (such as logos) must run after the library update, not inside `GetGames`.

## Conventions and safety

- `GetGames` must never prompt, and must never remove games. Removal happens only in `OnLibraryUpdated`, per game, after asking the user, and only when `library.json` was read successfully.
- If the catalog cannot be fetched, skip new games rather than importing them with empty metadata.
- ExtraMetadata files (`Logo.png`, `Vertical.png`, `Cover.png`) are re-downloaded and overwritten on every library update. `Vertical.png` is the catalog `cover` and `Cover.png` the catalog `grid`; the Playnite cover imported by `FillFromCatalog` follows the `PreferredCover` setting, and features follow `FeaturesSource`.
- Keep network access on background threads or in `GetGames`/`GetMetadata`, which Playnite already calls off the UI thread. UI work goes through `PlayniteApi.MainView.UIDispatcher`.
- Log with `LogManager.GetLogger()` and handle every exception from I/O and network calls; a plugin crash can take Playnite down.
- Metadata fields set by the plugin are listed in the README table; keep that table in sync when changing `FillFromCatalog`.
