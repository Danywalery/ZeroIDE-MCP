<div align="center">

# ZeroIDE MCP

**Let any AI agent control your Windows PC — from a chat in the browser, from another computer or from anywhere else — but only while you allow it.**

<p align="center">
  <a href="https://github.com/Danywalery/ZeroIDE-MCP/releases/latest/download/ZeroIDE-MCP-Setup.exe"><img src="docs/media/buttons/download-en.svg" height="36" alt="Download ZeroIDE-MCP-Setup.exe"></a>&nbsp;&nbsp;<a href="https://danywalery.github.io/zeroide-mcp-site/"><img src="docs/media/buttons/website-en.svg" height="36" alt="ZeroIDE MCP Website"></a>&nbsp;&nbsp;<a href="https://danywalery.github.io/zeroide-mcp-site/#live"><img src="docs/media/buttons/demo-en.svg" height="36" alt="Live Demo in Browser"></a>&nbsp;&nbsp;<a href="https://github.com/Danywalery/ZeroIDE-MCP/releases/latest"><img src="docs/media/buttons/release-en.svg" height="36" alt="Releases"></a>&nbsp;&nbsp;<a href="https://t.me/danywalery"><img src="docs/media/buttons/telegram.svg" height="36" alt="Telegram @danywalery"></a>
</p>

