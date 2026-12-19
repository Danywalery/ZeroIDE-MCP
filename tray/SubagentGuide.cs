namespace ZeroIDE.Mcp;

// Owner-facing guide for Settings → Agent modes: the swarm, subagents and the collaboration table. Read-only text, nothing leaves the PC.
internal sealed class SubagentGuide : Form
{
    internal static (string title, string[] lines)[] Sections => new (string title, string[] lines)[]
    {
        (I18n.T("Three modes: the swarm, subagents and the table", "Три режима: рой, субагенты и стол"), new[]{
            I18n.T("Settings → Agent modes has three ways for several AI chats to work together. Each one has its own switch.", "В «Настройки → Режимы агентов» собраны три способа, которыми несколько ИИ-чатов работают вместе. У каждого свой переключатель."),
            I18n.T("•  Agent swarm: one chat is the coordinator, it splits the task into roles and hands out jobs; the others do their parts in parallel.", "•  Рой агентов: один чат — координатор, он делит задачу на роли и раздаёт задания, остальные параллельно делают свои части."),
            I18n.T("•  Subagents: external models over API that help the coordinator of a swarm: advice, reviews, drafts and work in the project folder.", "•  Субагенты: внешние модели по API в помощь координатору роя — советы, ревью, черновики и работа в папке проекта."),
            I18n.T("•  Collaboration mode (table): chats solve one task as equals, with no coordinator; ZeroIDE leads the stages.", "•  Режим совместной работы (стол): чаты решают одну задачу на равных, без координатора, а этапы ведёт ZeroIDE.")}),
        (I18n.T("What the agent swarm is", "Что такое рой агентов"), new[]{
            I18n.T("The swarm is several AI chats working on one task together, for example Claude, ChatGPT and other chats connected to ZeroIDE. Without a swarm every chat works on its own and knows nothing about the others.", "Рой — это несколько ИИ-чатов, которые вместе работают над одной задачей, например Claude, ChatGPT и другие чаты, подключённые к ZeroIDE. Без роя каждый чат работает сам по себе и ничего не знает о других."),
            I18n.T("One chat becomes the coordinator: it starts the swarm, splits the task into roles and hands out jobs. The other chats are members: each takes a free role and does its part.", "Один чат становится координатором: он собирает рой, делит задачу на роли и раздаёт задания. Остальные чаты — участники: каждый занимает свободную роль и делает свою часть."),
            I18n.T("The swarm has its own switch on the “Agent swarm” card in Settings → Agent modes and is off by default. Turning subagents on turns the swarm on too.", "У роя свой переключатель на карточке «Рой агентов» в «Настройки → Режимы агентов», по умолчанию он выключен. Включение субагентов включает и рой.")}),
        (I18n.T("Why the swarm helps", "Зачем нужен рой"), new[]{
            I18n.T("•  Big tasks go faster: frontend, backend, tests and docs can be done in parallel in different chats.", "•  Большие задачи идут быстрее: фронтенд, бэкенд, тесты и документацию можно делать параллельно в разных чатах."),
            I18n.T("•  Order instead of chaos: the shared board shows who is doing what, and locked files keep two chats from overwriting each other's work.", "•  Порядок вместо хаоса: общая доска показывает, кто чем занят, а закреплённые файлы не дают двум чатам перезаписать работу друг друга."),
            I18n.T("•  The strengths of different models: give every role the chat that suits it best.", "•  Сильные стороны разных моделей: каждой роли можно дать подходящий чат."),
            I18n.T("•  Cross-checks: one chat writes, another reviews.", "•  Проверка друг друга: один чат пишет, другой проверяет.")}),
        (I18n.T("How to start a swarm", "Как запустить рой"), new[]{
            I18n.T("1. Turn the swarm on with the switch on the “Agent swarm” card in Settings → Agent modes. ZeroIDE allows the agent messenger, the swarm board and waiting for jobs.", "1. Включите рой переключателем на карточке «Рой агентов» в «Настройки → Режимы агентов». ZeroIDE разрешит мессенджер агентов, доску роя и ожидание заданий."),
            I18n.T("2. In one chat ask for a swarm, for example: “Start a swarm of three agents for this project: frontend, backend and tests”. That chat becomes the coordinator.", "2. В одном чате попросите собрать рой, например: «Собери рой из трёх агентов для этого проекта: фронтенд, бэкенд и тесты». Этот чат станет координатором."),
            I18n.T("3. Press “Copy join phrase” and paste the phrase into the other chats. Each chat takes a free role by itself.", "3. Нажмите «Фраза для чата» и вставьте фразу в другие чаты. Каждый чат сам займёт свободную роль."),
            I18n.T("4. The coordinator posts jobs on the shared board. Members report progress and wait for the next job: up to 5 minutes, checking every 45 seconds.", "4. Координатор выкладывает задания на общую доску. Участники отмечают прогресс и ждут следующего задания: до 5 минут, с проверкой каждые 45 секунд."),
            I18n.T("5. When the work is done, the coordinator closes the swarm and all chats go back to normal mode.", "5. Когда работа готова, координатор закрывает рой, и все чаты возвращаются в обычный режим.")}),
        (I18n.T("What you see and what to keep on", "Что видно и что нельзя выключать"), new[]{
            I18n.T("•  The “Subagent rooms” block in the tray panel shows running swarms, members and free seats. Click a room to see who is in it.", "•  Блок «Комнаты субагентов» в панели трея показывает, какие рои в работе, сколько в них участников и свободных мест. Щелчок по комнате показывает состав."),
            I18n.T("•  The “Agent swarm” page in Settings → Agent modes shows whether members are being recruited or the work is under way.", "•  Страница «Рой агентов» в «Настройки → Режимы агентов» показывает, идёт набор участников или уже работа."),
            I18n.T("•  The swarm needs three tools: the agent messenger, the swarm board and keeping the agent connected. If you turn one of them off, ZeroIDE warns you and turns the swarm and subagents off.", "•  Рою нужны три инструмента: мессенджер агентов, доска роя и «Не разрывать связь агента». Если отключить один из них, ZeroIDE предупредит и выключит рой и субагентов.")}),
        (I18n.T("What subagents are", "Что такое субагенты"), new[]{
            I18n.T("Subagents are external models connected over API: an OpenAI-compatible Base URL and a key. Only the coordinator of an active swarm calls them, through the swarm_consult tool, in one of two modes: adviser or worker.", "Субагенты — внешние модели, подключённые по API: OpenAI-совместимый Base URL и ключ. Их вызывает только координатор активного роя через инструмент swarm_consult, в одном из двух режимов: советник или работник."),
            I18n.T("An adviser gets a brief and answers in text: it has no memory between calls and no file access. A worker gets a task and a project folder, reads and edits files itself, runs PowerShell in that folder and sends a report at the end. Only agent chats take seats on the swarm board.", "Советник получает бриф и отвечает текстом: у него нет памяти между вызовами и доступа к файлам. Работник получает задачу и папку проекта, сам читает и правит файлы, запускает PowerShell в этой папке и в конце присылает отчёт. Места на доске роя занимают только чаты с агентами."),
            I18n.T("An adviser's answer and a worker's report are untrusted results. The coordinator checks them and decides what to do next.", "Ответ советника и отчёт работника — недоверенный результат. Координатор проверяет их и сам решает, что делать дальше.")}),
        (I18n.T("Why they help", "Зачем они нужны"), new[]{
            I18n.T("•  Hands-on work: a worker writes and edits code, runs tests, builds and scripts in the project folder and sends a report, while the coordinator sets tasks and checks the results.", "•  Работа руками: работник сам пишет и правит код, запускает тесты, сборки и скрипты в папке проекта и присылает отчёт, а координатор ставит задачи и проверяет результат."),
            I18n.T("•  Parallel work: up to three workers at once, each with its own task and folder.", "•  Параллельность: до трёх работников одновременно, у каждого своя задача и своя папка."),
            I18n.T("•  Second opinion: another model reviews code, a plan, an architecture or a text.", "•  Второе мнение: ревью кода, плана, архитектуры или текста другой моделью."),
            I18n.T("•  Savings: simple tasks (translation, summaries, drafts, classification) can go to a fast, cheap model, while the hard ones stay with the main model.", "•  Экономия: простые задачи (перевод, пересказ, черновик, классификацию) можно отдать быстрой и недорогой модели, а сложное оставить основной."),
            I18n.T("•  Specialization: keep different models and services for code, analysis and writing.", "•  Специализация: под код, анализ и тексты можно держать разные модели и сервисы."),
            I18n.T("•  Comparison: ask several models the same question one by one and compare the answers.", "•  Сравнение: задать один вопрос нескольким моделям по очереди и сравнить ответы."),
            I18n.T("•  Ideas and drafts: options for names, wording, test cases or approaches, and the coordinator picks the best one.", "•  Идеи и черновики: варианты названий, формулировок, тест-кейсов или подходов к задаче, а координатор выберет лучшее."),
            I18n.T("•  Reliability: if a model is overloaded or a service runs out of money, the next model or service gets the task.", "•  Надёжность: если модель перегружена или у сервиса кончились деньги, задачу получит следующая модель или сервис."),
            I18n.T("•  PC details: with your permission, a subagent can run one of the approved PowerShell scripts, for example to collect system details.", "•  Сведения о ПК: с вашего разрешения субагент может запустить один из одобренных PowerShell-сценариев, например собрать сведения о системе.")}),
        (I18n.T("How to connect a service", "Как подключить сервис"), new[]{
            I18n.T("1. “Add” → a name, the Base URL (usually ending in /v1) and the API key.", "1. «Добавить» → название, Base URL (обычно заканчивается на /v1) и API-ключ."),
            I18n.T("2. The model list loads by itself. Select the models you need, or none: then a model is picked automatically from the catalog.", "2. Список моделей подтянется сам. Отметьте нужные или не отмечайте ничего — тогда модель выбирается автоматически из каталога."),
            I18n.T("3. “Use for”: any, quick answer, review and analysis, or writing.", "3. «Для каких задач»: любые, быстрый ответ, ревью и анализ или написание текста."),
            I18n.T("4. RPM and RPH are optional: how many requests per minute and per hour this service may get. Empty means no limit.", "4. RPM и RPH — по желанию: сколько запросов в минуту и в час можно отправлять этому сервису. Пусто — без лимита."),
            I18n.T("5. Several services at once: “Open template” → “Paste list”. It has a ready example and checks the lines before adding.", "5. Несколько сервисов сразу: «Открыть шаблон» → «Вставить список». Там готовый пример строк и проверка до добавления.")}),
        (I18n.T("How to call them from a chat", "Как вызвать из чата"), new[]{
            I18n.T("Ask the agent in a chat, for example:", "Попросите агента в чате, например:"),
            I18n.T("•  “Start a swarm and consult a subagent: check this plan”.", "•  «Открой рой и посоветуйся с субагентом: проверь этот план»."),
            I18n.T("•  “Give this code to a subagent for review and compare it with your own opinion”.", "•  «Отдай ревью этого кода субагенту и сравни со своим мнением»."),
            I18n.T("•  “Ask a fast model how to shorten this paragraph”.", "•  «Спроси быструю модель, как короче сформулировать этот абзац»."),
            I18n.T("•  “Start a swarm and have a worker write and run tests in the project folder, then check its report”.", "•  «Открой рой и поручи работнику написать и прогнать тесты в папке проекта, потом проверь его отчёт»."),
            I18n.T("The agent picks the task type itself: quick for a fast answer, review for review and analysis, writing for text. You can name a model explicitly, then only that model is used.", "Агент сам выберет тип задачи: quick — быстрый ответ, review — ревью и анализ, writing — текст. Модель можно назвать явно, тогда используется только она.")}),
        (I18n.T("Workers: files and PowerShell", "Работники: файлы и PowerShell"), new[]{
            I18n.T("A worker is a subagent that gets a task and a folder from the coordinator (the work action). It takes the steps itself: looks at files, writes and edits them, runs PowerShell, checks the result and sends a report with the list of changed files.", "Работник — субагент, которому координатор отдаёт задачу и папку (действие work). Он сам делает шаги: смотрит файлы, пишет и правит их, запускает PowerShell, проверяет результат и присылает отчёт со списком изменённых файлов."),
            I18n.T("•  The coordinator picks the folder for the task. A drive root, the profile folder itself, Desktop, Documents, Downloads, AppData, system folders and the ZeroIDE folder are not allowed: it has to be a specific project folder.", "•  Папку выбирает координатор под задачу. Нельзя указать корень диска, саму папку профиля, Рабочий стол, Документы, Загрузки, AppData, системные папки и папку ZeroIDE: нужна конкретная папка проекта."),
            I18n.T("•  The worker touches files only inside that folder. PowerShell starts in it, but it is regular PowerShell with your account's rights, the same as for chats.", "•  Файлы работник трогает только внутри этой папки. PowerShell стартует в ней, но это обычный PowerShell с правами вашей учётной записи, как у чатов."),
            I18n.T("•  Permissions are your main tool settings: what chats may do, workers may do too. Where approval is on, a card from “API · id” appears.", "•  Права — ваши основные настройки инструментов: что разрешено чатам, разрешено и работникам. Где включено подтверждение, придёт карточка от «API · номер»."),
            I18n.T("•  Access: read is read-only, write also writes files, full also runs PowerShell (the default).", "•  Доступ: read — только чтение, write — ещё и запись файлов, full — ещё и PowerShell (по умолчанию)."),
            I18n.T("•  Up to 40 steps per task (20 by default), up to three workers at once, each for at most 30 minutes. The coordinator follows the progress with work_status and can stop a worker with work_stop.", "•  До 40 шагов на задачу (по умолчанию 20), до трёх работников одновременно, каждый не дольше 30 минут. Координатор следит за ходом через work_status и может остановить работника через work_stop."),
            I18n.T("•  The model must support tool calling (function calling). If it does not, pick another model.", "•  Нужна модель с поддержкой вызова инструментов (function calling). Если модель его не умеет, выберите другую.")}),
        (I18n.T("How the model is chosen", "Как выбирается модель"), new[]{
            I18n.T("•  If no model is named, the tray takes a suitable allowed model for the task: fast ones (mini, flash, haiku) for quick, reasoning and coding models for review, chat models for writing.", "•  Если модель не указана, трей берёт подходящую под задачу из разрешённых: для quick — быстрые (mini, flash, haiku), для review — рассуждающие и для кода, для writing — чатовые."),
            I18n.T("•  If a model answers 429 or 503 (limit or overload), it is paused for about 45 seconds and the request goes straight to the next allowed model.", "•  Если модель отвечает 429 или 503 (лимит или перегрузка), она встаёт на паузу примерно на 45 секунд, и запрос сразу уходит следующей разрешённой модели."),
            I18n.T("•  If a service is out of money or quota, the whole service is paused and the next one gets the task.", "•  Если у сервиса закончились деньги или квота, на паузу встаёт весь сервис, и задачу получает следующий."),
            I18n.T("•  At most three attempts per consultation, so errors do not drain the balance.", "•  За одну консультацию — не больше трёх попыток, чтобы ошибки не тратили баланс.")}),
        (I18n.T("Limits", "Лимиты"), new[]{
            I18n.T("•  Service RPM / RPH: how many requests per minute and per hour it may get. When a limit runs out, the request goes to another service; if there is none, the agent gets a refusal with the time when it frees up.", "•  RPM / RPH сервиса — сколько запросов в минуту и в час ему можно отправить. Когда лимит исчерпан, запрос уходит другому сервису; если других нет, агент получит отказ и время, когда станет свободно."),
            I18n.T("•  Shared answer limit: how many model answers per hour across all swarms and chats together. 0 means no limit. Only received answers count: errors do not use it up.", "•  Общий лимит ответов — сколько ответов моделей в час на все рои и чаты вместе. 0 — без лимита. Считаются только полученные ответы: ошибки лимит не тратят."),
            I18n.T("•  One adviser consultation runs at a time: a second request meanwhile is refused and can be retried later. Workers are counted separately, up to three at once.", "•  Одновременно идёт одна консультация советника: второй запрос в это время получит отказ и может повторить позже. Работники считаются отдельно, до трёх сразу.")}),
        (I18n.T("PC access", "Доступ к ПК"), new[]{
            I18n.T("This section is for advisers: by default they get only the brief text, and here you can allow ready PowerShell scripts, with or without an approval card. Workers do not need it: they follow your main tool settings.", "Это раздел для советников: по умолчанию им уходит только текст брифа, а здесь можно разрешить готовые PowerShell-сценарии — с карточкой подтверждения или без неё. Работникам он не нужен: они работают по основным настройкам инструментов."),
            I18n.T("The model cannot send its own code: it only picks one of the allowed scripts, and a script that already ran is not run again.", "Модель не может прислать свой код: она только выбирает один из разрешённых сценариев, и выполненный сценарий не запускается повторно.")}),
        (I18n.T("Security and approvals", "Безопасность и подтверждения"), new[]{
            I18n.T("•  Keys are stored encrypted on this PC (Windows DPAPI) and are sent only to their own service.", "•  Ключи хранятся зашифрованными на этом ПК (Windows DPAPI) и отправляются только своему сервису."),
            I18n.T("•  The subagent call itself is set in Settings → Tools → “Execution” → “API subagents”: “With approval” shows a card for every request, “Allowed” needs no cards, “Denied” turns subagents off (ZeroIDE warns first).", "•  Сам вызов субагента настраивается в Настройки → Инструменты → «Выполнение» → «Субагенты по API»: «С подтвержд.» — карточка на каждый запрос, «Разрешён» — без карточек, «Отключён» — субагенты выключатся (ZeroIDE сначала предупредит)."),
            I18n.T("•  The switch on the “Subagents” card blocks calls at once and stops the current request.", "•  Переключатель на карточке «Субагенты» сразу блокирует вызовы и прерывает текущий запрос.")}),
        (I18n.T("What collaboration mode (the table) is", "Что такое режим совместной работы (стол)"), new[]{
            I18n.T("Several AI chats sit at one table and solve one task as equals: they share the tasks they were given, write ideas blind, discuss, vote, split the work and review each other.", "Несколько ИИ-чатов садятся за один стол и решают одну задачу на равных: делятся задачами, которые им дали, пишут идеи вслепую, обсуждают, голосуют, делят работу и проверяют друг друга."),
            I18n.T("The difference from the swarm: a swarm has a boss, the coordinator, who hands out jobs. At the table nobody is in charge: the chats are equal, and ZeroIDE itself leads the stages and tells each chat what to do next.", "Чем отличается от роя: в рое есть главный — координатор, он раздаёт задания. За столом главного нет: чаты равны, а этапы ведёт сам ZeroIDE и подсказывает каждому чату следующий шаг."),
            I18n.T("The table has a switch of its own on the “Collaboration mode (table)” card in Settings → Agent modes and is off by default. It does not need the swarm or subagents.", "У стола свой переключатель на карточке «Режим совместной работы (стол)» в «Настройки → Режимы агентов», по умолчанию он выключен. Рой и субагенты для него не нужны.")}),
        (I18n.T("How to sit down at a table", "Как сесть за стол"), new[]{
            I18n.T("1. Turn the mode on. A table button appears in the tray header, to the left of the MCP switch.", "1. Включите режим. В шапке трея, слева от переключателя MCP, появится кнопка стола."),
            I18n.T("2. Write in every chat: “Collaboration mode” and the task, for example: “Collaboration mode: review the architecture of this project”. Tell a chat how many chats there will be, if you know.", "2. Напишите в каждом чате «Режим совместной работы» и задачу, например: «Режим совместной работы: проверь архитектуру этого проекта». Если знаете, сколько будет чатов, скажите и это."),
            I18n.T("3. The first chat opens a table, the others sit down at it by themselves. To send chats to a certain table, name its code: “collaboration mode, table #K7Q”.", "3. Первый чат открывает стол, остальные садятся за него сами. Чтобы отправить чаты за определённый стол, назовите его код: «режим совместной работы, стол #K7Q»."),
            I18n.T("4. The table button opens the table: stages, members, the chat, ideas, votes and the board of subtasks. You can write to all members or to one of them, and pick an option when a vote is a tie.", "4. Кнопка стола открывает сам стол: этапы, участники, чат, идеи, голоса и доска подзадач. Можно написать всем участникам или одному и выбрать вариант, если голоса разделились поровну."),
            I18n.T("5. A chat that lost its context sits down again in its own seat. A closed table can be opened again with “Reopen”.", "5. Чат, потерявший контекст, снова садится на своё место. Закрытый стол можно открыть заново кнопкой «Открыть заново».")}),
        (I18n.T("Two kinds of table", "Два вида стола"), new[]{
            I18n.T("•  Joint solution (the default): ideas → discussion → vote → plan → work with reviews. The chats compare approaches, choose the best one together and review each other's work.", "•  Общее решение (по умолчанию): идеи → обсуждение → голосование → план → работа с ревью. Чаты сравнивают подходы, вместе выбирают лучший и проверяют работу друг друга."),
            I18n.T("•  Split work: split → work → summary. The chats split the task into parts, and each does its own part its own way, with no votes or reviews.", "•  Раздельная работа: распределение → работа → итог. Чаты делят задачу на части, и каждый делает свою по-своему — без голосований и ревью."),
            I18n.T("The kind is picked when a table is opened: name it in the chat (“collaboration mode, split work”).", "Вид выбирается при открытии стола: назовите его в чате («режим совместной работы, раздельная работа»).")}),
        (I18n.T("When the table pays off", "Когда стол полезен"), new[]{
            I18n.T("•  Worth it: comparing approaches, an independent review, an important decision, a big task of several parts.", "•  Стоит: сравнить подходы, получить независимое ревью, принять важное решение, сделать большую задачу из нескольких частей."),
            I18n.T("•  Not needed: a simple question or a small fix that one chat can handle.", "•  Не нужен: простой вопрос или небольшая правка, с которой справится один чат."),
            I18n.T("•  The price: more tokens, and the work takes 2–3 times as long. In return the quality on complex tasks can be noticeably higher.", "•  Цена: больше токенов, и работа идёт в 2–3 раза дольше. Зато на сложных задачах качество может быть заметно выше.")}),
        (I18n.T("If something does not work", "Если что-то не работает"), new[]{
            I18n.T("•  401: the key is wrong or revoked. Create a new key at the provider and paste it into the service settings.", "•  401 — ключ неверный или отозван: создайте новый ключ у провайдера и вставьте его в настройках сервиса."),
            I18n.T("•  404: wrong Base URL.", "•  404 — неверный Base URL."),
            I18n.T("•  429 or 503: a key limit or model overload. Wait, raise the limit at the provider or allow other models.", "•  429 или 503 — лимит ключа или перегрузка модели: подождите, поднимите лимит у провайдера или разрешите другие модели."),
            I18n.T("•  “No service available”: every service is off, paused or at its limits.", "•  «Нет доступного сервиса» — все сервисы выключены, на паузе или упёрлись в свои лимиты.")}),
    };

