# Claude Alarm

**A real alarm clock for [Claude Code](https://claude.com/claude-code) on Windows.** Leave Claude working on a long task, take a nap, and get woken up the moment it finishes or needs your permission. It rings and buzzes non-stop, flashes the screen red and turns the volume up until you press *I'm awake*. For everyday work there is a quiet notification mode too.

![Real recording: Claude Code starts a background timer, Claude Alarm stays silent, then rings when Claude reports the timer is up](docs/demo.gif)

*A real, unedited screen recording (the app's interface was in Russian at the time). Claude starts a 5-second timer in the background and says it will report back: Claude Alarm stays silent, because that is not the final answer yet. It rings only when Claude says the timer is up.*

One small `.exe`, no installer and nothing extra to download. The interface is in English by default and switches to Russian with one button; the choice is remembered. [Русская версия ниже](#русский)

## Alarm clock mode

Most tools only play a short sound, which is easy to sleep through or miss when you are away from the desk. In *Alarm clock* mode Claude Alarm keeps ringing until you actually get up:

- the tune alternates with a harsh buzzer and never stops on its own (or stops after a time limit you choose);
- the screen flashes red on every monitor with big *I'm awake* and *Snooze* buttons;
- Windows volume is raised to maximum and unmuted, and restored after you turn the alarm off;
- quiet hours are ignored, because the point is to wake you up;
- an optional urgent push to your phone through [ntfy](https://ntfy.sh) breaks through Do Not Disturb and rings or vibrates there too;
- it only fires on Claude's **final** answer, not when Claude has merely launched a background task, so you are not woken up for nothing.

The alarm turns off with the button, with your next message to Claude, or (for a permission request) when you approve the action. Only one alarm rings at a time, and it can be switched on from the tray menu in one click.

![Alarm clock mode: full-screen red overlay with "I'm awake" and "Snooze" buttons](docs/alarm.png)

## Features

- **One-button setup.** *Connect to Claude Code* adds the hooks to `~/.claude/settings.json` and *Disconnect* removes only its own. Everything else in the file stays as it was, and a backup (`settings.json.bak-claudealarm`) is made before the first change.
- **Rings when Claude needs you:** a reply is finished, Claude waits for permission, sits idle waiting for your input or asks a question. Subagent finish and session start/end can be switched on too. Every event has its own sound, volume, repeat mode, spoken phrase, popup and custom command (Telegram, a webhook, anything `cmd` can run).
- **Final answer only.** Claude Code fires its `Stop` hook even when Claude has only launched a background task and will carry on later. Claude Alarm reads the session transcript and waits for the real final reply. If a background task hangs and Claude stays silent, it rings anyway after a configurable time.
- **Notification mode** for when you are at the desk: a short sound and a small popup that disappears by itself.
- **Long replies only.** Tick it and a finished reply rings only if it took longer than the threshold (1 minute by default, adjustable: half a minute, ten minutes…), so a quick back-and-forth about your project stays quiet. It is off by default, so a quick first test rings as expected. Permission requests still ring right away, because Claude is blocked until you answer.
- **Stays out of the way.** Ringing stops as soon as you reply or approve the action. You can mute everything, mute for 30 minutes, an hour or until 8:00 tomorrow, or set quiet hours.
- **Lives in the tray.** The X button hides the window; right-click the tray icon to switch mode, mute or stop ringing. It can start with Windows or together with Claude Code, and creates a desktop shortcut on request.

![Claude Alarm settings window with a "Waiting for permission" popup](docs/main.png)

## Install and use

Download `ClaudeAlarm.exe` from Releases (or [build it yourself](#build)), run it and press **Connect to Claude Code**. Claude Code sessions that are already running pick up the hooks after a restart or after you open `/hooks`. Sounds for each event are set on the **Events** tab; switch to **Alarm clock** mode when you need to be woken up.

![Events tab: per-event sound, volume, repeat mode, spoken phrase and custom command](docs/events.png)

When you connect, the exe copies itself to `C:\ProgramData\ClaudeAlarm\ClaudeAlarm.exe` (or to `%LOCALAPPDATA%\ClaudeAlarm` if that folder is not writable) and the hooks point there, so the downloaded file can be moved or deleted. Settings are stored in `%APPDATA%\ClaudeAlarm\settings.json`.

> Windows SmartScreen or your antivirus may warn about an unsigned exe downloaded from the internet. The full source is in this repository, and building it yourself takes a few seconds.

### Hooks it registers

| Claude Code hook | Used for |
|---|---|
| `Stop`, `SubagentStop`, `SessionStart`, `SessionEnd` | the corresponding events (only if enabled) |
| `Notification` | permission prompt, idle and other notifications (told apart by `notification_type`) |
| `UserPromptSubmit` | stops ringing when you write, measures reply time, cancels alarms that are still waiting |
| `PostToolUse` | stops ringing when you approve an action (only if *Stop ringing when I reply* is on) |
| `SessionStart` (`… tray`) | starts the tray app (only if *Start with Claude Code* is on) |

Hook processes return in well under half a second (`PostToolUse` takes about 0.1 s). The ringing itself runs in a separate process, so Claude Code never waits for it, and only one alarm clock rings at a time.

### Uninstall

Press **Disconnect from Claude Code**, untick **Start with Windows**, press **Save and apply** and choose **Exit** in the tray icon menu. Then delete `C:\ProgramData\ClaudeAlarm`, `%APPDATA%\ClaudeAlarm` and the desktop shortcut. `~/.claude/settings.json.bak-claudealarm` is the backup made before the first change; delete it once you no longer need it.

### Command line

```
ClaudeAlarm.exe --install | --uninstall | --status
ClaudeAlarm.exe --mode notify|alarm
ClaudeAlarm.exe --test <Stop|Permission|Idle|Other>
ClaudeAlarm.exe --stop | --mute [minutes] | --unmute
ClaudeAlarm.exe --shortcut
```

## Privacy

Everything runs locally. The only network request is the **optional** ntfy push in Alarm clock mode: the project folder name and Claude's notification text are sent to the topic you configure (on `ntfy.sh` by default, or to any URL you enter). Topics on ntfy.sh can be read by anyone who knows the name, so use a long random one or your own server.

## Build

All you need is Windows 10 or 11: the .NET Framework 4.x compiler `csc.exe` ships with Windows.

```powershell
.\build.ps1      # or double-click build.bat
```

The result is `dist\ClaudeAlarm.exe`. The source is in `src\`:

| File | Content |
|---|---|
| `Core.cs` | settings, JSON helper, sound synthesis, hooks installer for `settings.json` |
| `Ringer.cs` | ringing engine, alarm clock mode, system volume, transcript analysis, ntfy |
| `Runner.cs` | hook entry points |
| `UI.cs` | tray app, settings window, popup and alarm overlay, command line |
| `Lang.cs` | English translations |

For development and testing these environment variables help: `CLAUDE_CONFIG_DIR` (Claude Code's own setting, honoured here too), `CLAUDE_ALARM_DATA` (settings folder; also isolates the app from an instance you already have running), `CLAUDE_ALARM_INSTALL_DIR`, `CLAUDE_ALARM_SILENT=1` (no sound, no volume changes) and `CLAUDE_ALARM_SNAP=<prefix>` (save window screenshots and exit).

### Translations

Strings in the code are written in Russian and wrapped in `T.S("…")`; `Lang.cs` maps each of them to English, and `T.Ru` chooses the language. Improving the English text only touches `Lang.cs`. A third language would need `T.Ru` turned into a language code, one more dictionary and a language picker instead of the two-way button.

## License

MIT, see [LICENSE](LICENSE).

---

## Русский

**Настоящий будильник для Claude Code на Windows.** Оставьте Claude работать над долгой задачей, ложитесь спать, и он разбудит вас, как только закончит или попросит разрешения. Звонит и жужжит без остановки, мигает красным экраном и выкручивает громкость, пока вы не нажмёте «Я проснулся». Для обычной работы есть и тихий режим уведомлений. Один небольшой `.exe` без установщика.

**Режим «Будильник».** Короткий звук легко проспать или пропустить, когда вы не у компьютера, поэтому будильник звонит, пока вы действительно не встанете. Мелодия чередуется с резким зуммером, экран мигает красным на всех мониторах с большими кнопками «Я проснулся» и «Отложить», громкость Windows поднимается на максимум и потом возвращается как было. Тихие часы игнорируются, а по желанию приходит срочный push на телефон через ntfy, который пробивает «Не беспокоить». Будильник срабатывает только на **финальный** ответ Claude, а не когда тот лишь запустил фоновую задачу, так что зря он не разбудит. Выключается кнопкой, вашим следующим сообщением Claude или, если Claude просил разрешения, самим разрешением.

- **Подключение одной кнопкой.** «Подключить к Claude Code» добавляет хуки в `~/.claude/settings.json`, «Отключить» убирает только свои. Остальное в файле не трогается, перед первой правкой делается резервная копия.
- **Только финальный ответ.** Если Claude лишь запустил фоновую задачу и скоро продолжит, звонка не будет: программа дождётся настоящего финального ответа.
- **Режим «Уведомление»** для работы за компьютером: короткий звук и маленькое окошко, которое исчезает само.
- **Только долгие ответы.** Включите галочку, и звонок будет раздаваться, только если ответ занял больше порога (по умолчанию 1 минута, можно полминуты, десять минут…), поэтому короткие обсуждения проекта пройдут тихо. По умолчанию выключено, чтобы первая быстрая проверка сразу звенела. Запросы разрешения звонят сразу: Claude стоит и ждёт вас.
- **Не мешает.** Звон прекращается, как только вы ответили или разрешили действие. Есть «Выключить все звуки», тишина на 30 минут, час или до завтра и тихие часы. У каждого события свои звук, громкость, повторы, озвучиваемая фраза и своя команда.
- **Живёт в трее.** Крестик сворачивает окно в трей, правый клик по значку открывает меню. Есть автозапуск с Windows или вместе с Claude Code и кнопка ярлыка на рабочем столе.

**Установка.** Скачайте `ClaudeAlarm.exe` со страницы Releases, запустите и нажмите *Connect to Claude Code* (интерфейс переключается на русский кнопкой «Русский» внизу окна). Уже запущенные сессии Claude Code подхватят хуки после перезапуска или команды `/hooks`.

**Удаление.** Нажмите «Отключить от Claude Code», снимите галочку «Запускать вместе с Windows», нажмите «Сохранить и применить» и выберите «Выход» в меню значка в трее. Затем удалите папки `C:\ProgramData\ClaudeAlarm` и `%APPDATA%\ClaudeAlarm` и ярлык на рабочем столе. Файл `~/.claude/settings.json.bak-claudealarm` — резервная копия до первого изменения, его можно удалить, когда он станет не нужен.

Сборка: `.\build.ps1`, нужна только Windows 10 или 11. Лицензия MIT.