[v0.7.0](https://github.com/Danywalery/ZeroIDE-MCP/releases/latest) · [Install](#install) · [Connections](CONNECTIONS.md) · [Security](SECURITY.md) · [Telegram @danywalery](https://t.me/danywalery) · [Русская версия](README.ru.md)

[![Danywalery/ZeroIDE-MCP MCP server](https://glama.ai/mcp/servers/Danywalery/ZeroIDE-MCP/badges/score.svg)](https://glama.ai/mcp/servers/Danywalery/ZeroIDE-MCP)

</div>

ZeroIDE MCP is an [MCP](https://modelcontextprotocol.io) server with a Windows tray app. Any AI client that supports MCP (Claude, ChatGPT, Cursor, Codex, Notion and others) gets tools to run PowerShell commands and work with files on this PC. The server is off by default: you switch it on in the tray for as long as you need it, approve sensitive actions and see every call in the audit log.

> **Status: 0.7.0.** New: a one-file installer (`ZeroIDE-MCP-Setup.exe`), a collaboration table, scrollable tray chat, an update pill and «new» dots. The collaboration table, agent swarm and API subagents are opt-in betas in **Settings → Agent modes**. Since 0.5.0: risk cards with a diff, self-protection and undo of agent changes in **Settings → Changes**. Manual installation with a step-by-step wizard, no agent needed. CI runs the automated suites; the manual path was tested on a clean PC (install, ngrok) and on a development PC (Tailscale, uninstall); the one-file installer has so far been run on a development PC only. Not all AI clients have been tested. See [Known limits](#known-limits).

## Demo

See ZeroIDE MCP in action.

https://github.com/user-attachments/assets/525d61c6-c8bc-4902-a694-90eb2ba04891

## What it is for

- **Any agent, wherever it runs.** A web chat in the browser (ChatGPT, Claude, Notion or another one with MCP support), a coding agent on this PC (Claude Code, Cursor, Codex) or an agent on another computer: each of them can control this PC with the same tools. The agent does not have to run on the PC it controls.
- **Several PCs from one place.** Install ZeroIDE MCP on each computer and add each one to your AI client as a separate MCP server. One agent can then run a single task across several PCs at once: for example, build on one, test on another and collect the results on a third. An agent running on one of your PCs can control the others the same way.
- **Over your own private network.** Computers in your [Tailscale](https://tailscale.com) network (tailnet) reach each other without a public address, so an agent on one PC can lead a task on the others inside the tailnet. For a cloud AI there is a public HTTPS address through ngrok, Cloudflare Tunnel or your own server.

Each PC keeps its own approvals, tokens and audit log: a token for one PC does not work on another.

![Examples of MCP tools for commands, files, images, messages, PC info and agent coordination](docs/media/tools.png)

## Features

- **22 MCP tools:** PowerShell commands (including background jobs and their output), files (read, write, edit, list, search, copy, move, delete), images, system info, task status, messages to the owner with an **Open** button, messages between agents, an optional 5-minute standby (`await_owner`), screenshots, the audit log, an agent journal, the agent swarm tools (beta) and the collaboration table (`collab`, beta), where several chats solve one task as equals.
- **Agents look at the web pages they build.** A bundled helper opens a page in a hidden browser: the Edge or Chrome already on the PC, with no window and an empty profile, nothing to install. The agent gets the visible text, console errors, failed requests and screenshots, and can click and type its way through the page. ZeroIDE reminds an agent that has changed a page to look at it before reporting the work done.
- **Agent swarm and API subagents (beta, off by default).** Several AI chats can share one task: one becomes the coordinator, the others join with a short phrase and take roles, with a shared task board and file locks so nobody overwrites another chat's work. The coordinator can also hand work to external models over an OpenAI-compatible API: as an adviser, or as a worker inside one project folder under your usual approvals. In **Settings → Agent modes**, enable the swarm by itself or enable API subagents, which also turns the swarm on. Turning the swarm off also turns API subagents off.
- **Off by default.** The server listens on 127.0.0.1 only and runs only while it is switched on in the tray. Switching it off or exiting the tray closes access through the app.
- **Approvals.** By default reading is allowed, while writing or editing files and running commands wait for your confirmation in the tray.
- **Risk cards.** Every command and file change is rated low, medium, high or critical; the approval card explains the risk in plain words and shows the diff of a file change. A critical call defaults to **Deny** and can only be allowed once.
- **Undo of agent changes.** Before an agent overwrites, edits or deletes a file, the previous version is kept in ZeroIDE history for 30 days. **Settings → Changes** (or **Agent changes (undo)…** in the tray menu) lists the changes with **Undo** and **Compare**.
- **Self-protection.** Agents cannot read ZeroIDE's own tokens or change its settings, journals and history through MCP tools.
- **Access control.** OAuth sign-in that you approve in the tray, or named tokens with a scope (read, read-write or full), an optional folder they cannot leave, an expiry date and a request limit. Tokens can be rotated and revoked.
- **Remote access of your choice.** Local only, a private network such as Tailscale, ngrok, Cloudflare Tunnel with your own domain, or your own SSH server. Accounts and domains are yours; the project runs no gateway of its own. See [CONNECTIONS.md](CONNECTIONS.md).
- **Audit.** Every tool call is logged, with secrets masked.

It is **not a sandbox**: allowed commands run with your Windows user's permissions. Treat every connection as remote code execution on the PC and read [SECURITY.md](SECURITY.md).

## Requirements

- Windows 10 or 11, x64, PowerShell 5.1 or later. No administrator rights needed.
- Internet during installation: portable Node.js is downloaded and checked against a pinned SHA-256.
- An AI client with MCP support. Cloud and web clients need a reachable HTTPS address, for example through ngrok. An agent on another of your PCs can use a private network such as Tailscale instead.

## Install

Watch a real setup and first task with Notion.

https://github.com/user-attachments/assets/d63313c4-a18b-4e34-800a-dda48920bb82

Prefer to do it by hand? Since 0.4.0 the setup wizard walks you through install and connection step by step, no agent needed.

https://github.com/user-attachments/assets/bf236d57-153f-4582-bf66-d85fc6aa6133

1. Open the **Releases** page of this repository and download `ZeroIDE-MCP-Setup.exe` (not the "Source code" archives). You can compare its hash with `ZeroIDE-MCP-Setup.exe.sha256`:
   ```powershell
   Get-FileHash .\ZeroIDE-MCP-Setup.exe -Algorithm SHA256
   ```
   To prove the file was built by this repository's GitHub Actions from the published source, not by hand, use [GitHub CLI](https://cli.github.com/) (releases from 0.7.0 on):
   ```powershell
   gh attestation verify .\ZeroIDE-MCP-Setup.exe --repo Danywalery/ZeroIDE-MCP
   ```
2. Start the downloaded file. There is nothing to extract: it unpacks what it needs by itself and opens the setup wizard. The wizard explains what the app does and offers two ways in.
   - **Manually, with guidance.** The wizard installs everything, then asks which AI you want to connect (an agent on this PC, ChatGPT, Claude, Notion, another computer) and walks you through the connection. For a web chat it recommends ngrok and does the technical part; you only sign in to ngrok, paste the key into the app's window and approve the launch. For another computer of yours it sets up Tailscale (installs it if needed, waits for your sign-in, publishes the server inside your tailnet with Tailscale Serve). With your own domain it runs cloudflared for a Cloudflare Tunnel you create in Zero Trust. An address of your own goes in as "I already have an address".
   - **With an AI agent on this PC.** The wizard gives you a task to paste into Claude Code, Cursor, Codex or another agent; the agent follows `AGENT_INSTALL.md` from the package.
   If you prefer the command line, take `zeroide-mcp.zip` from the same release (or get the same files with `ZeroIDE-MCP-Setup.exe /extract <folder>`) and run the installer yourself: `powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\install.ps1` (add `-Update` to update an existing installation).
3. Switch MCP on in the tray when the AI needs access. To remove everything later, use **Uninstall** in Settings: it stops connections, deletes the installation folder with all tokens and logs, the Start Menu shortcut and the autostart entry. The connection wizard is always available again under **Connection**; [docs/AGENT_CONNECTIONS.md](docs/AGENT_CONNECTIONS.md) has the details for agents.

The installer puts everything in `%LOCALAPPDATA%\ZeroIDE-MCP`, never prints tokens and does not switch MCP on by itself. It uses the local ports 39011 and 39012. Windows SmartScreen may warn about an unsigned file when you start the setup; it is the file published in the release, and its hash and build attestation can be checked as shown above.

## Repository layout

| Path | Contents |
|---|---|
| `server/` | MCP server for Node.js (`server.mjs`), its risk rules (`risk-rules.json`) and the token CLI (`tokens-cli.mjs`) |
| `tray/` | Tray app (C#, .NET 10, Windows Forms): starts and stops the server and the connection, approvals, access, journal |
| `installer/` | `install.ps1` for the release package |
| `tools/` | Connection and onboarding helpers used by the installer and by agents |
| `tests/` | Automated tests; they run isolated and never touch an installed copy |
| `docs/` | Agent connection guide, building from source, release notes |
| `AGENT_INSTALL.md`, `agent-manifest.json` | Entry point for an AI agent that installs from the release package |

## Building from source

The repository holds source only; releases are built by GitHub Actions. To build and test locally, see [docs/BUILDING.md](docs/BUILDING.md).

## Known limits

- The release package and the tray app are not code-signed yet, so Windows SmartScreen may warn.
- The collaboration table, agent swarm and API subagents are opt-in betas and may behave unpredictably.
- Not yet fully tested: installation and onboarding across all scenarios and AI clients; recovery after a reboot or crash; public access through Cloudflare or Tailscale Funnel.
- Tailscale has no built-in helper in the tray yet: an agent sets it up by hand using the general connection steps in [docs/AGENT_CONNECTIONS.md](docs/AGENT_CONNECTIONS.md). Access over a tailnet address was checked during development.
- Request limits count per client address as the server sees it. Behind a tunnel all remote traffic shares one address.

## Code signing policy

Releases are not code-signed yet: ZeroIDE MCP is applying to the [SignPath Foundation](https://signpath.org/) program for open source projects. Once approved: Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/). What is signed, how releases are built and who approves them: [CODE_SIGNING.md](CODE_SIGNING.md). Privacy policy: [PRIVACY.md](PRIVACY.md).

## License

[MIT No Attribution (MIT-0)](LICENSE). Third-party components keep their own licenses, see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