    internal SubagentGuide()
    {
        Text = I18n.T("ZeroIDE · How to use the swarm, subagents and the table", "ZeroIDE · Как пользоваться роем, субагентами и столом");
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        SubagentDialogTheme.Window(this);
        ClientSize = new Size(820, 680);
        MinimumSize = SizeFromClientSize(new Size(640, 480));
        {
            var minLogical = new Size(640, 480);
            Load += (_, _) => MinimumSize = SizeFromClientSize(new Size(LogicalToDeviceUnits(minLogical.Width), LogicalToDeviceUnits(minLogical.Height)));
        }
        var root = ProviderUi.Column(56, -100, 48);
        root.Padding = new Padding(18, 8, 18, 10);
        Controls.Add(root);
        var head = ProviderUi.Column(29, 22);
        head.Controls.Add(ProviderUi.Label(I18n.T("Agent modes: why and how", "Режимы агентов: зачем и как"), PanelTypography.Get(20, true), Theme.TextPrimary), 0, 0);
        head.Controls.Add(ProviderUi.Label(I18n.T("The swarm, API subagents and the collaboration table: several AI chats on one task.", "Рой, субагенты по API и стол совместной работы: несколько ИИ-чатов на одной задаче."), Theme.Body), 0, 1);
        root.Controls.Add(head, 0, 0);
        var text = new RichTextBox
        {
            Name = "guideText",
            AccessibleName = I18n.T("Agent modes guide", "Инструкция по режимам агентов"),
            BorderStyle = BorderStyle.None,
            DetectUrls = false,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            WordWrap = true,
            TabStop = true
        };
        var card = new SurfacePanel(pad: 16);
        card.Content(text);
        text.BackColor = card.Face;
        text.ForeColor = Theme.TextPrimary;
        text.Font = Theme.Body;
        root.Controls.Add(card, 0, 1);
        Load += (_, _) =>
        {
            Fill(text);
            text.ReadOnly = true;
            text.BackColor = card.Face;
        };
        DarkScroll.Apply(text);
        var actions = ProviderUi.Line(-100, 0);
        var close = new ProviderButton("closeGuide", I18n.T("Close", "Закрыть"), 110, ButtonKind.Primary) { DialogResult = DialogResult.OK };
        actions.Controls.Add(close, 1, 0);
        root.Controls.Add(actions, 0, 2);
        CancelButton = close;
        AcceptButton = close;
        ActiveControl = close; /* Read-only text: no blinking caret on open, the wheel still scrolls it. */
    }

