# Setting up a workstation or worktree

Run `.\scripts\setup.ps1` (`-SkipBuild` to only restore and install). It is idempotent and does what `pnpm install`
does in a JS repo: `bin/`, `obj/` and `raycast/node_modules/` are gitignored, so a new worktree starts without them.

## What it needs installed

| Tool | Version | Why |
|---|---|---|
| .NET SDK | 10+ | Command Palette targets `net10.0`; Core and Flow target `net9.0-windows` (their targeting pack comes from NuGet) |
| Node | 22.14+ | Raycast extension (`ray build`) |
| Visual Studio | workloads in [`.vsconfig`](../.vsconfig) | Only to deploy the Command Palette extension |
| Developer Mode | on | Only to deploy the Command Palette extension |

## What it does

1. `dotnet restore Ludex.sln`
2. `npm ci` in `raycast/`
3. Builds both (skipped with `-SkipBuild`) to prove the checkout is healthy.

It installs nothing outside the repo and does not deploy: use `scripts/deploy.ps1` for the Flow plugin and Visual
Studio for the Command Palette ([command-palette.md](command-palette.md)).

## Worktree notes

- Flow and Command Palette run one installed copy each, so a worktree's `deploy.ps1` replaces whatever the main
  checkout deployed.
- The Command Palette package identity is fixed: two worktrees cannot be deployed side by side.
