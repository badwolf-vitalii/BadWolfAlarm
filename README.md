# BadWolfAlarm

Windows desktop alarm clock built with WPF and .NET 8.

**Version: 0.2.1**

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
- Optional Microsoft Teams message-triggered alarms for new personal chats, with opt-in group chats.
- Telegram integration with a configurable remote silence (default: 2 minutes). Only Stop on the PC completes the current alarm occurrence.
- System tray, Windows startup, light/dark theme, upcoming alarm countdown.
- Optional dismissal of an active Windows screen saver when an alarm rings (enabled by default).
- Persistent alarms and active sessions under `%LOCALAPPDATA%/BadWolfAlarm`.
- Wake timers for supported sleep states, subject to Windows power settings. The application cannot start a powered-off PC and requires a running Windows session. Missed scheduled occurrences are recovered within 24 hours; older occurrences are skipped.

## Using the application

- Select **Add alarm** or press Ctrl+N, enter a future time and date or repeat weekdays, and configure sound and volume.
- Double-click an alarm or press F2 to edit it. Use **Enable / disable** to toggle its schedule without deleting it.
- When the alarm rings, use **Stop** to finish the current occurrence, or **Snooze** to postpone it. The next recurring occurrence remains scheduled.
- Set light or dark theme from the main window. Close the window or press Esc to keep the application running in the system tray.
- Configure Windows startup and optional wake timers in Settings (F10). Windows power settings and the selected audio device must allow wake and sound; test these on your PC before relying on an alarm.

### Screen saver dismissal

In Settings (F10) → Windows & startup, **Dismiss screen saver when an alarm rings** controls whether the application attempts to dismiss a running Windows screen saver at the start of each ringing cycle, including after local Snooze or Telegram silence. The option is enabled by default, including for existing installations, and can be disabled independently of the computer wake timer. This is best effort: Windows security, desktop access and simulated-input policy are respected; password protection and system screen saver settings are not changed. Test the behavior with your actual screen saver. If Windows blocks dismissal, the alarm still rings normally.

## Microsoft Teams message alarms

This optional integration uses Microsoft Graph with your own work or school account. No Teams bot, hosted server, or client secret is needed.

1. In [Microsoft Entra admin center](https://entra.microsoft.com), register a desktop application (single tenant for your organization), if permitted by your IT policy.
2. In Authentication, add the **Mobile and desktop applications** platform with redirect URI `http://localhost`. Under API permissions, add Microsoft Graph **delegated** `User.Read` and `Chat.Read` (not application permissions). Grant consent if allowed; otherwise contact your administrator.
3. Copy the Application (client) ID and Directory (tenant) ID into **Settings (F10) → Microsoft Teams**. Click **Sign in to Microsoft Teams**, complete the browser sign-in, enable monitoring and save.
4. In **Add alarm**, check **Ring on a new Microsoft Teams message**, choose the sound, volume, snooze, Telegram behavior, and save. No date or time is needed. Enable **Include group chats** in Settings if desired.

While BadWolfAlarm is running with an enabled message alarm, it checks new personal messages approximately every 15 seconds. Your own messages, system events, deleted messages and history from before monitoring starts are ignored. Group chats are opt-in; meeting chats and Teams channels are not monitored. Stop completes the current session but leaves the message alarm enabled for the next incoming message. Additional messages detected while it rings or is snoozed do not start extra sessions or cancel silence. Multiple new messages in one poll are coalesced. The usual local Stop, Snooze, Telegram silence and screen saver behavior apply.

Microsoft sign-in tokens are stored encrypted with Windows DPAPI for the current Windows user under `%LOCALAPPDATA%/BadWolfAlarm/Teams`. Message bodies and sender names are not saved or sent to Telegram. Disconnecting or disabling monitoring stops Graph requests; to remove cached credentials, exit the app and delete its Teams cache folder. No Microsoft account password is stored by BadWolfAlarm.

The PC must be awake, connected to the internet, and BadWolfAlarm must be running (the tray is sufficient). Microsoft Graph indexing, throttling, network or organization policies may delay or prevent detection; this is not a guaranteed real-time emergency alert. Existing messages at startup do not trigger the alarm. The monitoring status appears in the main window.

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

Closing the main window hides it to the tray. Use the tray menu to exit; an active alarm triggers a confirmation. Alarms and pending remote silence deadlines are saved and restored on restart. The application cannot ring while it is not running or the computer is powered off.