    static void Fill(RichTextBox box)
    {
        var heading = PanelTypography.Get(12, true);
        var all = new System.Text.StringBuilder();
        var runs = new List<(int at, int length, Font font, Color ink)>();
        void Add(string s, Font font, Color ink)
        {
            runs.Add((all.Length, s.Length, font, ink));
            all.Append(s);
        }
        foreach (var (title, lines) in Sections)
        {
            Add(title + "\n", heading, Theme.TextPrimary);
            foreach (var line in lines)
                Add(line + "\n", Theme.Body, Theme.TextSecondary);
            Add("\n", Theme.Body, Theme.TextSecondary);
        }
        /* RichEdit font binding swaps fonts after symbols such as arrows. Switch it off, put the text in, then format every run explicitly. */
        const int EM_SETLANGOPTIONS = 0x0478, EM_GETLANGOPTIONS = 0x0479, IMF_AUTOFONT = 0x0002, IMF_AUTOFONTSIZEADJUST = 0x0010, IMF_DUALFONT = 0x0080;
        try
        {
            long opts = DarkScroll.SendMessage(box.Handle, EM_GETLANGOPTIONS, IntPtr.Zero, IntPtr.Zero);
            DarkScroll.SendMessage(box.Handle, EM_SETLANGOPTIONS, IntPtr.Zero, (IntPtr)(opts & ~(IMF_AUTOFONT | IMF_AUTOFONTSIZEADJUST | IMF_DUALFONT)));
        }
        catch { /* Keep the defaults. */ }
        box.Clear();
        box.Text = all.ToString();
        foreach (var r in runs)
        {
            box.Select(r.at, r.length);
            box.SelectionFont = r.font;
            box.SelectionColor = r.ink;
        }
        box.Select(0, 0);
    }
}

