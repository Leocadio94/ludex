# Architecture

Ludex is one pipeline with three front ends:
**detect installed games → load manifest index → match → resolve paths → display**.

| Part | Where | Notes |
|---|---|---|
| Core | `src/Core`, namespace `Ludex.Core` | Everything up to "display". No dependency on any launcher. |
| Flow Launcher plugin | `src/FlowLauncher` | In-process, persistent; renders `Result` rows. |
| Command Palette extension | `src/CommandPalette` | Out-of-process packaged COM server; renders pages and list items. |
| Raycast extension | `raycast` | Independent TypeScript implementation; shares no code. |

The index is loaded once per session by `GameCatalog` (Core) and stays in memory, so typing in a
launcher does no I/O. See [decisions/0001](decisions/0001-monorepo-with-shared-core.md) for why the
repository is shaped this way.

## Data source

The [Ludusavi manifest](https://github.com/mtkennerly/ludusavi-manifest) — a single YAML
file (~17 MB, ~52k entries) describing where every PC game keeps its saves and config. It is
the machine-readable equivalent of PCGamingWiki, which has no usable API.

## Flow Launcher front end (`src/FlowLauncher/Main.cs`)

`IAsyncPlugin`, `IContextMenu`, `ISettingProvider`, `IAsyncReloadable`.

`InitAsync` blocks Flow's startup, so it only wires things up and kicks off `StartLoad` in the
background. `QueryAsync` waits up to 2.5 s on that task and otherwise shows a status line.

Query routing on `Query.Search`:

| Input | Handler |
|---|---|
| `lx` / `lx <text>` | `GameResults` — installed games, filtered with `API.FuzzySearch` |
| `lx >{slug}` | `DrillInResults` — the folder list for one game |
| `lx !games` / `lx !refresh` | `CommandResults` → `RunRefresh` |
| `lx !all <text>` | `SearchAllResults` — the whole manifest, installed or not |

Enter on a game rewrites the query to `lx >{slug} ` via `API.ChangeQuery` and returns `false`
so the window stays open. Slugs come from `Matcher.MakeSlug` and are guaranteed unique and
space-free.

The empty-query list has two orderings, chosen by `Settings.DefaultSort`. **Usage** (default)
gives every game the same score and leaves `Result.AddSelectedCount` on, so Flow's own usage
history floats frequently-opened games up. **Alphabetical** assigns strictly descending scores
by A-Z position and sets `AddSelectedCount = false`, otherwise Flow re-sorts equal scores by
usage and the alphabetical order is lost. Searching (`lx <text>`) always ranks by fuzzy score
regardless of the setting.

Two more behaviours exist because the obvious implementation left the user staring at a
launcher that appeared to do nothing:

- **Folders that do not exist yet.** A game that has never been launched has no save folder,
  which is normal, not an error. `OpenFolder` walks up to the nearest existing ancestor and
  opens that instead; `FolderResult` says so in the subtitle before the user presses Enter.
- **Repeated rows.** `FolderEntries.Build` (Core) groups by the directory Enter will actually open, not by
  manifest path. The manifest commonly lists several files inside one folder — Crimson Desert
  has three save entries in the same directory — and opening a file opens its parent, so
  without grouping the same destination appears several times. `Disambiguate` then appends the
  folder name to any titles that still collide.
- **Refreshes.** `RunRefreshAsync` drives `API.ShowProgressBoxAsync`, with progress threaded
  from `HttpDownloadAsync` through indexing (0-60 download, 60-85 index, 85-100 detect and
  match). It is called directly from the result action so the dialog is created on the UI
  thread, and the returned task is deliberately not awaited.

## Core library (`src/Core/`, namespace `Ludex.Core`)

**`ManifestStore.cs`** — download → index → load.
The YAML is parsed line by line against its indentation rather than with a YAML library, and
entries are written to `manifest-index.json` one at a time through a `Utf8JsonWriter`, so the
document is never fully materialized. ~1 s for the whole file. Index property names are
single letters because the file holds ~14.5k entries.

Alias-only manifest entries (`alias: Other Game`, ~1000 of them) are kept with no files;
`Matcher.FollowAlias` redirects them to the canonical entry.

**`PathResolver.cs`** — substitutes manifest placeholders (`<winAppData>`, `<home>`,
`<base>`…) and expands `*` segments against the filesystem.

Two behaviours that matter:
- `<root>` is the **store root** (the folder containing `steamapps`), not the install
  directory's parent. Templates like `<root>/userdata/<storeUserId>/…` depend on it, which is
  why `InstalledGame.StoreRoot` exists.
- When a wildcard in the **final** segment matches nothing, the concrete parent is returned
  instead — the save folder is still what the user wants even before the game writes to it.
  Wildcards in the middle of a path get no fallback, or a shared root like Steam's `userdata`
  would be surfaced for every game.

**`Matcher.cs`** — store ID first (Steam appid → `steamId`, GOG productId → `gogId`), then
normalized-name fallback, then the name without a `: … Edition` suffix (Epic sells "Sea of Stars: Sunset Edition",
the manifest only knows "Sea of Stars"; an exact name always wins). Filters each file entry by OS and by `StoreAliases` (Xbox games
appear as `microsoft` in the manifest). Games with no manifest match are kept when
`Settings.ShowUnmatchedGames` is on, carrying only their install folder.

**`GameDetector.cs`** — runs enabled detectors in parallel; a store that throws is logged and
dropped rather than failing the rest. Result cached to `installed-games.json`, 1 h TTL.

**`Detectors/`** — one per store, all registry- or file-based, no PowerShell:
| Store | Source |
|---|---|
| Steam | `HKCU\SOFTWARE\Valve\Steam` → `libraryfolders.vdf` → `appmanifest_*.acf` (`Vdf.cs`) |
| GOG | `HKLM\SOFTWARE\WOW6432Node\GOG.com\Games` |
| Epic | `%LOCALAPPDATA%\com.epicgames.eglv2\installations.jsonl`, names from `cache\prod\catalog-cache.json`; without the log, the old launcher's `%PROGRAMDATA%\Epic\EpicGamesLauncher\Data\Manifests\*.item` |
| Xbox | AppModel package registry filtered to packages carrying `MicrosoftGame.config`, merged by name with `<drive>:\XboxGames\*\Content` |

Epic's `installations.jsonl` is an append log: the last line for an `installationId` wins, and it may be a
`deleted` tombstone or an install still in progress (`complete: false`). It has no game names, so those come from
the launcher's catalog cache by `itemId`, falling back to the folder name. When the log exists the `.item` folder
is ignored: the new launcher takes over the old installs, so leftover manifests would list removed games.

Xbox is the one worth knowing about: the obvious implementation shells out to
`Get-AppxPackage`, which takes tens of seconds. The registry path runs in well under one
second and needs no Windows SDK reference.

Each detector also resolves `InstalledGame.IconPath` from artwork the store already put on
disk — no network calls, no icon extraction of our own:
| Store | Icon source |
|---|---|
| Steam | `appcache\librarycache\<appid>\` — the client icon is stored under its content hash, so it is found by shape (40 hex chars), falling back to `logo.png` / `header.jpg` |
| GOG | `goggame-<productid>.ico` in the install folder |
| Epic | the launch executable named by the install log or `.item` manifest — Flow extracts the embedded icon itself |
| Xbox | `AppxManifest.xml` → `VisualElements/@Square150x150Logo`, resolved through its `.scale-*` variants; `Properties/Logo` is only a 50x50 store logo |

They also resolve `InstalledGame.LaunchTarget`, consumed by `GameLauncher`:
| Store | Launch target |
|---|---|
| Steam | `steam://rungameid/<appid>` |
| GOG | primary `FileTask` from `goggame-<id>.info` — runs without Galaxy |
| Epic | `com.epicgames.launcher://apps/<namespace>:<itemId>:<artifactId>?action=launch`; old manifests use `apps/<AppName>?action=launch&silent=true` |
| Xbox | `shell:appsFolder\<PackageFamilyName>!<AppId>`, family name derived from the package full name by keeping the first and last underscore-separated segments |

`shell:` targets go through `explorer.exe`; ShellExecute does not understand them directly.

`installed-games-v3.json` carries a schema version in its name. Bump it whenever
`InstalledGame` gains a field, or existing caches will serve nulls for it until the TTL
expires.

## Injected dependencies

`ManifestStore` and `GameDetector` take delegates (`download`, `persistSettings`, `logError`)
rather than `IPublicAPI`. That keeps the whole pipeline runnable outside Flow — useful,
because the alternative is debugging a parser through a launcher UI.

## Relationship to the Raycast version

Ported from the Raycast extension at `raycast/`, which shares the
pipeline but not the code. Differences that were deliberate:

- Unmatched games are listed instead of discarded.
- Manifest `alias` entries are used; the Raycast version parses them into a type it never fills.
- The V8 heap limit that forced the streaming design there does not apply here, but the
  streaming parser was kept because it is also the fastest option.

## Command Palette front end (`src/CommandPalette/`)

Front end over the same Core; pages mirror the Flow routes (`GamesPage` → `GamePage`, `SearchAllPage`, `RefreshPage`).

- Runs out of process as a packaged COM server. Build alone does not update it: deploy from Visual Studio
  (Debug | x64), then run `Reload` in Command Palette. The solution needs the `Deploy.0` entries for this
  project, which `dotnet sln add` omits.
- Release publishes trimmed/AOT, so anything added to Core must stay trim-safe (source-generated JSON only).
- The toolkit's fuzzy matcher is internal; `Helpers/Fuzzy.cs` is ours.
- `GamesPage` is a `DynamicListPage` that filters by database and store name. In a plain `ListPage` the host also
  fuzzy-searches the subtitle, so "ender" matched `installed as "Sea of Stars: Sunset Edition"`.
- Command Palette has no usage ranking inside extension pages, so "most used first" is `UsageTracker`
  (launch / open folder), unlike Flow's `AddSelectedCount`.
- Settings are the toolkit's `JsonSettingsManager`; `SettingsManager.ApplyTo` copies them into `Ludex.Core.Settings`.
  `ManifestUpdatedUtcTicks` is persisted separately (`cache/manifest-updated.txt`).
- Status messages and toasts sent through `ExtensionHost` are not shown when a command runs from the home
  page, so refresh progress lives in `RefreshPage`'s list. Use `CommandResult.ShowToast` for one-off messages.
