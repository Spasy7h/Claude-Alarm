using System;
using System.Collections.Generic;

namespace ClaudeAlarm
{
    // Source strings in the code are Russian; this dictionary maps them to English (the default UI language).
    static class T
    {
        public static bool Ru = false;
        static Dictionary<string, string> en;
        public static string En(string ru)
        {
            if (en == null) en = LangData.Build();
            string v; return en.TryGetValue(ru ?? "", out v) ? v : ru;
        }
        public static string S(string ru) { return Ru ? ru : En(ru); }
    }

    static class LangData
    {
        public static Dictionary<string, string> Build()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            d["Ответ завершён"] = "Reply finished";
            d["Ждёт разрешения"] = "Waiting for permission";
            d["Ждёт вашего ввода (простой)"] = "Waiting for your input (idle)";
            d["Другие уведомления / вопрос"] = "Other notifications / questions";
            d["Субагент завершил работу"] = "Subagent finished";
            d["Сессия началась"] = "Session started";
            d["Сессия закончилась"] = "Session ended";
            d["Хук Stop: Claude закончил отвечать."] = "Stop hook: Claude finished responding.";
            d["Хук Notification (permission_prompt): Claude остановился и ждёт, пока вы разрешите действие."] = "Notification hook (permission_prompt): Claude stopped and is waiting for you to approve an action.";
            d["Хук Notification (idle_prompt): Claude закончил и давно ждёт ваш следующий запрос."] = "Notification hook (idle_prompt): Claude finished and has been waiting a while for your next prompt.";
            d["Хук Notification (прочие): вопросы к вам, авторизация и т.п."] = "Notification hook (other): questions for you, authentication, etc.";
            d["Хук SubagentStop: закончил работу субагент (Task). Может быть шумно."] = "SubagentStop hook: a subagent (Task) finished. Can be noisy.";
            d["Хук SessionStart: запуск или возобновление сессии."] = "SessionStart hook: a session started or resumed.";
            d["Хук SessionEnd: сессия завершена."] = "SessionEnd hook: the session ended.";
            d["Claude закончил в проекте {project}"] = "Claude finished in project {project}";
            d["Claude ждёт разрешения в проекте {project}"] = "Claude is waiting for permission in project {project}";
            d["Claude ждёт вашего ответа"] = "Claude is waiting for your reply";
            d["Claude хочет вашего внимания"] = "Claude wants your attention";
            d["Субагент закончил"] = "Subagent finished";
            d["Колокольчик"] = "Chime";
            d["Звонок (колокол)"] = "Bell";
            d["Будильник (бип-бип-бип)"] = "Alarm clock (beep-beep-beep)";
            d["Сирена"] = "Siren";
            d["Три бипа"] = "Three beeps";
            d["Жужжалка (зуммер)"] = "Buzzer";
            d["Мелодия"] = "Melody";
            d["Не удалось разобрать "] = "Could not parse ";
            d["\nФайл не изменён."] = "\nThe file was not modified.";
            d["Неожиданный формат "] = "Unexpected format of ";
            d[". Файл не изменён."] = ". The file was not modified.";
            d["нажмите, чтобы выключить"] = "click to dismiss";
            d["Я проснулся — выключить"] = "I'm awake — turn off";
            d["Отложить на "] = "Snooze for ";
            d[" мин"] = " min";
            d["Хуки подключены: "] = "Hooks connected: ";
            d["Хуки отключены."] = "Hooks disconnected.";
            d["Ярлык: "] = "Shortcut: ";
            d["Звон остановлен."] = "Ringing stopped.";
            d["Звук включён."] = "Sound enabled.";
            d["Режим: "] = "Mode: ";
            d["Звук выключен."] = "Sound muted.";
            d["Тестовый сигнал"] = "Test signal";
            d["ClaudeAlarm.exe [--install | --uninstall | --status | --mode notify|alarm | --test <Stop|Permission|Idle|Other> | --stop | --mute [минуты] | --unmute]"] = "ClaudeAlarm.exe [--install | --uninstall | --status | --mode notify|alarm | --test <Stop|Permission|Idle|Other> | --stop | --mute [minutes] | --unmute]";
            d["Ошибка: "] = "Error: ";
            d["Claude Alarm: звук для Claude Code"] = "Claude Alarm: sound alerts for Claude Code";
            d["Claude Alarm — звук для Claude Code"] = "Claude Alarm — sound alerts for Claude Code";
            d["Основное"] = "General";
            d["События"] = "Events";
            d["Будильник"] = "Alarm clock";
            d["Подключение к Claude Code"] = "Claude Code connection";
            d["Хуки пишутся в: "] = "Hooks are written to: ";
            d["Режим"] = "Mode";
            d["Уведомление — короткий сигнал и маленькое окошко (звук настраивается на вкладке «События»)"] = "Notification — a short sound and a small popup (sound is set on the \"Events\" tab)";
            d["Будильник — звонит и жужжит без остановки, пока вы не нажмёте «Я проснулся» (вкладка «Будильник»)"] = "Alarm clock — rings and buzzes non-stop until you click \"I'm awake\" (\"Alarm clock\" tab)";
            d["Какие ответы озвучивать"] = "Which replies to announce";
            d["Только финальный ответ: молчать, если Claude лишь запустил фоновую задачу и скоро продолжит"] = "Final answer only: stay silent if Claude has merely launched a background task and will continue soon";
            d["Если фоновая задача висит дольше этого и Claude молчит — всё равно позвонить через"] = "If a background task hangs longer than this and Claude stays silent — ring anyway after";
            d["мин (0 = не звонить)"] = "min (0 = never ring)";
            d["Общие настройки"] = "General settings";
            d["Выключить все звуки"] = "Mute all sounds";
            d["30 мин"] = "30 min";
            d["1 час"] = "1 hour";
            d["До завтра"] = "Tomorrow";
            d["Снять"] = "Clear";
            d["Тихие часы (для режима «Уведомление»): с"] = "Quiet hours (Notification mode): from";
            d["до"] = "to";
            d["Общая громкость:"] = "Master volume:";
            d["Останавливать звон, когда я ответил или разрешил действие"] = "Stop ringing when I reply or approve an action";
            d["Голос:"] = "Voice:";
            d["Звонить по завершении ответа, только если он шёл дольше"] = "Ring when a reply finishes only if it took longer than";
            d["сек (0 = всегда)"] = "sec (0 = always)";
            d["(по умолчанию)"] = "(default)";
            d["Запуск"] = "Startup";
            d["Запускать вместе с Windows (сразу в трее)"] = "Start with Windows (straight to the tray)";
            d["Запускать вместе с Claude Code (иконка в трее появится при старте сессии; нужно подключение выше)"] = "Start with Claude Code (the tray icon appears when a session starts; needs the connection above)";
            d["Создать ярлык на рабочем столе"] = "Create desktop shortcut";
            d["Ярлык создан:\n"] = "Shortcut created:\n";
            d["Закрытие окна крестиком не выключает программу: она остаётся в трее (значок у часов)."] = "The X button keeps the app running in the tray (icon near the clock).";
            d["События (галочка = включено)"] = "Events (checked = enabled)";
            d["Звук:"] = "Sound:";
            d["Файл…"] = "File…";
            d["Громкость:"] = "Volume:";
            d["Режим:"] = "Mode:";
            d["Один раз"] = "Once";
            d["Повторить несколько раз"] = "Repeat several times";
            d["Пока не выключу"] = "Until I turn it off";
            d["Повторов:"] = "Repeats:";
            d["пауза, сек:"] = "pause, sec:";
            d["Макс. длительность звона (режим «Пока не выключу»), сек:"] = "Max ringing time (\"Until I turn it off\" mode), sec:";
            d["Проговорить фразу:"] = "Speak a phrase:";
            d["{project} — папка проекта, {message} — текст уведомления"] = "{project} — project folder, {message} — notification text";
            d["Показать всплывающее окно (клик по нему выключает звон)"] = "Show a popup (clicking it stops the ringing)";
            d["Своя команда:"] = "Command:";
            d["Через cmd. Переменные: CLAUDE_ALARM_EVENT / _PROJECT / _CWD / _MESSAGE"] = "Run via cmd. Variables: CLAUDE_ALARM_EVENT / _PROJECT / _CWD / _MESSAGE";
            d["Проверить это событие"] = "Test this event";
            d["Режим «Будильник» — чтобы разбудить"] = "\"Alarm clock\" mode — to wake you up";
            d["Мелодия:"] = "Tune:";
            d["Жужжать (резкий зуммер) между звонками"] = "Buzz (harsh buzzer) between rings";
            d["Выставлять громкость Windows на максимум и снимать «Без звука» (после выключения вернуть как было)"] = "Set Windows volume to maximum and unmute (restored afterwards)";
            d["Мигать красным на весь экран (на всех мониторах) с большой кнопкой «Я проснулся»"] = "Flash red full-screen (all monitors) with a big \"I'm awake\" button";
            d["Звонить не дольше (мин, 0 = пока не выключите):"] = "Ring for at most (min, 0 = until you stop it):";
            d["Кнопка «Отложить» откладывает на (мин):"] = "\"Snooze\" postpones by (min):";
            d["Будильник игнорирует «Тихие часы» (иначе ночью он бы молчал), но уважает «Выключить все звуки» и «Тишина на…». "] = "The alarm ignores \"Quiet hours\" (it would stay silent at night otherwise) but respects \"Mute all sounds\" and \"Mute for…\". ";
            d["Если «Останавливать звон, когда я ответил» включено, то по «Ответ завершён» будильник выключается только вашим следующим сообщением в Claude Code или кнопкой; "] = "If \"Stop ringing when I reply\" is on, a \"Reply finished\" alarm is stopped only by your next message in Claude Code or the button; ";
            d["по «Ждёт разрешения» — ещё и разрешением действия."] = "a \"Waiting for permission\" alarm is also stopped by approving the action.";
            d["Push на телефон (необязательно): тема ntfy или полный URL"] = "Phone push (optional): ntfy topic or full URL";
            d["Установите приложение ntfy на телефон и подпишитесь на тему. Срочное уведомление пробьёт «Не беспокоить» и зазвонит/завибрирует. "] = "Install the ntfy app on your phone and subscribe to the topic. An urgent notification breaks through Do Not Disturb and rings/vibrates. ";
            d["Придумайте длинную случайную тему: текст уведомления (проект и сообщение Claude) уходит на сервер ntfy.sh, а любой, кто знает тему, может его прочитать."] = "Use a long random topic: the notification text (project and Claude's message) goes to the ntfy.sh server and anyone who knows the topic can read it.";
            d["Проверить будильник (БУДЕТ ГРОМКО)"] = "Test alarm (WILL BE LOUD)";
            d["Остановить"] = "Stop";
            d["Сохранить и применить"] = "Save and apply";
            d["Папка настроек"] = "Settings folder";
            d["Файл: "] = "File: ";
            d["Звуки (*.wav;*.mp3;*.wma;*.m4a)|*.wav;*.mp3;*.wma;*.m4a|Все файлы|*.*"] = "Sounds (*.wav;*.mp3;*.wma;*.m4a)|*.wav;*.mp3;*.wma;*.m4a|All files|*.*";
            d["Тишина до "] = "Muted until ";
            d["● Подключено: Claude Code будет звонить"] = "● Connected: Claude Code will ring";
            d["○ Не подключено"] = "○ Not connected";
            d["Отключить от Claude Code"] = "Disconnect from Claude Code";
            d["Подключить к Claude Code"] = "Connect to Claude Code";
            d["Готово. Хуки добавлены в\n"] = "Done. Hooks were added to\n";
            d["\n\nОткройте /hooks в Claude Code или перезапустите уже запущенные сессии, чтобы они подхватили хуки."] = "\n\nOpen /hooks in Claude Code or restart running sessions so they pick up the hooks.";
            d["Сохранено "] = "Saved ";
            d["Тест будильника"] = "Alarm test";
            d["Открыть настройки"] = "Open settings";
            d["Режим: Уведомление"] = "Mode: Notification";
            d["Режим: Будильник"] = "Mode: Alarm clock";
            d["Тишина на 30 минут"] = "Mute for 30 minutes";
            d["Тишина на 1 час"] = "Mute for 1 hour";
            d["Тишина до завтра (8:00)"] = "Mute until tomorrow (8:00)";
            d["Снять тишину"] = "Clear mute";
            d["Остановить звон"] = "Stop ringing";
            d["Выход"] = "Exit";
            d["будильник"] = "alarm clock";
            d["уведомление"] = "notification";
            d[" (звук выключен)"] = " (sound muted)";
            d[" (тишина до "] = " (muted until ";
            d["Claude Alarm продолжает работать"] = "Claude Alarm keeps running";
            d["Значок остался в трее у часов. Правый клик — меню, «Выход» — закрыть совсем."] = "The icon stays in the tray near the clock. Right-click for the menu, \"Exit\" to quit completely.";
            d["Только долгие ответы: звонить, если ответ занял больше"] = "Long replies only: ring if the reply took longer than";
            d["мин (короткие обсуждения не будут звенеть)"] = "min (quick back-and-forth won't ring)";
            return d;
        }
    }
}