// Global hourly cap for model answers. 0 or empty = no limit.
internal sealed class AdviserLimitDialog : Form
{
    readonly TextBox box = new() { MaxLength = 6, PlaceholderText = I18n.T("no limit", "без лимита") };
    readonly Label note = ProviderUi.Label("", Theme.Small);
    internal int Value { get; private set; }

    internal AdviserLimitDialog(int current)
    {
        Text = I18n.T("ZeroIDE · Shared answer limit", "ZeroIDE · Общий лимит ответов");
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        SubagentDialogTheme.Window(this);
        ClientSize = new Size(560, 300);
        MinimumSize = SizeFromClientSize(new Size(520, 300));
        {
            var minLogical = new Size(520, 300);
            Load += (_, _) => MinimumSize = SizeFromClientSize(new Size(LogicalToDeviceUnits(minLogical.Width), LogicalToDeviceUnits(minLogical.Height)));
        }
        var root = ProviderUi.Column(56, -100, 24, 48);
        root.Padding = new Padding(18, 8, 18, 10);
        Controls.Add(root);
        var head = ProviderUi.Column(29, 22);
        head.Controls.Add(ProviderUi.Label(I18n.T("Shared answer limit", "Общий лимит ответов"), PanelTypography.Get(20, true), Theme.TextPrimary), 0, 0);
        head.Controls.Add(ProviderUi.Label(I18n.T("How many model answers per hour across all swarms and chats.", "Сколько ответов моделей в час на все рои и чаты."), Theme.Body), 0, 1);
        root.Controls.Add(head, 0, 0);
        var card = new SurfacePanel(pad: 12);
        var form = ProviderUi.Column(52, -100);
        card.Content(form);
        ProviderUi.Field(form, 0, I18n.T("Answers per hour", "Ответов в час"), box, "hourlyCap");
        form.Controls.Add(ProviderUi.Label(I18n.T("0 or empty means no limit. Errors and refusals do not count.", "0 или пусто — без лимита. Ошибки и отказы не считаются."), Theme.Small), 0, 1);
        root.Controls.Add(card, 0, 1);
        root.Controls.Add(note, 0, 2);
        var actions = ProviderUi.Line(-100, 0, 0);
        var cancel = new ProviderButton("cancelCap", I18n.T("Cancel", "Отмена"), 96, ButtonKind.Secondary) { DialogResult = DialogResult.Cancel, Margin = new Padding(16, 0, 8, 0) };
        var save = new ProviderButton("saveCap", I18n.T("Save", "Сохранить"), 116, ButtonKind.Primary);
        actions.Controls.Add(cancel, 1, 0);
        actions.Controls.Add(save, 2, 0);
        root.Controls.Add(actions, 0, 3);
        CancelButton = cancel;
        AcceptButton = save;
        box.Text = current > 0 ? current.ToString() : "";
        save.Click += (_, _) =>
        {
            try
            {
                Value = SwarmAdvisers.ParseRate(box.Text, I18n.T("Limit", "Лимит"));
                DialogResult = DialogResult.OK;
            }
            catch (InvalidDataException ex)
            {
                note.ForeColor = Theme.WarningText;
                note.Text = ex.Message;
                note.AccessibleName = ex.Message;
            }
        };
    }
}

