# ZeroIDE MCP 0.7.0

A one-file installer, an update pill in the tray panel and a «new» dot on everything an update brings.

## New in 0.7.0

- **One-file installer.** Download `ZeroIDE-MCP-Setup.exe` and start it: there is nothing to extract. It checks the package inside against its SHA-256, opens the setup wizard and removes its temporary files when the wizard closes. No administrator rights. `zeroide-mcp.zip` is still published for the built-in updater, for AI agents and for unpacking by hand.
- **Update pill in the tray panel.** When a newer release is found, the panel header shows **Update available**, then **Updating… 42%**, **Update ready** and **Installing…**. One click opens **Settings → About**, where the update is installed.
- **«New» dots.** After an update a dot marks the Settings sections, cards and tools the new version brought, and the Settings button in the tray panel. A dot goes out once you have opened the place. A new installation shows none.
- **«What's new» in your language.** A release text now carries English and Russian, and the window and the update banner show the one that matches the interface. **Settings → About → What's new** also tells about the installed version when no update is waiting.
- **Auto-update is on by default for new installations.** An existing installation keeps the setting it already has (**Settings → About**). An update is no longer installed in the middle of the setup wizard: it waits until the wizard is closed.
- **.NET 10** instead of .NET 8, which Microsoft no longer supports. The installer got smaller.
- **Support the project.** Wallets for those who want to say thanks (USDT TRC-20, GRAM, BTC): **Settings → About**.
- Anonymous statistics on the number of users.

## Earlier, in 0.6 (if you are updating from 0.5.0)

- **Agent swarm (beta, off by default).** Several AI chats share one task: one chat opens a swarm and hands out roles, the others join with a short phrase. A shared message feed, file and folder locks, a 5-minute standby between jobs.
- **API subagents (beta, off by default).** The swarm coordinator can ask any OpenAI-compatible service for advice or give it a task inside one project folder. Every call asks for approval by default.
- **One switch.** **Settings → Subagents** turns both on and warns about the three tools it sets to **Allowed**.
- One-time image links, readable Cyrillic in Windows PowerShell 5.1, `run_command` no longer hangs on a process a command left behind, and tools switched off in **Settings → Tools** really stay off (0.6.1). 21 MCP tools.

Full changelog in `CHANGELOG.md`. Questions, ideas or collaboration: [Telegram @danywalery](https://t.me/danywalery).

## Update from 0.5.0 or 0.6

ZeroIDE checks GitHub Releases on startup and every 12 hours and shows an update banner with **What's new**. The package is verified against `zeroide-mcp.zip.sha256`; settings, tokens and connections are kept. With auto-update on, it installs only while MCP is off. The swarm and subagents stay off until you turn them on.

## Install

1. Download **ZeroIDE-MCP-Setup.exe** from this release, not the "Source code" archives. You can check it against **ZeroIDE-MCP-Setup.exe.sha256**: `Get-FileHash .\ZeroIDE-MCP-Setup.exe -Algorithm SHA256`.
2. Start it: the setup wizard explains the app, installs it and sets up the connection to your AI (manually with guidance, or by giving a task to an AI agent on this PC). The command line still works with **zeroide-mcp.zip** from the same release, extracted: `powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\install.ps1` (`-Update` for an existing installation; it keeps your settings, tokens and connections).
3. Start **ZeroIDE MCP** and switch MCP on when you want access to be available.

The installer needs no administrator rights, installs to `%LOCALAPPDATA%\ZeroIDE-MCP`, downloads portable Node.js and checks its pinned SHA-256, refuses to overwrite an existing installation, never prints tokens and does not switch MCP on by itself. The tray and the server dependencies come prebuilt; nothing is compiled on your PC.

Success means a real connection from your AI client, not only a passing local check. Never paste keys or tokens into a chat or a log.

## Known limits

- The agent swarm and API subagents are a beta: they are just being introduced and may behave unpredictably. Keep an eye on what agents do.
- Not code-signed yet, so Windows SmartScreen may warn.
- Risk ratings are rules, not a guarantee: a harmful command they do not recognize is shown as low risk. Commands still wait for your approval by default, so read them before allowing.
- Undo covers changes made through `write_file`, `edit_file` and `file_ops`. Changes made by `run_command` are not recorded; prefer the file tools when you want them reversible.
- It is not a sandbox: allowed commands run with your Windows user's permissions.

## По-русски

Установщик одним файлом, плашка обновления в панели трея и точка «новое» на всём, что принесло обновление.

### Новое в 0.7.0

- **Установщик одним файлом.** Скачайте `ZeroIDE-MCP-Setup.exe` и запустите: распаковывать ничего не нужно. Он сверяет пакет внутри с его SHA-256, открывает мастер установки и убирает временные файлы, когда мастер закрыт. Права администратора не нужны. `zeroide-mcp.zip` по-прежнему публикуется: для встроенного обновления, для ИИ-агентов и для ручной распаковки.
- **Плашка обновления в панели трея.** Когда найден новый релиз, в шапке панели появляется «Доступно обновление», затем «Обновление… 42%», «Обновление готово» и «Установка…». Клик открывает «Настройки → О программе», где обновление устанавливается.
- **Точки «новое».** После обновления точка отмечает разделы настроек, карточки и инструменты, которые принесла новая версия, и кнопку «Настройки» в панели трея. Точка гаснет, когда вы открыли это место. После новой установки точек нет.
- **«Что нового» на вашем языке.** Текст релиза теперь содержит английскую и русскую части, а окно и баннер обновления показывают ту, что совпадает с языком интерфейса. «Настройки → О программе → Что нового» рассказывает и об установленной версии, когда обновлений нет.
- **Автообновление включено по умолчанию для новых установок.** Уже установленная программа сохраняет свою настройку («Настройки → О программе»). Обновление больше не ставится посреди мастера установки: оно ждёт, пока мастер закроют.
- **.NET 10** вместо .NET 8, который Microsoft больше не поддерживает. Установщик стал меньше.
- **Поддержать проект.** Кошельки для тех, кто хочет сказать спасибо (USDT TRC-20, GRAM, BTC): «Настройки → О программе».
- Анонимная статистика о количестве пользователей.

### Коротко о 0.6 (если обновляетесь с 0.5.0)

- **Рой агентов (бета, по умолчанию выключен).** Несколько ИИ-чатов делят одну задачу: один чат собирает рой и раздаёт роли, остальные подключаются короткой фразой. Общая лента сообщений, закрепление файлов и папок, ожидание следующего задания до 5 минут.
- **Субагенты по API (бета, по умолчанию выключены).** Координатор роя может спросить совета у любого OpenAI-совместимого сервиса или дать ему задачу в одной папке проекта. Каждый вызов по умолчанию ждёт подтверждения.
- **Один переключатель.** «Настройки → Субагенты» включает и рой, и субагентов и предупреждает, что три нужных рою инструмента начнут работать без подтверждений.
- Одноразовые ссылки на картинки, русский текст в PowerShell 5.1 больше не ломается, `run_command` не зависает из-за процессов, оставленных командой, а инструменты, выключенные в «Настройки → Инструменты», действительно выключены (0.6.1). Инструментов 21.

### Обновление и установка

При обновлении настройки, токены и подключения сохраняются; рой и субагенты остаются выключенными, пока вы их не включите. Для новой установки скачайте `ZeroIDE-MCP-Setup.exe` из этого релиза и запустите. Программа пока не подписана, поэтому Windows SmartScreen может предупредить.
