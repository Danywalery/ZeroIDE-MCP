# ZeroIDE MCP 0.6.0

Agent swarm and API subagents in beta: several AI chats share one task, external models help the coordinator. Off by default.

## What's new since v0.5.0

- **Agent swarm (beta, off by default).** One chat opens a swarm and becomes the coordinator; other chats join with a short phrase (shown in the interface language) and take free roles. A swarm has a shared message feed, file and folder locks so nobody overwrites another member's work, wake-ups every 45 seconds and a 5-minute standby while members wait for the next job. Chats outside a swarm keep working on their own and never see it. Several swarms can run at once.
- **API subagents (beta, off by default).** Connect any OpenAI-compatible service (a Base URL and a key, encrypted with Windows DPAPI). The swarm coordinator can ask an **adviser** for a quick answer or a review, or give a **worker** a task inside one project folder: the worker edits files and runs PowerShell there under your usual permissions, approval cards, risk checks and undo, then reports back. Models are picked by task type, a failing model or service hands the task to the next one, and per-service RPM/RPH limits plus a shared hourly answer limit keep costs in check. Every call asks for approval by default.
- **One switch, with a warning.** **Settings → Subagents** turns the swarm and subagents on together. ZeroIDE first explains that the agent messenger, the swarm board and the 5-minute standby will be set to **Allowed**, and puts their previous modes back when you turn it off. Switching one of these tools off while subagents are on warns you and turns subagents off. The section has a ✦ BETA badge, a permanent **Trial feature** notice, the swarm status with a **Copy join phrase** button, a three-step “how the swarm works” card and a guide.
- **Compact subagent rooms in the tray panel.** One foldable line with a summary; active rooms are short rows and a click shows who is inside; finished rooms fold into one line and can be hidden one by one or all at once.
- **One-time image links.** Screenshots and `read_image` can return a protected link that opens once and lives about 90 seconds (`MCP_VIEW_LINK_TTL_SEC`), for chats that cannot show images but can open a page.
- **Cyrillic in Windows PowerShell 5.1.** Text from UTF-8 files no longer turns into gibberish in the PowerShell built into Windows. PowerShell 7 is not affected.
- **Fixes.** `run_command` no longer hangs when a command leaves a process holding its output (a dev server, a headless browser); a chat that reconnects with a registration ZeroIDE no longer has gets the usual access card instead of an error; an agent no longer receives its own `agent_message`, and only the tray can sign as the owner; risk assessment also checks commands passed in other request fields; permission presets no longer change the swarm, subagents or standby.
- **21 MCP tools.** New: `swarm_board` and `swarm_consult`, both beta.

Full changelog in `CHANGELOG.md`. Questions, ideas or collaboration: [Telegram @danywalery](https://t.me/danywalery).

## Коротко по-русски

- **Рой агентов (бета, по умолчанию выключен).** Несколько ИИ-чатов делят одну задачу: один чат собирает рой и раздаёт роли, остальные подключаются фразой из настроек. Общая доска заданий, закрепление файлов и ожидание следующего задания.
- **Субагенты по API (бета).** Координатор роя может поручить часть работы внешней модели через OpenAI-совместимый сервис: спросить совета или дать задачу в одной папке проекта. Каждый вызов по умолчанию ждёт подтверждения.
- **Один переключатель «Субагенты»** с предупреждением: включает рой, мессенджер агентов и ожидание заданий, а при выключении возвращает прежние режимы. Если отключить нужный рою инструмент, ZeroIDE предупредит и выключит субагентов.
- **Раздел «Субагенты»:** значок ✦ БЕТА, плашка «Пробный запуск», состояние роя, кнопка «Фраза для чата», подсказка в три шага и инструкция.
- **Компактные комнаты субагентов** в панели трея: сворачиваются в одну строку, завершённые можно скрыть.
- Одноразовые ссылки на картинки, русский текст в PowerShell 5.1 больше не ломается, исправлены повторное подключение чатов и сообщения между агентами, а run_command больше не зависает из-за фоновых процессов, оставленных командой. Инструментов теперь 21.

## Update from 0.5.0

ZeroIDE checks GitHub Releases on startup and every 12 hours and shows an update banner with **What's new**. The package is verified against `zeroide-mcp.zip.sha256`; settings, tokens and connections are kept. With auto-update on, it installs only while MCP is off. The swarm and subagents stay off until you turn them on.

## Install

1. Download **zeroide-mcp.zip** from this release, not the "Source code" archives. You can check it against **zeroide-mcp.zip.sha256**: `Get-FileHash .\zeroide-mcp.zip -Algorithm SHA256`.
2. Extract it (it unpacks into a single `zeroide-mcp` folder) and start **ZeroIDE-MCP.exe** from that folder: the setup wizard explains the app, installs it and sets up the connection to your AI (manually with guidance, or by giving a task to an AI agent on this PC). The command line still works: `powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\install.ps1` (`-Update` for an existing installation; it keeps your settings, tokens and connections).
3. Start **ZeroIDE MCP** and switch MCP on when you want access to be available.

The installer needs no administrator rights, installs to `%LOCALAPPDATA%\ZeroIDE-MCP`, downloads portable Node.js and checks its pinned SHA-256, refuses to overwrite an existing installation, never prints tokens and does not switch MCP on by itself. The tray and the server dependencies come prebuilt; nothing is compiled on your PC.

Success means a real connection from your AI client, not only a passing local check. Never paste keys or tokens into a chat or a log.

## Tests

The release build reruns all automated suites: connection registry, CLI, installer and package contract, tray connection runtime, onboarding helpers, isolated server checks, security checks, the v0.4 and v0.5 suites (now with the swarm and subagent tools) and the tray UI suite, which now also covers the Subagents switch and its warnings, the rooms card, the beta badge and the trial notice.

## Known limits

- The agent swarm and API subagents are a beta: they are just being introduced and may behave unpredictably. Keep an eye on what agents do.
- Not code-signed yet, so Windows SmartScreen may warn.
- The tray targets .NET 8 (Microsoft support ended on 10 November 2026). A move to a newer .NET is planned.
- Risk ratings are rules, not a guarantee: a harmful command they do not recognize is shown as low risk. Commands still wait for your approval by default, so read them before allowing.
- Undo covers changes made through `write_file`, `edit_file` and `file_ops`. Changes made by `run_command` are not recorded; prefer the file tools when you want them reversible.
- Not qualified yet: clean-PC onboarding with each AI client, provider-specific handover, recovery after a reboot or crash, Cloudflare and Tailscale reachability, OAuth issuer migration.
- It is not a sandbox: allowed commands run with your Windows user's permissions.