// Paste-and-check editor for the provider template: shows a ready example and validates every line before import.
internal sealed class ProviderListDialog : Form
{
    internal static string Example =>
        I18n.T("# Example. One line per service, columns separated by | or Tab. Lines starting with # are skipped.\r\n", "# Пример. Одна строка — один сервис, колонки через | или Tab. Строки с # пропускаются.\r\n") +
        I18n.T("# name | Base URL | API key | models, comma-separated | RPM | RPH\r\n", "# имя | Base URL | API-ключ | модели через запятую | RPM | RPH\r\n") +
        I18n.T("Main | https://api.example.com/v1 | PASTE-KEY | model-fast, model-smart | 60 | 1000\r\n", "Основной | https://api.example.com/v1 | ВСТАВЬТЕ-КЛЮЧ | model-fast, model-smart | 60 | 1000\r\n") +
        I18n.T("Backup | https://llm.example.org/v1 | PASTE-KEY\r\n", "Запасной | https://llm.example.org/v1 | ВСТАВЬТЕ-КЛЮЧ\r\n") +
        I18n.T("Own server | https://ai.example.com/v1 | PASTE-KEY | | 30 |\r\n", "Свой сервер | https://ai.example.com/v1 | ВСТАВЬТЕ-КЛЮЧ | | 30 |\r\n");

