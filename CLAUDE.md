# CLAUDE.md

Ludex: lists installed PC games and opens their save, config and install folders (and launches them) from
Flow Launcher, PowerToys Command Palette and Raycast. Long-form docs live in [`docs/`](docs/README.md);
this file keeps only what breaks silently.

## Commands

```powershell
.\scripts\setup.ps1               # fresh clone or new worktree: restore NuGet, npm ci, build (-SkipBuild)
dotnet build Ludex.sln -c Release   # Core + Flow plugin + Command Palette extension
.\scripts\deploy.ps1                # publish + install the Flow plugin, restart Flow (-NoRestart to skip)
.\scripts\make-icons.ps1            # Flow's Images/*.png from Segoe Fluent Icons glyphs
cd raycast; npm run build           # Raycast extension (own toolchain)
```

Flow holds the plugin DLL open, so `deploy.ps1` stops it first. Flow logs: `%APPDATA%\FlowLauncher\Logs\`.
The Command Palette extension must be **deployed from Visual Studio** (Debug | x64), then `Reload`:
see [docs/command-palette.md](docs/command-palette.md).

## Git workflow

- Never commit to `main`. Work on a branch named after the commit type (`fix/…`, `feat/…`, `docs/…`) and commit
  there without waiting to be asked.
- When the work is done, push and open a pull request to `main`. Merge only after the user has tested it and
  said so.

## Layout

`src/Core` (`Ludex.Core`, shared) · `src/FlowLauncher` · `src/CommandPalette` · `raycast` (TypeScript, independent).
How it fits together: [docs/architecture.md](docs/architecture.md), [docs/decisions](docs/decisions).

## Invariants

- **Core stays launcher-free and trim-safe.** The Command Palette extension publishes trimmed: source-generated
  JSON only, and `JsonStringEnumConverter<T>` rather than the non-generic converter.
- **User-visible C# text goes through `Texts.T` / `Texts.F`**, and the English literal is the key into
  `Texts.PtBr.cs`: edit both together or the translation is orphaned. See [docs/localization.md](docs/localization.md).
- **`installed-games-v3.json`**: bump the suffix whenever `InstalledGame` gains a field, or old caches serve nulls.
- **`<root>` is the store root** (the folder containing `steamapps`), not the install directory's parent.
  `InstalledGame.StoreRoot` exists for this.
- **Wildcard fallback applies only to the final path segment.** A wildcard in the middle gets none, or a shared
  root like Steam's `userdata` would appear for every game.
- **Xbox detection reads the registry**, never `Get-AppxPackage` (tens of seconds).
- **Epic's `installations.jsonl` is an append log**: the last line per `installationId` wins, and names come from
  the catalog cache. See [docs/architecture.md](docs/architecture.md).
- **Index property names are single letters** (~14.5k entries); the manifest is streamed to disk entry by entry,
  never materialized.
- **Flow Alphabetical sort** needs `AddSelectedCount = false`, or Flow re-sorts equal scores by usage.
- **Flow refresh**: `RunRefreshAsync` is called straight from the result action so the dialog is created on the
  UI thread; its task is deliberately not awaited. The dialog only appears after 1.5 s: it steals focus, and Flow
  hides itself when it loses focus.
- **Command Palette**: the `[Guid]` in `Ludex.cs` must match the CLSID in `Package.appxmanifest` (twice);
  `Deploy.0` entries in `Ludex.sln` are required for "Deploy" to exist; its `Directory.Build.props` /
  `Directory.Packages.props` stay inside `src/CommandPalette` so x64/ARM64 and central package versions don't leak.
- **Command Palette `GamesPage` filters itself**: as a plain `ListPage` the host would also fuzzy-match subtitles.
- **Command Palette feedback**: `ExtensionHost` status messages and toasts are invisible from the home page; use
  `RefreshPage` for progress and `CommandResult.ShowToast` for one-off messages.
- **Changelogs**: every user-visible change updates `CHANGELOG.md` and the affected launcher's own
  (`src/FlowLauncher`, `src/CommandPalette`, `raycast`) under Unreleased. Raycast keeps its Store format.
- **Raycast Store review commits live only in `raycast/extensions`**: before `npm run publish`, bring back what
  differs under `extensions/ludex`, or publishing overwrites it.
- **Raycast README images need absolute URLs**: the store does not rewrite relative `srcset` paths, so they 404.
- **Flow releases**: tags are `vX.Y.Z` (no hyphen) and must equal `plugin.json` Version, and the repository's
  "latest" release must stay the Flow one. See [docs/flow-publishing.md](docs/flow-publishing.md).
- **Flow plugin ID** (`6F3B2A9C-…` in `plugin.json`) must not change.
- The Raycast version deliberately differs from the C# pipeline; see the table in `docs/architecture.md` before
  "fixing" either side.
