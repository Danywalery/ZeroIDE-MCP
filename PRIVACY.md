# Privacy policy

[По-русски](#по-русски)

ZeroIDE MCP runs on your PC. It never sends your files, commands, prompts, tool results, audit log, agent journal or tokens to the project or its author. Below is every way it uses the network, who receives what and how to switch it off.

## Connections you set up

- **AI clients.** The MCP server listens only on `127.0.0.1` (ports 39011 and 39012). It is reachable from outside only through a connection you create: ChatGPT, Claude, Notion, an agent on this PC or on another computer of yours. Such a client receives what its agent asks for and you allow; commands wait for your approval by default. The client's own privacy policy applies.
- **Tunnels.** ngrok, Cloudflare Tunnel or Tailscale carry that traffic when you choose them. Their programs are downloaded from their publishers (bin.equinox.io, github.com/cloudflare/cloudflared, pkgs.tailscale.com) only when you pick that kind of connection. The tunnel provider's privacy policy applies.
- **Telegram alerts** (off by default). Go to `api.telegram.org` with the bot token and chat you entered, so only to your own bot. Telegram's privacy policy applies.
- **API subagents** (beta, off by default). The swarm coordinator sends its question or task to the OpenAI-compatible service you configured. Every call asks for your approval by default. That service's privacy policy applies.
- **Web pages agents check.** The bundled `server/web-check.mjs` opens a page an agent asks for in the Edge or Chrome already on this PC, with an empty profile deleted afterwards. The page loads whatever it loads in a normal browser.

## What the app does by itself

- **Installation.** The installer downloads portable Node.js from `nodejs.org` and checks its pinned SHA-256.
- **Update check.** On startup and every 12 hours the tray asks the GitHub API (`api.github.com`) about new releases of this repository, and downloads an update from GitHub when you install it or auto-update is on. The request carries nothing about you beyond what any HTTPS request shows (your IP address and `User-Agent`). Switch: **Settings → About**. GitHub's privacy statement applies.
- **Anonymous usage statistics.** At most two tiny requests a day to `https://zide.danywalery.cfd/v1/app`: app version, Windows generation, interface language, the country set in Windows, the week of installation, the kind of connection and three yes/no counters. No identifier of the PC, the user or the installation. The setup wizard asks about it (checkbox **Send anonymous usage statistics** with a link to the full description), and it can be switched off at any time in **Settings → About**. Everything that is sent, field by field, and how the collector treats IP addresses: [docs/USAGE_STATS.md](docs/USAGE_STATS.md).

Nothing else leaves the PC on the app's own initiative.

## What stays on your PC

Settings, tokens, logs, the audit log, the agent journal and the undo history are kept in `%LOCALAPPDATA%\ZeroIDE-MCP`. **Settings → Uninstall** removes that folder with everything in it, the Start Menu shortcut and the autostart entry.

## Contact

Questions: [GitHub issues](https://github.com/Danywalery/ZeroIDE-MCP/issues) or [Telegram @danywalery](https://t.me/danywalery). Security issues: [SECURITY.md](SECURITY.md).

## По-русски

ZeroIDE MCP работает на твоём ПК и никогда не отправляет проекту или автору файлы, команды, запросы к ИИ, результаты инструментов, журнал аудита, журнал агента и токены.

- **Подключения, которые настраиваешь ты.** Сервер слушает только `127.0.0.1`; снаружи он доступен только через твоё подключение (ChatGPT, Claude, Notion, агент, другой ПК) и туннель, который ты выбрал (ngrok, Cloudflare, Tailscale). Telegram-уведомления и субагенты по API по умолчанию выключены и идут только в твой бот и в тот сервис, который ты указал. Действуют политики этих сервисов.
- **Установка.** Установщик скачивает портативный Node.js с `nodejs.org` и сверяет закреплённый SHA-256.
- **Проверка обновлений.** При запуске и раз в 12 часов запрос к GitHub API о новых релизах. Выключается в «Настройки → О программе».
- **Анонимная статистика.** Не больше двух коротких запросов в сутки на `zide.danywalery.cfd` без идентификаторов. Мастер установки спрашивает о ней галочкой, выключается в «Настройки → О программе». Полностью: [docs/USAGE_STATS.md](docs/USAGE_STATS.md).
- **На ПК остаётся** всё остальное, в `%LOCALAPPDATA%\ZeroIDE-MCP`. «Настройки → Удаление» удаляет эту папку целиком.