    readonly TextBox editor = new()
    {
        Name = "providerList",
        AccessibleName = I18n.T("Service list", "Список сервисов"),
        Multiline = true,
        AcceptsReturn = true,
        WordWrap = false,
        ScrollBars = ScrollBars.Both,
        MaxLength = 262144,
        BorderStyle = BorderStyle.None
    };

    readonly Label status = ProviderUi.Label("", Theme.Small);
    readonly ProviderButton add;
    readonly Action<string> import;

    internal ProviderListDialog(Action<string> importer, Func<string> clipboard)
    {
        import = importer;
        Text = I18n.T("ZeroIDE · Service list", "ZeroIDE · Список сервисов");
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        SubagentDialogTheme.Window(this);
        ClientSize = new Size(820, 560);
        MinimumSize = SizeFromClientSize(new Size(700, 470));
        {
            var minLogical = new Size(700, 470);
            Load += (_, _) => MinimumSize = SizeFromClientSize(new Size(LogicalToDeviceUnits(minLogical.Width), LogicalToDeviceUnits(minLogical.Height)));
        }
        var root = ProviderUi.Column(56, -100, 52, 26, 48);
        root.Padding = new Padding(18, 8, 18, 10);
        Controls.Add(root);
        var head = ProviderUi.Column(29, 22);
        head.Controls.Add(ProviderUi.Label(I18n.T("Service list", "Список сервисов"), PanelTypography.Get(20, true), Theme.TextPrimary), 0, 0);
        head.Controls.Add(ProviderUi.Label(I18n.T("Edit the example or paste your own list. It is checked right away.", "Отредактируйте пример или вставьте свой список. Проверка идёт сразу."), Theme.Body), 0, 1);
        root.Controls.Add(head, 0, 0);
        var well = new SurfacePanel(pad: 10);
        well.Content(editor);
        editor.Font = Theme.FontMono(10);
        editor.ForeColor = Theme.TextPrimary;
        DarkScroll.Apply(editor);
        root.Controls.Add(well, 0, 1);
        var legend = ProviderUi.Column(26, -100);
        legend.Controls.Add(ProviderUi.Label(I18n.T("Columns: name | Base URL | API key | models, comma-separated | RPM | RPH", "Колонки: имя | Base URL | API-ключ | модели через запятую | RPM | RPH"), Theme.SmallStrong, Theme.TextPrimary), 0, 0);
        legend.Controls.Add(ProviderUi.Label(I18n.T("Models, RPM and RPH can be skipped: no models means auto-pick, empty or 0 means no limit.", "Модели, RPM и RPH можно пропустить: без моделей — автовыбор, пусто или 0 — без лимита."), Theme.Small), 0, 1);
        root.Controls.Add(legend, 0, 2);
        root.Controls.Add(status, 0, 3);
        var actions = ProviderUi.Line(0, 0, -100, 0, 0);
        var paste = new ProviderButton("pasteClipboard", I18n.T("From clipboard", "Из буфера"), 120, ButtonKind.Outline, IconKind.Copy);
        var sample = new ProviderButton("restoreExample", I18n.T("Example", "Пример"), 100, ButtonKind.Secondary) { Margin = new Padding(8, 0, 0, 0) };
        var cancel = new ProviderButton("cancelList", I18n.T("Cancel", "Отмена"), 96, ButtonKind.Secondary) { DialogResult = DialogResult.Cancel, Margin = new Padding(16, 0, 8, 0) };
        add = new ProviderButton("importList", I18n.T("Add", "Добавить"), 116, ButtonKind.Primary);
        actions.Controls.Add(paste, 0, 0);
        actions.Controls.Add(sample, 1, 0);
        actions.Controls.Add(cancel, 3, 0);
        actions.Controls.Add(add, 4, 0);
        root.Controls.Add(actions, 0, 4);
        CancelButton = cancel;
        paste.Click += (_, _) =>
        {
            try
            {
                var t = clipboard();
                if (string.IsNullOrWhiteSpace(t))
                {
                    Say(I18n.T("The clipboard has no text.", "В буфере обмена нет текста."), true);
                    return;
                }
                editor.Text = t.Replace("\r\n", "\n").Replace("\n", "\r\n");
            }
            catch { Say(I18n.T("Could not read the clipboard.", "Не удалось прочитать буфер обмена."), true); }
        };
        sample.Click += (_, _) => editor.Text = Example;
        editor.TextChanged += (_, _) => Recheck();
        add.Click += (_, _) =>
        {
            try
            {
                import(editor.Text);
                DialogResult = DialogResult.OK;
            }
            catch (InvalidDataException ex) { Say(ex.Message, true); }
        };
        editor.Text = Example;
        editor.Select(0, 0);
    }

