# ZeroIDE MCP 0.7.0

A one-file installer, a collaboration table, scrollable agent chat, an update pill in the tray panel and «new» dots.

## New in 0.7.0

- **Collaboration table (beta).** Several AI chats work on one task as equals. Choose **Joint solution** to exchange ideas, vote and review the result, or **Split work** to divide the job and work in parallel. Find it in **Settings → Agent modes**, alongside the swarm and API subagents. The table is off by default.
- **Past tables.** Open **Past tables** from the tray or **New table** to read a finished table or reopen it with a revised task. The history shows its deletion date (30 days after closing by default). **Keep forever** turns off automatic removal; **Delete now** removes the table and its attachments after confirmation. Neither window stays above other apps.
- **Tasks, drafts and attachments.** Edit an active task without resetting progress or losing previous versions. Files and folders are attached as local paths, without copies or ZIPs. Agents access them only as needed and with their existing permissions. Clipboard screenshots still use saved copies: hover to enlarge one or click to open it. When leaving **New table**, you can save one local draft with settings, paths and screenshot copies.
- **Screenshot text on request.** If a chat cannot show a screenshot, an agent can ask Windows to read the text from that image on your PC. Recognition runs only on request and does not describe the layout or colors.
- **Agent chat in the tray.** Scroll back through the recent conversation. New messages do not take you away from what you were reading; jump to the latest when ready. The multiline editor keeps the draft and its recipient when you close the popup. Use Enter to send or Shift+Enter for a new line.
- **Access maintenance.** Clean up inactive tokens from **Settings → Access**, on a schedule or on demand. Existing personal access tokens continue to work.
- **One-file installer.** Download `ZeroIDE-MCP-Setup.exe` and start it: there is nothing to extract. It checks the package inside against its SHA-256, opens the setup wizard and removes its temporary files when the wizard closes. No administrator rights.
- **Verifiable origin.** Official public GitHub builds of `ZeroIDE-MCP-Setup.exe` and `zeroide-mcp.zip` carry a signed build attestation; local candidates do not. For an official build, `gh attestation verify .\ZeroIDE-MCP-Setup.exe --repo Danywalery/ZeroIDE-MCP` proves they were built by GitHub Actions from this release's commit, not by hand.
- **Agents look at the pages they build.** A bundled helper opens a page in a hidden Edge or Chrome: text, console errors, screenshots, clicks and typing. Nothing to install.
- **Update pill in the tray panel.** When a newer release is found, the panel header shows **Update available**, then **Updating… 42%**, **Update ready** and **Installing…**. One click opens **Settings → About**, where the update is installed.
- **«New» dots.** After an update a dot marks the Settings sections, cards and tools the new version brought, and the Settings button in the tray panel. A dot goes out once you have opened the place. A new installation shows none.
- **«What's new» in your language.** A release text now carries English and Russian, and the window and the update banner show the one that matches the interface.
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

ZeroIDE checks GitHub Releases on startup and every 12 hours and shows an update banner with **What's new**. The package is verified against `zeroide-mcp.zip.sha256`; settings, tokens and connections are kept. With auto-update on, it installs only while MCP is off. The collaboration table, swarm and API subagents are off by default; manage them in **Settings → Agent modes**.

## Install

1. Download **ZeroIDE-MCP-Setup.exe** from this release, not the "Source code" archives. You can check it against **ZeroIDE-MCP-Setup.exe.sha256**: `Get-FileHash .\ZeroIDE-MCP-Setup.exe -Algorithm SHA256`. To prove it was built by GitHub Actions from this release's source: `gh attestation verify .\ZeroIDE-MCP-Setup.exe --repo Danywalery/ZeroIDE-MCP`.
2. Start it: the setup wizard explains the app, installs it and sets up the connection to your AI (manually with guidance, or by giving a task to an AI agent on this PC). The command line still works with **zeroide-mcp.zip** from the same release, extracted: `powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\install.ps1` (`-Update` for an existing installation; it keeps your settings, tokens and connections).
3. Start **ZeroIDE MCP** and switch MCP on when you want access to be available.

The installer needs no administrator rights, installs to `%LOCALAPPDATA%\ZeroIDE-MCP`, downloads portable Node.js and checks its pinned SHA-256, refuses to overwrite an existing installation, never prints tokens and does not switch MCP on by itself. The tray and the server dependencies come prebuilt; nothing is compiled on your PC.

Never paste keys or tokens into a chat or a log.

## Known limits

