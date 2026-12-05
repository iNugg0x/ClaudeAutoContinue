<div align="center">

<img src="docs/assets/banner.png" alt="Claude Auto Continue — automatic resume and message queue for Claude Desktop" width="100%">

<br>

![Version](https://img.shields.io/badge/version-1.0.0-00B050?style=for-the-badge)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge&logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![Languages](https://img.shields.io/badge/languages-22-00B050?style=for-the-badge)
![Local](https://img.shields.io/badge/100%25-local-43C78B?style=for-the-badge)

**[Português](README.md)** · **[English](README.en.md)**

</div>

---

## What is Claude Auto Continue

**Claude Auto Continue** is a Windows app that watches **Claude Desktop** and handles two tedious jobs for you:

1. **Automatic resume** — it detects the usage-limit notice and the reset time, waits for the limit to end, then clicks Claude's safe resume button (`Continue` / `Try again`).
2. **Message queue** — write your messages (with file attachments) whenever it suits you, and Claude Auto Continue sends them one by one when Claude is free.

Everything runs **on your PC**: settings, queue, attachments and history live in local files, and no external service is used.

> [!NOTE]
> Claude Auto Continue is an independent project and is **not affiliated with, sponsored by or endorsed by Anthropic**. "Claude" is a trademark of Anthropic. The app only uses the accessibility (UI Automation) elements that Claude Desktop exposes on Windows.

## Contents

- [Features](#features)
- [How it works](#how-it-works)
- [Install and build](#install-and-build)
- [Getting started](#getting-started)
- [The tabs](#the-tabs)
- [Duplicate protection](#duplicate-protection)
- [Global shortcuts](#global-shortcuts)
- [Languages](#languages)
- [Themes](#themes)
- [Data, privacy and log](#data-privacy-and-log)
- [Project structure](#project-structure)
- [Troubleshooting](#troubleshooting)
- [Known limitations](#known-limitations)
- [Contributing](#contributing) · [License](#license)

<!--
SCREENSHOTS — take them on Windows, save them in docs/screenshots/ and uncomment this block:

## Screenshots

| Monitoring | Auto Write |
|:--:|:--:|
| ![Monitoring](docs/screenshots/monitoring.png) | ![Auto Write](docs/screenshots/auto-write.png) |
| **History** | **Settings** |
| ![History](docs/screenshots/history.png) | ![Settings](docs/screenshots/settings.png) |
-->

## Features

| | |
|---|---|
| 🔎 **Monitoring** | Checks Claude in the background (every 30–120 s) and shows its state, the countdown to reset, and the number of checks and clicks. |
| 🖱️ **Safe clicks** | Only clicks Claude's resume buttons, and **only after** the limit notice is gone. Automatic clicking can be turned off. |
| 📨 **Message queue** | Several messages, each with several attachments, reorderable. The queue survives Windows restarts. |
| 🛡️ **No duplicates** | A send that cannot be confirmed is never repeated automatically. |
| 🧾 **History & statistics** | A record of everything that happened, with search, filters and CSV export. |
| 📋 **Templates** | Reusable messages, one click away. |
| 🔔 **System tray** | Runs in the background; Windows notifications for limit restored, message sent, response finished and errors. |
| ⌨️ **Global shortcuts** | Pause, resume, show/hide and stop everything, even with the window hidden. |
| 🚀 **Start with Windows** | Optional, no admin rights; can also start Claude Desktop with you. |
| 🌍 **22 languages** | The whole interface switches instantly, including recent activity and history. |
| 🎨 **Themes** | Black (default) and White. |

## How it works

<p align="center">
  <img src="docs/assets/how-it-works.png" alt="Flow: monitor, detect the limit, wait for reset, resume, send the queue" width="100%">
</p>

1. **Monitor** — every N seconds it reads the Claude Desktop window and tells three situations apart: *responding*, *limit active* and *no limit visible*.
2. **Detect the limit** — it reads the limit notice and the reset time (English and Portuguese notices are recognised, e.g. `Paused: Your free usage returns at 4:10 PM`, with AM/PM converted to the Windows local time).
3. **Wait for reset** — countdown in the app, plus your configured delay (0, 15, 30 or 60 s). Even after the expected time it **does not click while the limit notice is still visible**.
4. **Resume** — clicks the safe resume button and checks that the notice disappeared.
5. **Send the queue** — if automatic sending is on, Claude is open, no limit is visible and no response is in progress, it sends the pending messages one at a time. While the queue is being sent, automatic resume clicks stay suspended until a new limit is detected.

> Detection depends on the accessibility names and controls of the installed Claude Desktop version. Validate it on your machine, especially after Claude updates.

## Install and build

**Prebuilt:** download the latest `.zip` from **Releases** (here on GitHub), extract it to a folder and run `ClaudeAutoContinue.exe`.

**Build it yourself — requirements:** Windows 10 or 11 (x64) and the [.NET 10 SDK](https://dotnet.microsoft.com/download). You don't need administrator rights to use the app.

In PowerShell, from the project folder:

```powershell
.\windows\build-exe.ps1
```

or directly:

```powershell
dotnet publish .\ClaudeAutoContinue.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true
```

The executable ends up at:

```text
bin\Release\net10.0-windows\win-x64\publish\ClaudeAutoContinue.exe
```

> [!IMPORTANT]
> The `windows\` folder must stay next to the executable: it holds the `resume-watcher.ps1` and `queue-sender.ps1` engines and the icon. The translations (`Lang\*.txt`) are already embedded **inside** the `.exe`.

## Getting started

1. Open **Claude Desktop** and sign in.
2. Open **Claude Auto Continue**, go to **Monitoring** → **Start monitoring**.
3. (Optional) In **Auto Write**, type messages, attach files and press **Add to queue**. Keep *Automatically send when Claude is available* on.
4. You can close the window: Claude Auto Continue keeps running in the system tray. To quit for good, use **Exit completely** (tray menu or *File → Exit*).

Opening Claude Auto Continue a second time just brings the existing window to the front (single instance).

## The tabs

| Tab | What it is for |
|---|---|
| **Monitoring** | Start, stop, pause and resume. Shows the state, the countdown, the check interval (30/60/90/120 s), the delay after reset (0/15/30/60 s), the automatic-clicking switch and recent activity. |
| **Auto Write** | Compose messages, attach files and manage the queue (move up/down, remove, clear sent, *Send now*, *Mark as sent*, *Re-queue*). States: Waiting, Sending, Sent, Error and Uncertain. |
| **History** | Everything that happened (queued, attempts, sends, errors, clicks, limits…) with date/time, origin (**Manual** = your action, **Automatic** = monitoring) and result. Search, filters by event/origin/period, per-message detail and **Export CSV**. |
| **Statistics** | Counts computed locally from the history and the queue. |
| **Templates** | A library of ready-made messages — see below. |
| **Settings** | Language, themes, start with Windows, notifications and global shortcuts. |
| **About** | Version, data and log folders (with buttons to open them). |

### Templates

Save the messages you use often (for example "Continue", a long prompt or a set of instructions) and reuse them in one click instead of retyping them.

- **Save:** give it a name, type the text and press **Save template**.
- **Use in Auto Write:** loads the text into the writing box so you can edit it before sending.
- **Add to queue:** puts the template straight into the send queue.
- **New / Delete:** creates a blank template or deletes the selected one.

## Duplicate protection

- Every message has a unique ID; **confirmed** sends are kept in a permanent ledger (`sent-ledger.jsonl`).
- Before pressing Enter, the engine checks that the text was actually pasted — an empty box is never mistaken for "sent".
- If a send started but **could not be confirmed** (or the app/PC stopped halfway), the message becomes **Uncertain** and is **never** resent on its own. The app asks: *it was sent* / *it was not sent (re-queue)* / *decide later*.
- Only one send runs at a time (mutex), and the engine only writes the item it changes, never erasing messages added in the meantime.

## Global shortcuts

They work with the window hidden and can be changed in **Settings → Global shortcuts**.

| Action | Default |
|---|---|
| Pause monitoring | `Ctrl+Alt+Shift+P` |
| Resume monitoring | `Ctrl+Alt+Shift+R` |
| Show / hide window | `Ctrl+Alt+Shift+H` |
| Toggle automatic sending | `Ctrl+Alt+Shift+A` |
| Stop all automatic actions | `Ctrl+Alt+Shift+X` |

Rules: at least two modifiers; reserved combinations (Windows, Claude Desktop/Electron shortcuts) and `Ctrl+Alt+letter` (AltGr on many keyboards) are rejected; if another program already uses the combination, the app warns you. *Stop all* ends monitoring and any send in progress.

## Languages

The interface starts in English. In **Settings → Language** pick one of 22 languages; the change is immediate and remembered.

| | | | |
|---|---|---|---|
| `en` English | `pt` Português | `pt-BR` Português (Brasil) | `fr` Français |
| `es` Español | `ar` العربية | `pl` Polski | `el` Ελληνικά |
| `tr` Türkçe | `sv` Svenska | `ru` Русский | `uk` Українська |
| `de` Deutsch | `it` Italiano | `nl` Nederlands | `ja` 日本語 |
| `ko` 한국어 | `zh` 中文 | `cs` Čeština | `ro` Română |
| `hu` Magyar | `id` Bahasa Indonesia | | |

**Everything** is translated: menus, tabs, buttons, lists, states, recent activity, history, statistics, the tray, notifications and dialogs. Lines coming from the monitoring engine (written in Portuguese) are translated on the fly. In Arabic the window reads right to left.

**Fixing or adding translations:** the texts live in `Lang\<code>.txt` as `key=text` (`\n` = new line; `{0}`, `{1}` = inserted values). A missing key falls back to the base language (`pt-BR` → `pt`) and then English. For a new language, copy `Lang\en.txt`, translate it and add it to the list in `MainWindow.Language.cs`.

## Themes

In **Settings → Themes** choose **White** or **Black** (default); it applies instantly and is remembered. The dark palette (Delquen) uses background `#252525`, panels `#303030`, buttons `#414141`, text `#F0F0F0` / `#B8B8B8`, accent `#00B050` and borders `#666666`. Text boxes follow the theme (dark in the black theme).

## Data, privacy and log

Nothing leaves your computer.

| File / folder | Contents |
|---|---|
| `%LOCALAPPDATA%\ClaudeAutoContinue\settings.json` | Settings (language, theme, notifications, shortcuts…) |
| `…\queue.json` | The queue (order, state, attempts) |
| `…\attachments\<id>\` | Copies of the attachments — the queue doesn't depend on the original files |
| `…\history.jsonl` | Event history |
| `…\sent-ledger.jsonl` | Permanent record of confirmed sends |
| `…\templates.json` | Message templates |
| `…\control.json` | Pause / automatic sending in real time |
| `%USERPROFILE%\.cache\claude-ac\resume-watcher.log` | Monitoring engine log (original text) |

**Start with Windows** (Settings → *Startup & Background*) uses `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` — per user, no administrator. Two independent options: start Claude Auto Continue (`--minimized`, starts in the tray and resumes monitoring if it was active) and start Claude Desktop (`--start-claude-only`, uses the normal Windows mechanism, confirms it is running and exits). No Claude files are modified.

## Project structure

```text
ClaudeAutoContinue/
├── ClaudeAutoContinue.csproj            .NET 10 project (WPF + WinForms for the tray icon)
├── App.xaml / .cs            Startup, theme, single instance
├── MainWindow.xaml           UI (every text has a translation Uid)
├── MainWindow*.cs            Logic: monitoring, queue, history, settings, languages
├── Services/                 Loc (translations), models, files, tray, shortcuts, startup
├── Lang/                     Translations (en.txt, pt.txt, … 22 files)
│   └── src/                  Translation sources + build.py (validates and generates the .txt)
├── windows/
│   ├── resume-watcher.ps1    Monitoring engine
│   ├── queue-sender.ps1      Queue sending engine
│   ├── build-exe.ps1         Build script
│   └── claude-ac.ico           App and tray icon
├── docs/assets/              Logo, banner and diagram used by this README
└── tools/make-branding.py    Generates the logo, icon, banner and diagram
```

To regenerate the logo, icon and README images: `pip install pillow`, then `python tools/make-branding.py`.

## Troubleshooting

<details>
<summary><b>It doesn't click "Continue" / "Try again"</b></summary>

The limit notice is still visible (Claude Auto Continue waits for it to disappear) or automatic clicking is off. Check the **Monitoring** tab and the log at `%USERPROFILE%\.cache\claude-ac\resume-watcher.log`. After a Claude Desktop update the control names may have changed.
</details>

<details>
<summary><b>A message is "Uncertain"</b></summary>

By design: Claude Auto Continue couldn't confirm the send and, to avoid duplicates, doesn't retry. Open the conversation in Claude Desktop and use **Mark as sent** or **Re-queue**.
</details>

<details>
<summary><b>"Error" when attaching files</b></summary>

Claude's attach menu and file-picker window can vary with the Claude version and language. If a step can't be confirmed, the message is marked as an error and isn't resent on its own.
</details>

<details>
<summary><b>"Start Claude Desktop with Windows" doesn't work</b></summary>

This option looks for the **Microsoft Store** version of Claude Desktop. If it isn't installed, the app tells you it wasn't found.
</details>

<details>
<summary><b>The Yes / No buttons in pop-ups are in another language</b></summary>

Those buttons belong to Windows itself and follow the system language, not the app's.
</details>

<details>
<summary><b>Windows SmartScreen warns when opening the .exe</b></summary>

The executable you build is not digitally signed. You can continue via *More info → Run anyway*, or sign it with your own certificate.
</details>

## Known limitations

- Windows only (uses UI Automation, `RegisterHotKey` and the Windows registry).
- Automation depends on Claude Desktop's accessibility interface and may need tweaks after updates.
- Claude Auto Continue doesn't read your exact token balance: it only sees whether the limit notice is visible.
- The engine's (PowerShell) log file keeps the original text; only what the app displays is translated.

## Contributing

Suggestions, translation fixes and pull requests are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md) and use the issue templates. The change history is in [CHANGELOG.md](CHANGELOG.md).

## License

[MIT](LICENSE).


## Windows installer

The recommended end-user download is `ClaudeAutoContinue-1.0.0-Setup.exe` from **GitHub Releases**. The Inno Setup installer installs per-user (no administrator prompt), creates shortcuts, and registers a Windows uninstaller. User settings, queue, history and attachments are stored outside the installation folder and are preserved when uninstalling.

### Build the installer locally

Requirements: .NET 10 SDK and Inno Setup 6.

Run in PowerShell from the project folder:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ".\windows\build-installer.ps1"
```

The installer is created at `artifacts\ClaudeAutoContinue-1.0.0-Setup.exe`.
