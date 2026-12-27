# Pending

Open items that are not part of the current phase. Move each to an issue once someone owns it.

- **README install section**: Raycast is in its store. When Flow Launcher or Command Palette publishes Ludex, rewrite
  that row of "Install" in `README.md` and `README.pt-BR.md`, and the "Installation" section of the launcher's README.
- **Raycast update**: the published extension (2026-11-11) lists no Epic games. The fix and its changelog entry are
  ready: run `npm run publish` in `raycast`. If lint reports Prettier errors on Windows, the checkout has CRLF line
  endings: `npx prettier --write src`.
- **Raycast details pane**: show each game's paths in a `List.Item.Detail`, with the home folder as
  `%USERPROFILE%` so screenshots do not leak the Windows user name.
- **Command Palette publishing**: the first version is still to be published. Only the Microsoft Store works today.
  Command Palette finds extensions through 
  `AppExtensionCatalog`, so it needs package identity; an Inno Setup EXE that only writes the CLSID is never 
  discovered (tested on PowerToys 0.102.3001: nothing shows up; [PowerToys#38273]
  (https://github.com/microsoft/PowerToys/issues/38273) and [#44442](https://github.com/microsoft/PowerToys/issues/44442)
  are open). The WinGet guide in `docs/reference/cmdpal-template` is wrong on this, and on `InprocServer32`: real 
  installers use `LocalServer32` with `-RegisterProcessAsComServer`. Plan: open a Partner Center account, replace the 
  template `Identity/@Publisher` in `Package.appxmanifest` and `AppxPackage*` in `Ludex.csproj` with the Partner 
  Center values, build the x64 MSIX (add ARM64 only if it can be tested), submit, then add the gallery entry with an 
  `msstore` install source (pull request to `microsoft/CmdPal-Extensions`: `extension.json` and an icon; a Microsoft 
  CLA is required). Revisit WinGet when Command Palette supports unpackaged extensions.
- **Flow Launcher publishing**: `v1.0.0` is released and the store submission
  ([Flow.Launcher.PluginsManifest#804](https://github.com/Flow-Launcher/Flow.Launcher.PluginsManifest/pull/804)) is
  approved, waiting to be merged. `1.0.1`, with the Epic fix, is prepared but not tagged: see
  [flow-publishing.md](flow-publishing.md).
- **Epic updates (unchecked)**: it is unknown how `installations.jsonl` marks a game while it updates. If the entry
  says `complete: false`, the game is hidden until the update ends.
- **Raycast publish automation (idea)**: release the Raycast extension from a workflow on a tag. `npm run publish`
  authenticates with a GitHub device code in a terminal; check whether the CLI accepts a token, and whether a
  pull request to `raycast/extensions` can be updated from CI.
- **Command Palette manifest text**: `DisplayName` and `Description` in `Package.appxmanifest` are still English;
  translating them needs Windows resource files.
- **ARM64**: the solution maps an ARM64 platform for the extension; nothing has been run on ARM64.
- **Fallback command (idea)**: typing a game name on the Command Palette home page could offer "Search Ludex for
  ...". See `docs/reference/cmdpal-template/skills/add-fallback-commands`.
