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
- Optional Windows application notification-triggered alarms (Teams, Discord, Outlook, etc.), with explicit Windows permission and a packaged installation.
- Optional Microsoft Teams message-triggered alarms through Graph for new personal chats, with opt-in group chats.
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

## Windows application notification alarms (no Microsoft account registration)

Use this trigger when you want to ring on Windows notifications rather than connect to a chat service. Windows requires package identity and the user's explicit permission to access notifications. The ordinary unpackaged EXE still supports scheduled alarms and Graph, but cannot monitor Windows notifications. See [Microsoft's notification listener documentation](https://learn.microsoft.com/windows/apps/develop/notifications/app-notifications/notification-listener).

### Build the notification-enabled package

On Windows 10 version 2004 or newer / Windows 11, install the .NET 8 SDK and a Windows SDK containing MakeAppx and SignTool (Visual Studio's Windows desktop development workload can install these). From the repository root:

```powershell
powershell -NoProfile -File .\src\packaging\Build-NotificationPackage.ps1
```

This publishes a self-contained x64 application and creates an unsigned MSIX under `src/BadWolfAlarm/bin/notification-package`. For normal installation, supply an approved code-signing certificate (with private key in CurrentUser\My) using `-CertificateThumbprint <thumbprint>`, then install the signed MSIX with Windows App Installer or Add-AppxPackage. The certificate must be trusted by Windows and comply with your organization policy. Use the same signer for updates.

For local development, only if Developer Mode and loose package registration are permitted by your IT policy, use:

```powershell
powershell -NoProfile -File .\src\packaging\Build-NotificationPackage.ps1 -RegisterForDevelopment
```

Close BadWolfAlarm with **Exit** in the system tray before running the development registration command. Each new development registration uses a higher MSIX revision if the same project version is already installed (e.g. 0.2.1.0 → 0.2.1.1), without changing the app's displayed version. The script verifies the registered version and folder before reporting success. Regular signed/unsigned package builds retain the project version. No uninstall is required for a normal development update.

The script does not change Windows security policies, create certificates or install trust roots. If package installation or notification access is blocked, ask your administrator. Back up your existing settings before switching to a packaged installation (Windows may use package-specific AppData); exit the unpackaged program from the tray and disable its old startup entry before running the packaged edition. Start **BadWolfAlarm** from the Start menu, not by opening the original unpackaged EXE. The packaged edition uses a Windows StartupTask rather than the unpackaged Run registry entry.

### Configure an alarm

1. In BadWolfAlarm, select **Add alarm → Application notification (Windows) → Choose application…**.
2. Click **Request access** and allow notification access in the Windows permission dialog.
3. Search for the desired application (e.g. Microsoft Teams). The list includes Start menu applications and actual notification sources, so no existing notification is needed to configure an alarm. Select the app and save.
4. Keep BadWolfAlarm running in the tray. If an app uses a different identity for its notifications, select the entry marked **notification detected** once a real notification arrives and click Refresh. The actual notification identity takes precedence over the installed-app entry with the same ID.

The alarm matches the exact Windows application identity, not a notification's title or text. Any new notification from the selected application (including calls, meeting reminders or other notifications from Teams) can trigger it. Existing notifications at arming time, dismissals and repeated snapshots are ignored. New notifications while the alarm is ringing or snoozed do not create extra sessions; after Stop, the alarm remains enabled for the next new notification. Notification bodies are never read, stored, forwarded or dismissed. The app uses the Windows notification-change event when available and checks current notifications every two seconds as a fallback. Notifications which never reach the Windows notification center, are suppressed, or disappear before observation may not be detected. The computer must be awake and the application running. Revoking the Windows permission stops detection; the application does not attempt to bypass restrictions.

## Microsoft Teams message alarms

This optional integration uses Microsoft Graph with your own work or school account. No Teams bot, hosted server, or client secret is needed.

1. In [Microsoft Entra admin center](https://entra.microsoft.com), register a desktop application (single tenant for your organization), if permitted by your IT policy.
2. In Authentication, add the **Mobile and desktop applications** platform with redirect URI `http://localhost`. Under API permissions, add Microsoft Graph **delegated** `User.Read` and `Chat.Read` (not application permissions). Grant consent if allowed; otherwise contact your administrator.
3. Copy the Application (client) ID and Directory (tenant) ID into **Settings (F10) → Microsoft Teams**. Click **Sign in to Microsoft Teams**, complete the browser sign-in, enable monitoring and save.
4. In **Add alarm**, check **Microsoft Teams message (Graph API)**, choose the sound, volume, snooze, Telegram behavior, and save. No date or time is needed. Enable **Include group chats** in Settings if desired.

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
