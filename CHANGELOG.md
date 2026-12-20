# Changelog

## 0.7.0 — 2026-12-20

### Added

- «New» dots: after an update a dot marks the Settings sections, cards and tools the new version brought, and the Settings button in the tray panel. A dot goes out once you have opened the place. A new installation shows none.
- «What's new» in the language of the interface: a release text carries English and Russian, and the window and the update banner show yours. The limit is 40 000 characters instead of 8000.
- Settings → About → **What's new** tells about the installed version when no update is waiting.
- **Update pill in the tray panel.** When a newer release is found, the panel header shows **Update available** between the title and the MCP switch. It follows the update: **Updating… 42%**, **Update ready**, **Installing…**. One click opens **Settings → About**, where the update is installed. The mini panel adds “· update” to its status line.
- **One-file installer.** A release now has `ZeroIDE-MCP-Setup.exe`: download it and start it, there is nothing to extract. It checks the package inside against its SHA-256, opens the same setup wizard and removes its temporary files when the wizard closes. No administrator rights. `zeroide-mcp.zip` is still published for the built-in updater, for AI agents and for unpacking by hand; `ZeroIDE-MCP-Setup.exe /extract <folder>` gives the same files.
- **Signed build provenance.** The release workflow attests `ZeroIDE-MCP-Setup.exe` and `zeroide-mcp.zip` with `actions/attest` (SLSA build provenance signed through Sigstore) before publishing. `gh attestation verify <file> --repo Danywalery/ZeroIDE-MCP` proves the file was built by this repository's GitHub Actions from the tagged commit. Private repositories skip the step.
- **Agents look at the web pages they build.** The package carries a helper, `server/web-check.mjs`, that agents run through `run_command`. It opens a page (a file or an address) in the Edge or Chrome already on the PC, with no window and an empty profile that is deleted afterwards, and prints the visible text, console errors and failed requests. Steps walk through the page: `--click`, `--fill`, `--press`, `--select`, `--wait-for`, `--shot` for a screenshot, `--size phone`, and `--serve` for pages that use ES modules or `fetch()`. It is a bundled helper, not a separate MCP tool, and needs nothing installed; it talks to the browser through a private pipe, so no network port is opened. The server tells agents about it: a line in its instructions, a tip after an agent changes an `.html` file, a reminder when a task is closed without a look at the changed page, and a **Web pages** section in `system_info`.
- **Support the project.** **Settings → About** has a card with the author's wallets for those who want to say thanks: USDT (TRC-20), GRAM (TON network) and Bitcoin. A button copies the address. The addresses are part of the program and are never loaded from the network.
- Anonymous statistics on the number of users.
- **Delete inactive tokens in one click.** **Settings → Access** has **Delete inactive (N)** next to **+ Create token…** and next to the OAuth connections. It asks first, with how many tokens are expired, revoked or out of requests, and deletes only those; active tokens and the legacy token from `config.env` stay. For OAuth it deletes disconnected and expired connections with their access tokens.
- **Collaboration table (`collab`, beta, off by default).** Several AI chats solve one task as equals, with no coordinator. Each chat first posts the task it was given; then the table goes through ideas written blind (short theses by default; full solutions or one draft with critique as options), discussion rounds, a ranked vote (a tie goes to the owner), a plan of subtasks, work with held files and cross-review, and a joint summary. Nothing closes on a timer: a chat may join in any phase and catches up, and chats that arrive without a code within 7 minutes sit at the same table. The table's state lives in `logs/collab/<id>.json`, not in any model's context, so a chat that lost its context gets its seat and restore point back, and another chat can take over a seat. Every answer ends with the member's next step. Owner routes `/local/collab/*` for the tray. 22 MCP tools; new suite `tests/collab-v07.mjs`.
- **Two kinds of table.** «Joint solution» is the flow above. «Split work» is new: the chats split one task into parts themselves and agree who does what (Gathering → Split → Work → Wrap-up); each does its part its own way and hands it in without a vote or a review, and may hold several parts. A part is taken at once with `task add` + `claim: true`.
- **Past tables.** Read a closed table from the tray or **New table**. The history shows when it will be deleted (30 days after closing by default). **Keep forever** turns off automatic removal; **Delete now** permanently removes the table and its attachments after confirmation. Reopening a table retains its history, decisions and completed work. New table and Past tables no longer stay above other apps.
- **Task revisions and attachments.** Attach files and folders by their local paths, without copying them or creating an archive. Agents open those paths only when needed and with their existing permissions. Screenshots pasted from the clipboard still use saved copies: hover to enlarge one or click to open it. When leaving **New table**, save the task, settings, paths and screenshot copies as one local draft. Editing an active task keeps the previous version without resetting its phase or votes.
- **On-demand screenshot text.** An agent can request local Windows OCR for a single table attachment with `collab({ action: "read", attachment: "A1", ocr: true })`. This returns text instead of resending the image. Ordinary reads still deliver the picture without running OCR.
- **Always in touch.** A chat at a table hears it while it works with other tools: the answer of every other ZeroIDE tool carries the table posts that concern it (questions to it, the owner's messages, and in split work the others' progress and results), each once, marked 💬 [TABLE]. A chat that works on its part for 12 actions without a word to the table is reminded to report its progress.
- The owner sees the ideas as soon as they are written, before they open for the members; whether to hint is the owner's call.
- **Collaboration table in the tray.** The collaboration card in **Settings → Agent modes** turns it on after a window that explains the mode, the two kinds of table and the higher token spend; the `collab` tool becomes «Allowed» and gets its previous mode back when the mode is turned off. The tray header gets a table button left of the MCP switch: **New table** (kind of table, an optional task, scenario, ideas, members, rounds, an optional budget) copies the phrase for the chats. While a table is open the whole panel is the table: the phase track and whom it waits for, pause and next phase, the members with their state and approximate tokens, a block for the current phase (the members' tasks, the ideas, the discussion, the options and a tie card for the owner, a board of subtasks or parts, the summary), the owner's message line and **Table window** — the whole feed with filters, phases, members, decisions, options, parts, notes and export to Markdown. A tie blinks the tray icon and shows a balloon.
- **Automatic token cleanup** (**Settings → Access**, on by default). Every OAuth refresh adds an access token that lives one hour, and nothing removed them, so `tokens.json` grew by about 24 entries a day per connected service. Now spent OAuth access tokens are deleted an hour after they expire, and personal tokens that stopped working, as well as disconnected or expired OAuth connections, after the time you choose: at once, 1, 7 (default) or 30 days. Cleanup runs shortly after the tray starts and every 30 minutes; **Clean up now** runs it at once. A revoked token now records when it was revoked (`revokedAt`); tokens revoked by an older version start their keeping time at the first cleanup.
- **Tray chat.** Scroll through the recent conversation instead of seeing only five messages. New arrivals leave you where you were reading; jump to the latest messages when ready. The multiline editor keeps the draft and its recipient when the popup closes or a send is not confirmed. Use Enter to send and Shift+Enter for a new line. Over-limit drafts stay editable and cannot be sent until shortened.

### Changed

- **Settings → Agent modes** replaces the old **Subagents** page. Collaboration, the swarm and API subagents have separate cards. Enabling API subagents enables the swarm they need; turning the swarm off also turns API subagents off. The collaboration switch is independent.
- **Access tokens.** Newly issued personal and OAuth access tokens use the `zide_` prefix; existing `apw_` tokens remain valid. Logs redact both formats and OAuth refresh tokens.
- Internal cleanup across the server and tray removes unused private code and shares duplicate helpers without changing the public workflow.
- **Risk rules are data now.** The command risk rules and the list of sensitive files (keys, password stores, browser data) moved from `server/server.mjs` into `server/risk-rules.json`, which the server reads when it starts. The rules are the same, one to one and in the same order. A missing or broken file stops the server instead of letting it run without rules. The reason: with that list inline, Kaspersky's heuristics flagged `server.mjs` in the source archive as a trojan (`HEUR:Trojan...`), because a script that names browser password stores, `wallet.dat` and credential-dumping tools reads like a stealer to them. The package, the installer check and the tests carry the new file.
- **The tray app moved from .NET 8 to .NET 10.** Microsoft no longer supports .NET 8; .NET 10 is supported until November 2028. `ZeroIDE-MCP.exe` is 113 MB instead of 164 MB. It is built without the CET mark, so it also starts on a Windows 10 that has not been updated since early 2023, where a .NET 10 app otherwise stops at once.
- **Auto-update is on by default for new installations.** A found update is downloaded, checked against its SHA-256 and installed while the MCP server is off; the app then restarts. Existing installations keep the setting they already have (**Settings → About**).
- **No restart in the middle of the setup wizard.** An open connect wizard now counts as busy, like a running MCP server: the update waits and is applied after the wizard is closed.

### Fixed

- **Update check survives GitHub API rate limits.** When `api.github.com` returns `HTTP 403` (`X-RateLimit-Remaining: 0`) or `HTTP 429`, ZeroIDE now falls back to the non-API `github.com/.../releases/latest` redirect (reports the current version or detects a newer release without hitting the 60/hour API limit). If the fallback is also unavailable, it shows a readable rate-limit message with the reset time instead of raw `HTTP 403`.

## 0.6.1 — 2026-11-30

A fix release: tools you switch off in **Settings → Tools** now really stay off.

### Fixed

- **Switched-off standby no longer holds agents.** `await_owner` (**Keep agent connected (5 min)**) ignored the **Off** mode: agents could still call it after every task and keep the chat waiting in the tray for 5 minutes. The call is now refused at once with `TOOL_DENIED`, and the agent is told to finish its turn in the chat.
- **Switched-off agent messenger is refused too.** `agent_message` (**Agent messenger**) had the same gap and now refuses right away when it is off.
- **Clearer standby description.** The tool description no longer asks agents to wait after every task, only when the owner asked them to wait in the tray or turned holding on. Clients that cache tool lists (ChatGPT, for example) show the new text after the connection is refreshed.
- **Tests.** New guardian check G8: both tools refuse when off (no 5-minute wait), still work when allowed, and the standby description stays conditional.

## 0.6.0 — 2026-11-30

The agent swarm and API subagents arrive as a beta. Both are **off by default** and turn on together with one switch in **Settings → Subagents**.

### Added: agent swarm (beta, off by default)

- **Several AI chats on one task.** One chat becomes the coordinator: it opens a swarm and hands out roles. The other chats join with the phrase “Join the task and follow the orchestrator's instructions” (shown in the interface language) and take a free seat by themselves.
- **Inside a swarm:** a shared message feed; waiting for your turn with a check every 45 seconds; file and folder locks per role, so one member never overwrites another member's work; closing the swarm, after which every chat goes back to normal mode.
- **Chats do not get in each other's way.** Outside a swarm every chat works on its own; other chats neither see the swarm nor get invitations. A member's seat is bound to its access token and agent name, so a role survives even for chats that reconnect on every action (ClickUp, for example).
- **Turning it on.** The swarm is off on a new installation and after updating from 0.5.0. The swarm and subagents turn on with one switch in **Settings → Subagents**. ZeroIDE warns first that three tools (**Agent messenger**, **Agent swarm** and **Keep agent connected (5 min)**) will be set to **Allowed**, so chats in a swarm can message each other and wait for a job without extra approvals; turning subagents off restores their previous modes. The same section shows the swarm state (recruiting or at work) and has a **Copy join phrase** button.
- **Hard to break by accident.** Switching off a tool the mode cannot work without (agent messenger, swarm board, keep agent connected or API subagents) while subagents are on shows a warning and, once you agree, turns subagents off. If **API subagents** were off before subagents were turned on, they go back to asking for approval.
- An agent that calls a switched-off swarm gets a clear refusal (`SWARM_BETA_OFF`) and carries on alone.

### Added: API subagents (beta, off by default)

- **Helpers from external models.** The swarm coordinator can hand part of the work to another model through an OpenAI-compatible service (a Base URL and a key). Simple tasks can go to a fast, cheap model while the hard ones stay with the main model.
- **Two modes.** **Adviser:** a quick question or a review of a plan or a text. **Worker:** the model does the job itself, but only inside the one folder the coordinator assigned and with the chosen rights: read only, read and files, or files and PowerShell. Up to 40 steps; the coordinator can check progress or stop the work.
- **A worker is controlled like a regular agent:** permissions, approval cards, risk assessment, the action log and change history with undo. The report lists only the files the worker changed itself, and says so honestly if a service limit cut the model's answer short.
- **New Settings → Subagents section with a ✦ BETA badge** and a permanent **Trial feature** notice (the tool is just being introduced and may behave unpredictably). Inside: one switch for subagents and the swarm; services added one by one or as a list (up to 128 lines); allowed models; requests per minute and per hour for each service plus a shared hourly answer limit; a built-in guide that also explains the swarm step by step, and a short three-step “how the swarm works” card under the swarm status.
- **Service failures do not break the work.** A service that rejects its key is set aside for a while; if one model fails, the task moves to the next suitable one. Up to 8 attempts in total and no extra charges: the switch happens only on a refusal, before an answer exists.
- **Subagent access to the PC** is set separately: **Deny**, **With approval** or **Always allow**. A subagent can get only system info, a note the owner published or a PowerShell script the owner approved in advance, and only when ZeroIDE's general rules allow it. Paths, commands and links coming from the model itself are never run.
- **Keys stay protected.** Subagent keys and settings are encrypted with Windows' built-in protection (DPAPI), and agents cannot read these files.
- **Compact “Subagent rooms” block in the tray panel.** Visible only while subagents are on; it folds into one line with a summary (for example “1 in progress · 12 finished”). Active rooms are short rows and a click shows who is in a room; finished rooms fold into one line and can be hidden one by one (×) or all at once.
- Every subagent call asks for approval by default.

### Added: other

- **One-time image links.** Screenshots and image viewing on an agent's request can return a protected link instead of the picture: it opens once and lives about 90 seconds (`MCP_VIEW_LINK_TTL_SEC`, 10 to 600 seconds). Meant for chats that cannot show images but can open a page. The picture is kept in memory only; screenshot approval works as before.
- **Cyrillic text no longer breaks in Windows PowerShell 5.1.** The PowerShell built into Windows used to turn Cyrillic text from some files into gibberish; such files are now read correctly. Files in the legacy Windows encoding and files with an explicit encoding are read as before; PowerShell 7 is not affected.

### Changed & fixed

- **Chats reconnect without an error.** When a chat (Notion or ClickUp, for example) connects with an old registration ZeroIDE no longer has, the usual access card appears instead of an error. The new registration is saved only after the owner approves it, and the redirect address and sign-in protection are checked first.
- **Messages between agents.** An agent no longer gets its own message back. Only the tray can sign with the owner's name. A message “to all” is delivered once, to the next other agent.
- **Risk assessment** now checks a command even when it comes in another request field (`input`, `initialCommand`).
- **`run_command` no longer hangs on a leftover process.** When a command starts a process that inherits its output (a dev server, a headless browser, `Start-Process -NoNewWindow`), the call ends about 2.5 seconds after PowerShell exits and notes that the process still holds the output. Before, the call waited for that process even past the timeout, and the tray icon kept blinking.
- **Permission presets no longer touch the swarm, subagents or standby:** they have their own switch, so applying a preset neither turns them on nor off.
- **21 MCP tools (was 19):** new `swarm_board` and `swarm_consult`, both beta.

## 0.5.0 — 2026-11-20

### Added: safer agent work & undo

- **Self-protection.** File tools never read ZeroIDE MCP's own credentials (`server/config.env`, `tokens.json`, `oauth.json`, `telegram.json`, `tray-config.json`, tunnel keys) and never change its settings, journals, change history or program folder; such calls get `DENIED [PROTECTED_PATH]`. Commands that touch these files or the tray's approval channel are rated critical. `MCP_ALLOW_SELF_ACCESS=1` in `config.env` lifts the rule for owners who want that.
- **Risk assessment & autonomy controls.** Every command and file change is rated low, medium, high or critical by transparent rules: wiping a disk or restore points, weakening Defender or the firewall, extracting saved credentials, keyloggers, downloading and running code, granting administrator rights, recursive or forced deletion, destructive Git commands and more. By default an `allow` rule no longer lets a high-risk call through silently, and a temporary grant for a whole tool never covers a critical call. In **Settings → Tools (Execution)**, separate toggles control **High-risk & Red-Flag protection** and **Critical action protection (Critical)** (with confirmation) — disabling both gives trusted setups full unattended autonomy while `system_info` reports the active mode.
- **Approval cards with risk and a diff.** The card says in plain words what the call can do and why it was rated so; file writes and edits show the change itself (added and removed lines). For a critical call the default button is **Deny**, and the only way to allow it is **Allow this once**.
- **Change history, undo & built-in File Compare window.** Before `write_file`, `edit_file` or `file_ops` overwrites, edits, moves or deletes a file, the previous version goes to ZeroIDE history (`%LOCALAPPDATA%\ZeroIDE-MCP\history`, kept 30 days) instead of a `.bak` next to the file. Results report a `change_id`. Settings: `MCP_HISTORY_DIR`, `MCP_HISTORY_DAYS`, `MCP_BACKUP_MODE=history|sidecar|both` (`sidecar` brings back the `.bak` copies). The new **Settings → Changes** section (and **Agent changes (undo)…** in the tray menu) lets you filter recent changes (**All changes**, **Today**, **Deletions**), revert any edit/delete/move/creation with **Undo** (reversible), reveal files in Explorer via **Show in folder**, and inspect modifications in the new built-in **File Compare (diff)** window with Before/After line numbers, `+N / −M` header chips, **Changes only** / **Full file** toggle, **Wrap lines** toggle, clickable skipped-line dividers, **Copy diff** (`Ctrl+C`), **Show in folder**, and **Undo change**.

### Added: live tray collaboration, Telegram alerts & built-in updates

- **Multi-agent collaboration & two-way tray chat.** Tools support an optional `agent` identifier (`QA Demo Agent`, `Claude · Landing`, etc.). The tray popup **panel** (`TrayMenuMode: "panel"`, now the default) includes a redesigned **Task Card** with progress chips, elapsed time and structured `Now` / `Done` / `Next` sections, a collapsible **Write to agent** dialogue thread, and click-to-expand support (`Show full ▾` / `Collapse ▴`) for long model responses in both the top banner and chat bubbles.
- **One-way Telegram alerts (Settings → Notifications).** Receive notifications in Telegram when a task finishes, an agent sends a message or an approval card waits for your decision. Configured through a matching ZeroIDE-styled dialog with `/start` chat auto-detection and test delivery; credentials live in self-protected `telegram.json`, with automatic secret redaction and HTML escaping.
- **Built-in updates (Danywalery/ZeroIDE-MCP).** Automatically checks GitHub Releases on startup and every 12 hours (`CheckUpdatesEnabled = true` by default). Displays a dismissible update banner across Settings tabs, a sidebar dot indicator on **About**, an in-app **What's new** changelog dialog (`UpdateNotesDialog`), and an **Updates** card in **About** with manual **Check now** / **Install** controls. Auto-installation (`AutoUpdateEnabled = false` by default) verifies `SHA-256` against `zeroide-mcp.zip.sha256`, rejects Zip Slip / machine-local state files, and waits until the MCP server goes offline before applying via `installer/install.ps1 -Update`.

### Added: MCP tools (14 → 19 in total)

- `file_ops`: copy, move or rename, delete (reversibly via ZeroIDE history trash) and create folders without a shell.
- `system_info`: Windows version, CPU, memory, disks, displays and developer tools, plus how ZeroIDE is configured for the calling agent (project folder, confinement, scope, tool permissions, active risk gate mode, active grants, undo history location).
- `read_image`: inspect local image files (PNG, JPEG, GIF, BMP, ICO, WebP); large images are downscaled on the PC; defaults to `ask` in Settings → Tools.
- `agent_message`: explicit agent-to-owner/peer communication for multi-agent runs.
- `await_owner`: optional 5-minute standby window after finishing a task (`deny` by default in Settings → Tools; preserved across permission presets; `"5 min"` pill hidden when disabled). Holds the MCP connection live while you test the result on your PC so you can send quick follow-up tweaks directly from the tray's **Write to agent** chat in the exact same context — especially useful with web chats where closing the turn otherwise requires switching back to the browser and prompting the agent from scratch.
- Enhanced `edit_file` (atomic multi-replacement `edits[]` and `replaceAll`) and `user_message` (optional `open` link, file or folder — the banner displays an **Open** button; nothing opens automatically, and programs/scripts are forced to reveal-only in Explorer; stronger server nudges to keep `task_status` and `user_message` updated).

### Changed & Fixed

- **New ZeroIDE brand identity:** vector & icon logo across `ZeroIDE-MCP.exe`, taskbar, 32×32 tray status icons, setup wizard, Settings and dialogs.
- **Modern default tray & clearer controls:** `TrayMenuMode` defaults to `"panel"`; all 19 server tools appear in Settings → Tools; clicking the local status banner button opens the setup wizard directly on the internet/ngrok step.
- **Reliable desktop launching (`DesktopLauncher`):** opening provider key pages, **Show in folder** (including spaces, Cyrillic paths and deleted-file parent folder fallback), agent message **Open** links, screenshot folder and dashboard links now explicitly target the interactive desktop (`winsta0\default`); added a working **Open key page** button directly inside the TopMost secret entry dialog.
- **Installer & testability:** `installer/install.ps1` adds `-InstallDir` support and migrates `telegram.json`; `ZEROIDE_INSTANCE_ID` supports isolated side-by-side tray instances; `/approval/simulate-click` works only when `ZEROIDE_TEST_SIMULATE_CLICK=1`.
- **One version & expanded CI coverage:** aligned to `0.5.0` everywhere; automated test suite expanded to 10 suites / 563 checks (`guardian-v05.mjs` 79 checks, `TrayUiTests` 119 checks, `RuntimeTests` 80 checks, plus `server-proof`, `security-v04`, `isolated-v04`, `connections-v2`, `cli-smoke`, `installer-smoke`, and `onboarding-helpers`).

## 0.4.0 — 2026-11-15

### Added: setup wizard for people, not only agents

- `ZeroIDE-MCP.exe` started from the unpacked release package opens a setup wizard instead of creating a stray portable copy inside the zip folder. It explains what the app does, offers **Manually, with guidance** or **With an AI agent on this PC** (copies a task that points at `AGENT_INSTALL.md`), runs a preflight (package files, ports 39011/39012, existing or legacy installation) and then runs the same `installer/install.ps1` the agent path uses, with progress and a log.
- After installation the app opens the connection part of the wizard once: which AI (an agent on this PC, ChatGPT, Claude, Notion, another computer), then local access or internet access. For a web chat it recommends ngrok and drives the shipped `tools/Setup-Ngrok.ps1` helper, so the manual path and the agent path share one implementation: protected key entry, launch consent, address check and activation all happen in the app. Cloudflare Tunnel, Tailscale and existing addresses go through "Enter the address" or a task for an agent. The last screen hands off to the AI client with the URL, generic sign-in steps and a live "client connected" check.
- **Setup wizard** button in Connection reopens the wizard. `tray-config.json` gains `SetupCompleted`.
- `installer/install.ps1 -Update` replaces the app, server and helpers of an existing installation and keeps `config.env`, `tray-config.json`, tokens, connections and logs; the app must be closed. The fresh-install path is unchanged.
- The release zip ships `ZeroIDE-MCP.exe` at the package root (double-click = wizard); the installer also accepts `tray/build/ZeroIDE-MCP.exe` from a source build.
- An interrupted installation (folder without `tray-config.json`) is completed on the next run instead of being refused; the generated MCP token is kept.

### Added: Tailscale and Cloudflare Tunnel helpers

- `tools/Setup-Tailscale.ps1`: private access from the owner's other computers. Installs signed official Tailscale when missing (visible installer, administrator prompt), waits for the owner's sign-in (opens the auth page), requires HTTPS certificates in the tailnet (`waiting_for_owner` / `ENABLE_HTTPS` with the admin URL otherwise), picks a free Serve port (443, 8443, 10000; existing Serve/Funnel configs are never touched) and runs a foreground `tailscale serve` through the coordinator, so the app starts and stops it with MCP. Scope `Private`.
- `tools/Setup-Cloudflare.ps1 -Hostname <public hostname>`: the owner creates the tunnel and its public hostname in Cloudflare Zero Trust; the helper installs signed official cloudflared when missing, asks for the tunnel token in the protected PC window and runs `cloudflared tunnel run --token-file` through the coordinator.
- The wizard's provider screen drives all three helpers; Start switches MCP on, clears a failed attempt's progress and draft, and passes the installation folder explicitly. Owner prompts (key entry, launch consent) are now shown on top of other windows.

### Added: Uninstall

- Settings gains an **Uninstall** section (between Screenshots and About). It lists what is removed and what stays, asks for confirmation, stops the server and managed connections, removes the autostart entry and the Start Menu shortcut, exits, and a detached PowerShell deletes the installation folder with all local data. Accounts and tunnels at ngrok, Cloudflare and Tailscale, and the Tailscale app itself, stay.

## 0.3.0 — 2026-11-11

First public release: 0.3.0-rc.1 plus the changes below.

### Renamed: one product name, ZeroIDE MCP

- The Windows app is now `ZeroIDE-MCP.exe` (was `AgentPowerTray.exe`), the install folder is `%LOCALAPPDATA%\ZeroIDE-MCP` (was `%LOCALAPPDATA%\AgentPower`) and the Start menu shortcut is **ZeroIDE MCP**. The release package is `zeroide-mcp.zip`; the npm package and the MCP server name are `zeroide-mcp`.
- Internal identifiers follow the same name: .NET namespace `ZeroIDE.Mcp`, single-instance mutex `ZeroIDE-MCP.SingleInstance`, autostart value `ZeroIDE-MCP`, tray control header `X-ZeroIDE-Control`. The tray and the server ship together, so nothing has to be changed by hand.
- **Migration:** an existing `%LOCALAPPDATA%\AgentPower` installation is not moved or modified. The installer stops when it finds one, so two copies never compete for the same ports; the owner decides whether to keep, migrate or delete it.
- When no project folder is configured, the tray now falls back to the user profile instead of a developer folder on the Desktop.

### Changed

- One version everywhere: `agent-manifest.json`, `server/package.json` and the tray are 0.3.0, and the server reports 0.3.0 in MCP `serverInfo`, `/health` and `/local/status` instead of the old internal numbers 2.0.0 and 2.0.0-win.5.

## 0.3.0-rc.1 — 2026-11-10

Release candidate. The repository is prepared for publication; the server, tray and installer changes below were prepared on the same day.

### Repository

- Internal design specs, agent briefs, handoff notes, scratch scripts, old test fixtures and machine-specific deploy checks are no longer in the repository.
- `server/server-v04.mjs` is now `server/server.mjs`; the stale pre-i18n `server/server.mjs` was removed. Nothing changes for users: the tray still starts `server\server.mjs` from the installation.
- New README in English and Russian (`README.ru.md`), `docs/BUILDING.md` and `THIRD_PARTY_NOTICES.md`. Release notes moved to `docs/RELEASE_NOTES.md`. The release package now includes `LICENSE` and `THIRD_PARTY_NOTICES.md`.
- License: MIT No Attribution (MIT-0).
- Versions aligned: `agent-manifest.json` and `server/package.json` 0.3.0-rc.1, tray 0.3.0.

### Security

- The server fails closed: when no credentials are configured, every request gets 401 instead of open access. An unreadable `tokens.json` no longer leaves the server without authentication.
- `?token=` in the URL is no longer accepted by default. **Migration:** clients must send `Authorization: Bearer <token>`. To keep an old client working for a while, set `MCP_ALLOW_QUERY_TOKEN=1` in `config.env`. Each use is logged (without the token) and the server warns at startup.
- New limits for failed authentication, OAuth and discovery routes, client registration, authorization requests and waiting consent requests. Request body size limits per route (64 KB on small routes, 50 MB on `/mcp`).
- Errors are returned as JSON without stack traces. Tool annotations match what the tools do, and tool descriptions no longer mention a VPS.
- Release builds of the tray app no longer contain the build machine's folder paths (`ContinuousIntegrationBuild` for Release in `tray/ZeroIDE-MCP.csproj`).
- The installer checks the SHA-256 of the downloaded Node.js archive against a pinned value before unpacking it.
- `.gitignore` also excludes `oauth.json`, `audit.jsonl` and `journal.jsonl`.

### Changed

- Portable Node.js in the installer: 20.18.1 (end of life since 2026-04-30) → 24.22.2 LTS. The release workflow uses Node 24.
- Tray: sample commands and paths in the interface use a neutral demo folder instead of the developer's own. Chart previews go to `--preview-out=<folder>`, `ZEROIDE_PREVIEW_DIR`, the checkout's `output\charts` or `%TEMP%\zeroide-previews`. The "Online" status shows the public host of the selected connection.
- `search_files` accepts a single file, reads UTF-16, BOM and CRLF files, and reports a missing path as an error.

### Fixed

- The installer no longer fails on a second run when `%TEMP%` is an 8.3 short path (seen on an account with a non-ASCII name). Temporary Node.js files are removed after unpacking.

### Tests

- New `tests/security-v04.mjs`: 68 checks on isolated servers, added to the release workflow.
- New `tests/isolated-v04.mjs` runs the older v0.4 suites (`smoke-v04`, `phase3-v04`, `dcr-policy-test`, `oauth-test`; 61 checks) on isolated servers with free ports instead of a prepared folder and the fixed port 39021. Added to CI and the release workflow.
- `oauth-test`: the registration check follows the current policy (unknown HTTPS sites may register and the owner decides; plain-HTTP remote redirects are refused).