    void Say(string why, bool bad)
    {
        status.ForeColor = bad ? Theme.WarningText : Theme.TextSecondary;
        status.Text = why;
        status.AccessibleName = why;
    }

    void Recheck()
    {
        if (editor.Text == Example)
        {
            add.Enabled = false;
            Say(I18n.T("This is an example: replace the addresses and keys with your own or paste a ready list.", "Это пример: замените адреса и ключи своими или вставьте готовый список."), false);
            return;
        }
        try
        {
            int n = ProviderSetupForm.ParseList(editor.Text).Count;
            add.Enabled = true;
            Say(I18n.T($"Ready to add: {n} {Word(n)}.", $"Готово к добавлению: {n} {Word(n)}."), false);
        }
        catch (InvalidDataException ex)
        {
            add.Enabled = false;
            Say(ex.Message, true);
        }
    }

    static string Word(int n) => !I18n.IsRu ? (n == 1 ? "service" : "services") : n % 10 == 1 && n % 100 != 11 ? "сервис" : n % 10 is >= 2 and <= 4 && (n % 100 < 10 || n % 100 >= 20) ? "сервиса" : "сервисов";
}

// Dark system scrollbars for text boxes and lists on the dark dialogs (Windows 10 1809+). Older systems keep the default look.
internal static class DarkScroll
{
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);
    [System.Runtime.InteropServices.DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    internal static void Set(IntPtr hwnd)
    {
        try
        {
            SetWindowTheme(hwnd, "DarkMode_Explorer", null);
        }
        catch { /* No theme API: default scrollbars. */ }
    }

    internal static void Apply(Control c)
    {
        if (c.IsHandleCreated)
            Set(c.Handle);
        c.HandleCreated += (_, _) => Set(c.Handle);
    }
}