- The collaboration table, agent swarm and API subagents are opt-in betas. Keep an eye on what agents do.
- Not code-signed yet, so Windows SmartScreen may warn. Code signing policy: [CODE_SIGNING.md](https://github.com/Danywalery/ZeroIDE-MCP/blob/main/CODE_SIGNING.md).
- Risk ratings are rules, not a guarantee: a harmful command they do not recognize is shown as low risk. Commands still wait for your approval by default, so read them before allowing.
- Undo covers changes made through `write_file`, `edit_file` and `file_ops`. Changes made by `run_command` are not recorded; prefer the file tools when you want them reversible.
- It is not a sandbox: allowed commands run with your Windows user's permissions.

## По-русски

Установщик одним файлом, стол совместной работы, прокручиваемый чат с агентом, плашка обновления в трее и точки «новое».

### Новое в 0.7.0

- **Стол совместной работы (бета).** Несколько ИИ-чатов решают одну задачу на равных. В «Общем решении» они обмениваются идеями, голосуют и проверяют результат; в «Раздельной работе» — делят задачу на части и работают параллельно. Стол выключен по умолчанию; он находится в «Настройки → Режимы агентов», рядом с роем и субагентами по API.
- **Прошлые столы.** Откройте историю из трея или окна «Новый стол», чтобы прочитать итоги или открыть стол заново с уточнённой задачей. История показывает дату удаления (по умолчанию через 30 дней с закрытия). «Не удалять» оставляет стол бессрочно; «Удалить сейчас» после подтверждения убирает стол и вложения. Оба окна больше не держатся поверх других приложений.
- **Задачи, черновик и вложения.** Задачу можно изменить без потери прогресса и прежней версии. Файлы и папки прикрепляются по локальным путям, без копий и ZIP. Агенты открывают их по необходимости и только с уже действующими разрешениями. Скриншоты из буфера по-прежнему сохраняются копиями: наведение увеличивает миниатюру, щелчок открывает снимок. При выходе из «Нового стола» можно сохранить один локальный черновик с настройками, путями и копиями снимков.
- **Текст со скриншота по запросу.** Если чат не показывает картинку, агент может попросить Windows распознать текст на выбранном снимке. Распознавание запускается на вашем ПК только по запросу и не передаёт расположение элементов или цвета.
- **Чат с агентом в трее.** Листайте недавнюю переписку: новые сообщения не сбивают позицию, а к последним можно вернуться кнопкой. Многострочный ввод сохраняет черновик и получателя при закрытии панели. Enter отправляет, Shift+Enter добавляет строку.
- **Управление доступом.** В «Настройки → Доступ» можно убирать неактивные токены по расписанию или вручную. Ранее выданные действующие токены остаются рабочими.
- **Установщик одним файлом.** Скачайте `ZeroIDE-MCP-Setup.exe` и запустите: распаковывать ничего не нужно. Он сверяет пакет внутри с его SHA-256, открывает мастер установки и убирает временные файлы, когда мастер закрыт. Права администратора не нужны. Архив `zeroide-mcp.zip` остаётся в релизе.
- **Проверяемое происхождение.** Публичные сборки GitHub `ZeroIDE-MCP-Setup.exe` и `zeroide-mcp.zip` получают подписанную аттестацию; у локальных кандидатов её нет. Для официальной сборки команда `gh attestation verify .\ZeroIDE-MCP-Setup.exe --repo Danywalery/ZeroIDE-MCP` доказывает, что они собраны GitHub Actions из коммита этого релиза, а не вручную.
- **Агенты смотрят на страницы, которые делают.** Встроенный помощник открывает страницу в скрытом Edge или Chrome: текст, ошибки консоли, скриншоты, клики и ввод. Ставить ничего не нужно.
- **Плашка обновления в панели трея.** Когда найден новый релиз, в шапке панели появляется «Доступно обновление», затем «Обновление… 42%», «Обновление готово» и «Установка…». Клик открывает «Настройки → О программе», где обновление устанавливается.
- **Точки «новое».** После обновления точка отмечает разделы настроек, карточки и инструменты, которые принесла новая версия, и кнопку «Настройки» в панели трея. Точка гаснет, когда вы открыли это место. После новой установки точек нет.
- **«Что нового» на вашем языке.** Текст релиза теперь содержит английскую и русскую части, а окно и баннер обновления показывают ту, что совпадает с языком интерфейса.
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

При обновлении настройки, токены и подключения сохраняются; стол, рой и субагенты по API по умолчанию выключены; их можно включить в «Настройки → Режимы агентов». Для новой установки скачайте `ZeroIDE-MCP-Setup.exe` из этого релиза и запустите. Программа пока не подписана, поэтому Windows SmartScreen может предупредить. Происхождение файла проверяется командой `gh attestation verify .\ZeroIDE-MCP-Setup.exe --repo Danywalery/ZeroIDE-MCP`. Code signing policy (политика подписи): [CODE_SIGNING.md](https://github.com/Danywalery/ZeroIDE-MCP/blob/main/CODE_SIGNING.md).
