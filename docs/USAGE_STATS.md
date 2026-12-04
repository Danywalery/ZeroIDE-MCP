# Anonymous usage statistics

Once a day ZeroIDE MCP tells the project that it is in use. This page lists everything that is sent, when it is sent, what is never sent and how to switch it off. The app shows the same thing itself: **Settings → About → What exactly is sent → Show** opens the two requests word for word, as they would go out at that moment.

[По-русски](#по-русски)

## Why it exists

GitHub shows how many times a release was downloaded and nothing after that. Do people keep the app? Which Windows and which kind of connection do they use, in which language? These numbers decide what gets tested and fixed first. Totals such as "installations active this week" may be published or shown to sponsors. They are totals: there is nothing in them about a single installation.

## What is sent

There are two kinds of signal. Each goes out at most once per UTC day.

| Signal | Meaning | When |
|---|---|---|
| `alive` | the app is running today | a couple of minutes after the app starts; while it keeps running, it looks every 20 minutes whether a new day has begun |
| `use` | an AI client called at least one tool on this PC today | about a minute after the first tool call of the day |

A signal is one HTTPS `POST` to `https://zide.danywalery.cfd/v1/app` with a body of ten short fields:

```json
{"k":"alive","v":"0.7.0","os":"win11","lang":"en","region":"DE","woi":"2026-W49","mode":"ngrok","w":true,"m":false,"new":false}
```

| Field | Meaning | Values |
|---|---|---|
| `k` | kind of signal | `alive`, `use` |
| `v` | app version | `0.7.0` |
| `os` | Windows generation | `win10`, `win11`, `win` |
| `lang` | interface language of the app | two letters: `en`, `ru` |
| `region` | **Country or region** from Windows settings | two letters; `ZZ` when unknown |
| `woi` | the week in which the app was installed | an ISO week: `2026-W49` |
| `mode` | kind of connection in use | `local`, `ngrok`, `cloudflare`, `tailscale`, `ssh`, `other` |
| `w` | this is the first signal of this kind this week | `true`, `false` |
| `m` | this is the first signal of this kind this month | `true`, `false` |
| `new` | this is the first signal of this kind ever, and the app was installed in the last 14 days | `true`, `false` |

The request has four headers: `Host`, `Content-Type`, `Content-Length` and `User-Agent: ZeroIDE-MCP/<version>`. There is no cookie, no token and no identifier. A redirect is not followed.

## How installations are counted without identifiers

The app remembers the date of its last signal of each kind. So it can tell by itself whether today's signal is the first one this week or this month, and it says so with `w` and `m`. The collector only adds up: the installations active this week are the signals with `"w": true`. It cannot tell whether two signals came from the same PC, and neither can anyone who reads its database.

The fields are coarse on purpose: a week instead of a date, a country instead of a city, the kind of connection instead of its address.

For this the app keeps one small file, `usage-stats.json` in its installation folder. It holds four dates: the day of installation (the creation date of that folder), the days of the last `alive` and `use` signals and, after the one-time notice, the moment until which nothing is sent.

## What is never sent

- The name of the computer or of the Windows account, hardware or installation identifiers, random IDs.
- File names, paths, commands, tool names, prompts, results, the audit log or the agent journal.
- The address, domain or token of your connection.
- How much you use the app: `use` means "at least one tool call today", not how many.

## IP addresses

Every server sees the address a request comes from. The collector uses it for one thing: it accepts at most 30 signals a day from one address. For that it keeps, in memory only, a hash of the address mixed with a random value. The value is replaced every UTC day and is never written anywhere. The address itself is not stored, neither in the database nor in a log. The web server in front of the collector has request logging switched off for this site.

The country in the statistics is the `region` field from Windows settings. It is never derived from the address.

What the collector stores for a signal is a counter: the day, the ten fields and how many signals carried exactly these values. There is no time of day and no list of requests.

## When nothing is sent

- The switch is off.
- The owner has not been told yet. An installation that never showed the checkbox (installed by a script, or updated from a version without statistics) first shows the notice **Anonymous statistics** in the tray panel and sends nothing during the next 24 hours. That leaves time to switch it off.
- The app is not running. There is no background service.
- There is no network, or the collector does not answer. Nothing is queued for later, and after 6 failed attempts the app stops trying until the next day.
- The app cannot save `usage-stats.json`. It then stays silent rather than report the same day twice.
- The copy is a development one (`ZEROIDE_INSTANCE_ID` or `ZEROIDE_INSTALL_ROOT` is set). It never reports, unless `ZEROIDE_STATS_URL` names a collector of your own.

## How to switch it off

- **In the setup wizard:** clear **Send anonymous usage statistics** on the install step. It is ticked by default.
- **Later:** **Settings → About → Send anonymous usage statistics**. It applies at once.
- **Installing with the script:** `installer\install.ps1 -UsageStats off`. `-UsageStats on` records a yes. Without the parameter no answer is recorded, and the app shows the notice described above. Only a fresh installation takes the parameter: an update keeps the choice already made.
- **By hand:** close the app and set `"UsageStatsEnabled": false` in `%LOCALAPPDATA%\ZeroIDE-MCP\tray-config.json`.

Nothing else in the app depends on this switch.

## Check it yourself

- **Settings → About → What exactly is sent → Show**: both requests, word for word.
- The tray log, `logs\tray.log` in the installation folder, gets a line for every signal that was sent, with the whole body: `usage stats: sent {...}`.
- The code: [`tray/UsagePulse.cs`](https://github.com/Danywalery/ZeroIDE-MCP/blob/main/tray/UsagePulse.cs) holds the rules and the request, [`tray/UsageStatsTray.cs`](https://github.com/Danywalery/ZeroIDE-MCP/blob/main/tray/UsageStatsTray.cs) the timers, the notice and the switch. The tests in [`tests/tray-ui/UsageStatsTests.cs`](https://github.com/Danywalery/ZeroIDE-MCP/blob/main/tests/tray-ui/UsageStatsTests.cs) include a check of what goes over the wire, byte for byte.
- A collector of your own: set `ZEROIDE_STATS_URL` to its address before the app starts (HTTPS, or plain HTTP on `127.0.0.1`). The app then reports there and nowhere else.

---

## По-русски

Раз в сутки ZeroIDE MCP сообщает проекту, что им пользуются. Здесь перечислено всё, что отправляется, когда это происходит, что не отправляется никогда и как это выключить. То же самое показывает само приложение: **Настройки → О программе → Что именно отправляется → Показать** открывает оба запроса дословно, какими они ушли бы в эту минуту.

### Зачем это нужно

GitHub показывает, сколько раз скачали релиз, и больше ничего. Остаются ли люди с приложением? На какой Windows оно работает, с каким способом подключения, на каком языке? От этих чисел зависит, что проверять и чинить в первую очередь. Итоги вроде «установок, активных за неделю» могут быть опубликованы или показаны спонсорам. Это именно итоги: об отдельной установке в них ничего нет.

### Что отправляется

Сигналов два вида. Каждый уходит не чаще раза в сутки по UTC.

| Сигнал | Что значит | Когда |
|---|---|---|
| `alive` | приложение сегодня запущено | через пару минут после запуска; пока приложение работает, оно раз в 20 минут смотрит, не начались ли новые сутки |
| `use` | ИИ-клиент сегодня вызвал на этом ПК хотя бы один инструмент | примерно через минуту после первого вызова за сутки |

Сигнал: один HTTPS-запрос `POST` на `https://zide.danywalery.cfd/v1/app` с телом из десяти коротких полей:

```json
{"k":"alive","v":"0.7.0","os":"win11","lang":"ru","region":"RU","woi":"2026-W49","mode":"ngrok","w":true,"m":false,"new":false}
```

| Поле | Что значит | Значения |
|---|---|---|
| `k` | вид сигнала | `alive`, `use` |
| `v` | версия приложения | `0.7.0` |
| `os` | поколение Windows | `win10`, `win11`, `win` |
| `lang` | язык интерфейса приложения | две буквы: `en`, `ru` |
| `region` | **Страна или регион** из параметров Windows | две буквы; `ZZ`, если неизвестно |
| `woi` | неделя, когда приложение установили | неделя по ISO: `2026-W49` |
| `mode` | вид подключения | `local`, `ngrok`, `cloudflare`, `tailscale`, `ssh`, `other` |
| `w` | это первый сигнал такого вида за неделю | `true`, `false` |
| `m` | это первый сигнал такого вида за месяц | `true`, `false` |
| `new` | это первый сигнал такого вида вообще, и приложение установлено не раньше 14 дней назад | `true`, `false` |

В запросе четыре заголовка: `Host`, `Content-Type`, `Content-Length` и `User-Agent: ZeroIDE-MCP/<версия>`. Нет ни cookie, ни токена, ни идентификатора. Перенаправления не выполняются.

### Как считаются установки без идентификаторов

Приложение помнит дату своего последнего сигнала каждого вида. Поэтому оно само знает, первый ли сегодняшний сигнал за эту неделю или месяц, и сообщает об этом полями `w` и `m`. Сборщик только складывает: установки, активные за неделю, это сигналы с `"w": true`. Он не может определить, пришли ли два сигнала с одного ПК. Не сможет и тот, кто прочитает его базу.

Поля нарочно грубые: неделя вместо даты, страна вместо города, вид подключения вместо его адреса.

Для этого приложение хранит один небольшой файл, `usage-stats.json` в папке установки. В нём четыре даты: день установки (дата создания этой папки), дни последних сигналов `alive` и `use` и, после разового уведомления, момент, до которого ничего не отправляется.

### Что не отправляется никогда

- Имя компьютера или учётной записи Windows, идентификаторы оборудования или установки, случайные ID.
- Имена файлов, пути, команды, названия инструментов, запросы к ИИ, результаты, журнал аудита и журнал агента.
- Адрес, домен или токен твоего подключения.
- Насколько активно ты пользуешься приложением: `use` значит «сегодня был хотя бы один вызов инструмента», а не сколько их было.

### IP-адреса

Любой сервер видит адрес, с которого пришёл запрос. Сборщику он нужен для одного: принимать не больше 30 сигналов в сутки с одного адреса. Для этого он держит, только в памяти, хеш адреса, смешанного со случайным значением. Значение меняется каждые сутки по UTC и никуда не записывается. Сам адрес не сохраняется: ни в базе, ни в журнале. У веб-сервера перед сборщиком журнал запросов для этого сайта выключен.

Страна в статистике берётся из поля `region`, то есть из параметров Windows. По адресу она не определяется.

По сигналу сборщик хранит счётчик: сутки, десять полей и сколько сигналов пришло именно с такими значениями. Времени суток и списка запросов там нет.

### Когда ничего не отправляется

- Переключатель выключен.
- Владельцу ещё не сообщили. Установка, которая не показывала галочку (поставлена скриптом или обновлена с версии без статистики), сначала показывает в панели трея уведомление **«Анонимная статистика»** и ничего не отправляет в следующие 24 часа. Этого времени хватит, чтобы её выключить.
- Приложение не запущено. Фоновой службы нет.
- Нет сети, или сборщик не отвечает. Сигналы не копятся, а после 6 неудачных попыток приложение перестаёт пробовать до следующих суток.
- Приложение не может сохранить `usage-stats.json`. Тогда оно молчит, чтобы не сообщить об одних сутках дважды.
- Это копия для разработки (задана `ZEROIDE_INSTANCE_ID` или `ZEROIDE_INSTALL_ROOT`). Она ничего не отправляет, пока в `ZEROIDE_STATS_URL` не указан свой сборщик.

### Как выключить

- **В мастере установки:** сними галочку **«Отправлять анонимную статистику»** на шаге установки. По умолчанию она стоит.
- **Позже:** **Настройки → О программе → Отправлять анонимную статистику**. Действует сразу.
- **При установке скриптом:** `installer\install.ps1 -UsageStats off`. `-UsageStats on` записывает согласие. Без параметра ответ не записывается, и приложение показывает уведомление, описанное выше. Параметр учитывается только при новой установке: обновление сохраняет уже сделанный выбор.
- **Вручную:** закрой приложение и поставь `"UsageStatsEnabled": false` в `%LOCALAPPDATA%\ZeroIDE-MCP\tray-config.json`.

Больше ничего в приложении от этого переключателя не зависит.

### Как проверить самому

- **Настройки → О программе → Что именно отправляется → Показать**: оба запроса дословно.
- В журнал трея, `logs\tray.log` в папке установки, попадает строка на каждый отправленный сигнал, с телом целиком: `usage stats: sent {...}`.
- Код: в [`tray/UsagePulse.cs`](https://github.com/Danywalery/ZeroIDE-MCP/blob/main/tray/UsagePulse.cs) правила и сам запрос, в [`tray/UsageStatsTray.cs`](https://github.com/Danywalery/ZeroIDE-MCP/blob/main/tray/UsageStatsTray.cs) таймеры, уведомление и переключатель. Среди тестов в [`tests/tray-ui/UsageStatsTests.cs`](https://github.com/Danywalery/ZeroIDE-MCP/blob/main/tests/tray-ui/UsageStatsTests.cs) есть проверка того, что уходит по сети, байт в байт.
- Свой сборщик: до запуска приложения задай его адрес в `ZEROIDE_STATS_URL` (HTTPS или обычный HTTP на `127.0.0.1`). Приложение будет отправлять сигналы туда и больше никуда.
