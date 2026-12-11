# BadWolfAlarm

Windows desktop alarm clock built with WPF and .NET 8.

## Build and run

Open `src/BadWolfAlarm.sln` in Visual Studio 2022 with the .NET desktop development workload and .NET 8 SDK. Build and run the BadWolfAlarm project.

```powershell
dotnet build src/BadWolfAlarm.sln -c Release
dotnet run --project src/tests/BadWolfAlarm.Core.Tests -c Release
dotnet run --project src/tests/BadWolfAlarm.Ui.Tests -c Release
```

## Features

- Multiple independent one-time or recurring alarms, selectable weekdays.
- Custom audio files, output device, volume, optional 20-second fade-in, built-in fallback sound.
- Local Stop and configurable local Snooze.
- Telegram integration with a configurable remote silence (default: 2 minutes). Only Stop on the PC completes the current alarm occurrence.
- System tray, Windows startup, light/dark theme, upcoming alarm countdown.
- Persistent alarms and active sessions under `%LOCALAPPDATA%/BadWolfAlarm`.
- Wake timers for supported sleep states, subject to Windows power settings. The application cannot start a powered-off PC and requires a running Windows session. Missed scheduled occurrences are recovered within 24 hours; older occurrences are skipped.

## Telegram setup

1. Create a bot with @BotFather and copy the token.
2. Open Settings (F10) in BadWolfAlarm. Enter the token, enable Telegram, and save. You may initially leave the authorized user list empty (no remote control is allowed).
3. Open a private chat with the bot and send /start to receive your numeric user ID. Add that ID in Settings, test the connection and save.
4. Enable Telegram notifications for the relevant alarms. In Add/Edit alarm, set **Telegram silence (minutes)** (1–120, default 2). This is independent of local Snooze. Existing alarms without this setting default to two minutes.

The token is encrypted using Windows DPAPI for the current Windows user. Only configured user IDs in private chats can control alarms. No inbound port or external server is required.

When an alarm rings, Telegram sends a message with **Silence for N minutes**, using that alarm's configured duration (2 minutes by default). Clicking it stops the current sound, but the alarm remains active on the PC. After the configured interval the alarm rings again and sends a new message. Each ringing cycle has a distinct callback token, so obsolete buttons cannot affect a new cycle. Press **Stop** on the PC, even while silenced, to finish the occurrence. The next recurring alarm remains scheduled.

Commands: /start, /alarms, /next, /status, /stop, /snooze. Both remote stop and snooze use the current alarm's configured Telegram silence duration. For simultaneous alarms, use the individual Telegram buttons.

Network outages cannot stop local alarm scheduling or playback. Telegram delivery and message edits are best effort; after a restart, stale callback tokens are rejected.

## Shortcuts

| Shortcut | Action |
|---|---|
| Ctrl+N | Add alarm |
| F2 | Edit selected alarm |
| Delete | Delete selected alarm |
| F10 | Settings |
| Esc | Hide main window to tray; cancel Add/Edit alarm and Settings without saving |

Closing the main window hides it to the tray. Use the tray menu to exit; an active alarm triggers a confirmation.
