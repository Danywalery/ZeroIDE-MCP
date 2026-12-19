# Building and testing from source

End users do not need this page: they install the release package (see the README). It is for developers.

## Requirements

- Windows 10/11 x64, PowerShell 5.1 or later, Git
- .NET 10 SDK (tray app, C# test projects and the setup program, which targets .NET Framework 4.6.2)
- An up-to-date Windows. On a Windows 10 that has not been updated since early 2023, on a processor with CET (Intel 11th generation and later, AMD Zen 3 and later), the compiler of the .NET 10 SDK stops with «Your Windows doesn't fully support CET». The app itself is built without the CET mark and starts there (see `Directory.Build.props`).
- Node.js 24 (the server itself also runs on Node.js 20)

## Build

```powershell
# Tray app: self-contained single-file exe -> tray\build\ZeroIDE-MCP.exe (the release zip puts it at the package root)
.\tray\build-tray.ps1

# Server dependencies
cd server
npm ci --omit=dev
cd ..
```

The file people download, `ZeroIDE-MCP-Setup.exe`, is made from a finished package: `.\setup\build-setup.ps1 -Package .\zeroide-mcp.zip -Out .\ZeroIDE-MCP-Setup.exe` builds the small setup program in `setup/` and attaches the zip behind it (see Releases below).

`server/server.mjs` is the server. The tray starts `<ServerDir>\server.mjs` with Node.js; settings come from `config.env` next to it (see `server/config.env.example`) and from environment variables that the tray sets.

## Tests

The Node.js suites copy the server to a temporary folder and use free ports, a fake tray and a clean environment, so they never reach an installed copy, its tokens or its logs.

| Command | Checks | Covers |
|---|---|---|
| `node tests/connections-runtime/server-proof.mjs` | 26 | server side of connection checks: minimal health, verifier versus real client |
| `node tests/collab-v07.mjs` | see output | isolated collaboration tables: joint and split flows, past tables, task revisions, attachments and reopening |
| `node tests/security-v04.mjs` | 70 | authentication fails closed, no tokens in URLs, rate and size limits, error format |
| `node tests/isolated-v04.mjs` | 61 | folder confinement, token scopes, limits and expiry, rotation and revocation, client registration policy, OAuth flow |
| `node tests/guardian-v05.mjs` | 102 | self-protection, risk ratings and approvals, change history and undo, `file_ops`, `system_info`, `read_image`, `edit_file` batches, what the server tells agents about looking at web pages |
| `node tests/web-check.mjs` | 94 | the page-check helper, run against the Edge or Chrome installed on the machine: its report and exit codes, clicks, typing and keys, lists, waiting, screenshots (decoded pixel by pixel), phone sizes, `--serve`, the timeout, and that no browser or profile is left behind. Without a browser the browser checks are skipped; `WEB_CHECK_REQUIRE_BROWSER=1` (CI sets it) makes that a failure |
| `dotnet run --project tests/connections-v2/Tests.csproj -c Release` | 45 | connection registry |
| `.\tests\connections-v2\cli-smoke.ps1` | 8 | connection CLI; build it first with `dotnet build tools/ConnectionCtl/ConnectionCtl.csproj -c Release` |
| `.\tests\installer-smoke.ps1` | 31 | installer and package contract; real runs into a temp folder for `-UsageStats`, an update and a migration |
| `.\tests\setup-smoke.ps1` | 22 | the setup file: the real setup program with a stand-in package behind it; the checksum, `/extract`, unpacking next to the installation folder, cleaning up afterwards, a second start |
| `.\tests\onboarding-helpers.ps1` | 57 | onboarding helper scripts against a temporary MCP server |
| `dotnet run --project tests/connections-runtime/RuntimeTests.csproj -c Release -- output/renders` | 80 | tray connection runtime; renders UI states to `output/renders` |
| `dotnet run --project tests/tray-ui/TrayUiTests.csproj -c Release -- output/tray-ui` | see output | tray palette and logo, scrollable chat and drafts, collaboration and agent modes, approval cards and undo, updater, usage statistics, setup and support; renders to `output/tray-ui` |

CI (`.github/workflows/ci.yml`) runs all of them on every push and pull request.

If you run tests from a shell started by the tray (for example from an AI session that uses ZeroIDE MCP itself), clear `MCP_*`, `TRAY_*`, `PORT` and `PROJECT_DIR` first. The Node.js suites already build a clean environment for the servers they start.

To see the two real signals of your build arrive, start a collector of your own and run `dotnet run --project tests/tray-ui/TrayUiTests.csproj -c Release -- --usage-live http://127.0.0.1:8790/v1/app`. It refuses the project's real collector (see [USAGE_STATS.md](USAGE_STATS.md)).

## Looking at web pages

`server/web-check.mjs` is a helper for agents, not an MCP tool: they run it through `run_command` to open the page they have just built in a hidden browser. It has no dependencies. It drives the Microsoft Edge or Chrome already on the PC over the DevTools protocol, through a private pipe (no network port), with no window and an empty profile that is deleted afterwards. `node server/web-check.mjs --help` lists the steps (`--click`, `--fill`, `--press`, `--shot` and the rest) and the exit codes.

The server looks for the helper next to itself. When it is there, agents are told about it: a line in the server instructions, a tip when an agent changes an `.html` file, a reminder when a task is closed without a look at the changed page, and a **Web pages** section in `system_info`. A copy of the server without the helper says nothing about it. A release package must carry the file: `release.yml` checks that.

## Releases

Pushing a tag that starts with `v` runs `.github/workflows/release.yml`. It builds the tray, installs the server dependencies, reruns the tests, stages the package, builds the setup file and publishes `ZeroIDE-MCP-Setup.exe` and `zeroide-mcp.zip`, each with its `.sha256`, as a GitHub release. Before publishing it signs a build provenance attestation for both files (`actions/attest`), which anyone checks with `gh attestation verify <file> --repo Danywalery/ZeroIDE-MCP`; private repositories skip that step. Tags with a hyphen, such as `v0.3.0-rc.1`, become pre-releases. Running the workflow manually creates a `dev-<run number>` release. The release text comes from `docs/RELEASE_NOTES.md`; update it and `CHANGELOG.md` before tagging.

The package contains `AGENT_INSTALL.md`, `agent-manifest.json`, `LICENSE`, `THIRD_PARTY_NOTICES.md`, `installer/`, `tools/`, `docs/AGENT_CONNECTIONS.md`, `docs/RELEASE_NOTES.md`, `docs/USAGE_STATS.md`, `server/` (server, token CLI and dependencies) and `tray/build/ZeroIDE-MCP.exe`. Machine-local state (`config.env`, `tokens.json`, `oauth.json`, tunnel keys) is never packaged; the workflow checks this.

`ZeroIDE-MCP-Setup.exe` is the program from `setup/` with `zeroide-mcp.zip` behind it, byte for byte: the program, a 60-byte header (a mark, the format, the length and the SHA-256 of the zip), then the zip. Started, it checks the zip against that SHA-256, unpacks it into `%LOCALAPPDATA%\ZeroIDE-Setup`, starts `ZeroIDE-MCP.exe` from there (started from a package, the app is the setup wizard) and removes the folder when the wizard closes. It needs .NET Framework 4.6.2, a part of Windows 10 (1607 and later) and Windows 11, asks for no administrator rights and never goes online. `ZeroIDE-MCP-Setup.exe /extract <folder>` only unpacks the package. The zip stays a release asset because the built-in updater and agents take it. To sign a release, sign the finished file, not the program: the package is found by the end of the program's last section, which a signature appended later does not move.

## Release text and «new» dots

`docs/RELEASE_NOTES.md` is the text of the GitHub release, and it is built into the app: Settings → About → **What's new** shows it after an update. It carries both languages: English first, then the heading `## По-русски` and the Russian text under it. The «What's new» window and the update banner show the part in the language of the interface (`tray/ReleaseText.cs`); a text without that heading is shown whole. Up to 40 000 characters are kept. Versions up to 0.6.1 know nothing about parts and show only the first 8000 characters as they are, which is why English goes first. The text of a published release can be corrected on GitHub without a rebuild.

When a release brings a new Settings section, card, setting or tool, add a line to `NewPlaces.Manifest` in `tray/NewPlaces.cs` and draw the dot where that place is drawn (`DrawNewDot` in `tray/SettingsForm.cs`). After an update the app marks those places with a dot until the owner has opened them, and the Settings button in the tray panel carries a dot meanwhile. What has been seen is kept per version in `tray-config.json`; dots nobody looked at go out 14 days after the update; a new installation shows none.

## «Support the project» card

Settings → About shows a **Support the project** card, below the statistics card, when `Support.BuiltIn` in `tray/Support.cs` holds at least one way to do it: a wallet, whose address a button copies, or an `https://` page, which a button opens. While the list is empty the card is not drawn and the app says nothing about donations. The list is compiled into the program and is never fetched from the network, so an address cannot be replaced from outside.

To add a wallet, add a line to `Support.BuiltIn` and name the network in its title: coins sent over another network are lost. The tray UI tests check every built-in address against the checksum of its network (TRON, Bitcoin, TON and Ethereum-style addresses) and refuse a network they do not know, so a mistyped address or a Cyrillic look-alike letter fails the tests and the release with them. For another network, first teach `SupportAddressProblem` in `tests/tray-ui/SupportTests.cs` to check it.
