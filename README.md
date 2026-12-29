# Poise

Local webcam posture monitoring for Windows 11 — notices when you drift from your desk baseline and sends a specific cue, such as “Lift your head a little.”

[Get started](#get-started) · [Features](#key-features) · [Using Poise](#using-poise) · [How it works](#how-it-works) · [Build from source](#build-from-source)

![Windows 11](https://img.shields.io/badge/Windows-11-2F6F5E?style=flat-square)
![.NET 10](https://img.shields.io/badge/.NET-10-2F6F5E?style=flat-square)
![ONNX Runtime](https://img.shields.io/badge/Inference-Local%20ONNX-2F6F5E?style=flat-square)

https://github.com/user-attachments/assets/2115d01c-3cc8-4e3f-8e6f-a0ea44cc2821

*28-second walkthrough: four-second baseline calibration, live eye and shoulder tracking, glance immunity, drift countdown and gentle check reminder, automatic recovery, multi-desk profiles, and low-footprint tray mode — 100% on-device.*

<details>
<summary>Static screenshots (Monitor, Reminder, Alerts, Desks)</summary>

| Monitor | Live reminder |
| --- | --- |
| ![Poise Monitor showing an illustrated camera preview with eye and shoulder markers and a 100% baseline match](assets/monitor.png) | ![Live reminder with a posture cue and a 15-minute snooze button](assets/reminder.png) |

| Alerts | Desks |
| --- | --- |
| ![Alerts tab with threshold, wait time, reminder cooldown, desktop and sound options, and Start with Windows](assets/alerts.png) | ![Desks tab showing a saved desk profile with camera name, calibration timestamp, and New desk and Edit controls](assets/desks.png) |

</details>

## Why Poise

If you spend long stretches at a desk, posture drift happens gradually and generic break timers either miss it or interrupt you when you are already sitting well. Poise watches your actual posture against a baseline you capture in a few seconds, then waits until drift persists before giving you a concrete correction.

Two bundled ONNX models (**YuNet** and **MoveNet SinglePose Lightning**) run completely on-device. Poise saves only numeric measurements, camera identifiers, and settings—never webcam frames—and uses software-only rendering so it can stay quiet in the system tray without holding a persistent GPU surface.

## Key features

| Capability | When it helps | What you get |
| --- | --- | --- |
| **Specific posture cues** | Your head drops, tilts, leans forward, or your shoulders creep up | Actionable nudges tied to the strongest deviation rather than a generic alert |
| **Smart reminder pacing** | Reaching for coffee or briefly glancing away | Configurable threshold, wait countdown, cooldown, and recovery check prevent repeat nags |
| **Multi-desk profiles** | Switching between a laptop stand, monitor arm, or chair height | Each desk remembers its own camera, baseline, and alert settings |
| **Tray-first controls & snooze** | Joining a meeting, screen sharing, or stepping away | Pause or snooze (15 min, 30 min, 1 hour) releases the camera until you resume |
| **Quiet when busy** | Presenting, gaming full-screen, or during Windows quiet time | Automatic reminders pause when Windows reports a busy notification state |
| **Local-only privacy** | Working in sensitive or camera-conscious environments | All inference runs locally; closing a calibrated window keeps monitoring in the tray |

## Get started

**Prerequisites:** Windows 11 and a webcam. In **Settings → Privacy & security → Camera**, allow desktop apps to access your camera.

1. Download the portable ZIP for [x64 (Intel or AMD)](https://github.com/Jaynik-S/Poise/releases/download/v1.0.0/Poise-win-x64.zip) or [ARM64 (Snapdragon)](https://github.com/Jaynik-S/Poise/releases/download/v1.0.0/Poise-win-arm64.zip).
2. Extract the entire ZIP and run `Poise.exe`. Keep the `Assets` folder next to it.
3. On **Monitor**, sit comfortably with your face and shoulders in view. Select **Capture baseline** and hold still for about four seconds.
4. Once you see a match score (for example, `100%` **On target**), press `Esc` to hide Poise in the system tray. Click the tray icon anytime to reopen it.

> **Note:** The [v1.0.0 release](https://github.com/Jaynik-S/Poise/releases/tag/v1.0.0) predates the current tray controls, keyboard shortcuts, adjustable cooldown, and sign-in option. [Build from source](#build-from-source) to run everything shown in the demo above.

## Using Poise

### Tune reminders

The match score reflects how closely you match your saved baseline. Raise **Alert below** to make Poise stricter, or raise **Wait before alerting** if brief movements trigger reminders too soon.

| Setting | Range | Default |
| --- | --- | --- |
| Alert below | 50–95% | 75% |
| Wait before alerting | 2–60 seconds | 8 seconds |
| Reminder cooldown | 1–15 minutes | 1 minute |

The **Monitor** countdown shows how long you have to return to your baseline before a reminder fires. **Cooldown** sets the minimum gap between reminders, and Poise waits for you to recover before alerting again—even after the cooldown elapses.

Desktop reminders are on by default and sound is off. Select **Test alert** to preview the notification. Automatic reminders pause when Windows reports `Busy`, `PresentationMode`, `RunningD3dFullScreen`, or `QuietTime`; during a call or screen share, use **Snooze** to guarantee silence.

### Work from the tray

Right-click the tray icon to switch desks, pause, resume, snooze, or quit.

- **Pause** releases the camera until you resume.
- **Snooze** releases the camera for 15 minutes, 30 minutes, or 1 hour. Live reminders also include a **Snooze 15m** button.
- **Start with Windows** (under **Alerts**, off by default) launches Poise directly into the tray with `--tray` at sign-in. If you move the portable folder, toggle the option off and back on from the new location.

| Shortcut (window focused) | Action |
| --- | --- |
| `1`, `2`, `3` | Switch to Monitor, Alerts, or Desks |
| `P` | Pause or resume monitoring |
| `Esc` | Hide the window in the tray |

### Switch desks or cameras

Create a desk under **Desks** for each camera angle or chair setup. Each desk stores its camera, numeric baseline, and alert thresholds independently. You can rename a desk even while its camera is disconnected; picking a different camera clears that desk’s saved baseline.

If a camera goes offline, reconnect it and select **Retry camera**. If tracking feels inconsistent, light your face from the front and recalibrate. Poise can track your head alone, though shoulder and torso cues depend on which landmarks remain visible during calibration and monitoring.

## Build from source

**Prerequisites:** Windows 11, PowerShell, the .NET 10 SDK, and NuGet access for the first restore. Both ONNX models are already included in `App/Assets/`.

Quit any running instance of Poise, then run:

```powershell
.\Build.ps1
```

The [build script](Build.ps1) restores locked dependencies, builds Release, runs core and WPF UI checks, and packages both architectures. Launch `dist\Poise.lnk` to run the native build, or grab portable ZIPs from `dist\`.

<details>
<summary>Build options and test flags</summary>

- Package a single architecture:
  ```powershell
  .\Build.ps1 -Runtimes win-x64
  .\Build.ps1 -Runtimes win-arm64
  ```
- Include live physical webcam tests in the verification pass:
  ```powershell
  .\Build.ps1 -CameraTests
  ```

</details>

## How it works

Every webcam frame travels through a small, local pipeline before it can trigger a reminder:

```mermaid
flowchart LR
    A[Webcam frame] --> B[FaceDetector<br/>YuNet 320x256]
    B --> C[PoseEstimator<br/>MoveNet 192x192]
    C --> D[Posture.Measure<br/>head-local geometry]
    D --> E{Calibrating?}
    E -- Yes --> F[Calibration<br/>median baseline]
    E -- No --> G[Posture.Compare<br/>jitter-adjusted score]
    G --> H[AlertMonitor<br/>smoothing, wait & cooldown]
    H --> I[Reminder / TrayIcons]
```

1. **Detection (`Core/FaceDetector.cs`, `Core/PoseEstimator.cs`)** — YuNet finds the strongest nearby face at 320×256. MoveNet SinglePose Lightning runs on a letterboxed 192×192 view of the full frame so aspect-ratio stretching never distorts measured angles. If MoveNet’s nose disagrees with YuNet, Poise falls back to head-only tracking.
2. **Measurement (`Core/Posture.cs`)** — Coordinates are normalized by frame height around the top center and projected onto head-attached axes so head roll does not masquerade as a nod. Only visible landmarks (head, shoulders, and torso) contribute.
3. **Calibration (`Core/Calibration.cs`)** — After a brief 1-second settle period, Poise takes the median of at least 10 stable samples spanning 2.4+ seconds (restarting if movement exceeds tolerance, expiring after 12 seconds).
4. **Scoring (`Core/Posture.cs`)** — Each metric subtracts a jitter allowance before scaling. The final score uses the strongest deviation plus `0.2×` the second strongest, so a missing optional landmark (like cropped shoulders) never dilutes or amplifies the score.
5. **Alerting (`Core/AlertMonitor.cs`, `App/UserNotificationState.cs`)** — Scores are smoothed with a 0.8-second exponential moving average. Camera stalls, looking away, and missing landmarks never advance the wait timer. Once alerted, Poise requires recovery (`threshold + 4` for 2 seconds) before it can alert again.
6. **App shell & storage (`App/App.xaml.cs`, `Core/Preferences.cs`)** — A named mutex (`Local\Poise.Posture`) and wait handle (`Local\Poise.Show`) keep Poise single-instance; launching it again restores the running window. Settings, camera IDs, and numeric baselines are written atomically to `%LOCALAPPDATA%\Poise\profiles.json` via a temp file rename.

<details>
<summary>Tech stack and key files</summary>

| Layer | Technology / Path | Purpose |
| --- | --- | --- |
| Core library | `Core/` (.NET 10, `Microsoft.ML.OnnxRuntime` 1.26.0) | Face/pose inference, posture math, calibration, alert state machine, profile storage |
| Desktop app | `App/` (WPF + WinForms `NotifyIcon`) | Monitor/Alerts/Desks window, tray menu, reminder popup, startup registration (`--tray`) |
| Verification | `Tests/` (Console + WPF UI checks) | Model inference check (`Tests/astronaut.png`), scoring/alert/profile unit checks, optional live camera checks |
| Packaging | `Build.ps1`, `Poise.slnx`, `Directory.Build.props` | Locked-mode restore, Release publish, self-contained `win-arm64` & `win-x64` ZIPs |

</details>

## Privacy and storage

Poise saves settings, camera identifiers, and numeric baselines in `%LOCALAPPDATA%\Poise\profiles.json`. It does not save, log, or upload webcam frames. To stop capture, pause monitoring or quit from the tray. Closing a calibrated window hides Poise to the tray and keeps monitoring active.

## Credits and licenses

See [App/Assets/Sources.txt](App/Assets/Sources.txt) for model provenance and SHA-256 checksums.

- Google MoveNet SinglePose Lightning (ONNX conversion by Xenova) — [Apache 2.0](App/Assets/MoveNet-LICENSE.txt)
- YuNet by Shiqi Yu — [MIT](App/Assets/YuNet-LICENSE.txt)
- ONNX Runtime — [MIT](App/Assets/ONNXRuntime-LICENSE.txt) and [third-party notices](App/Assets/ONNXRuntime-Notices.txt)
- NASA test portrait — [fixture attribution](Tests/NOTICE.txt)

These licenses cover the listed third-party components and test fixture. The repository has no separate license for Poise itself.
