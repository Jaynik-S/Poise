# Poise

Poise uses your webcam to notice when you drift from a comfortable desk posture and gives you a specific reminder, such as “Lift your head a little.”

![Poise Monitor showing an illustrated camera preview with eye and shoulder markers and a 100% baseline match](assets/monitor.png)

## Get started

You need Windows 11 and a webcam. In **Settings → Privacy & security → Camera**, allow desktop apps to access your camera.

1. Download the portable ZIP for [x64 (Intel or AMD)](https://github.com/Jaynik-S/Poise/releases/download/v1.0.0/Poise-win-x64.zip) or [ARM64 (Snapdragon)](https://github.com/Jaynik-S/Poise/releases/download/v1.0.0/Poise-win-arm64.zip).
2. Extract the whole ZIP and run `Poise.exe` from the extracted folder. Keep the `Assets` folder beside it.
3. On **Monitor**, sit comfortably with your face and shoulders in view. Select **Capture baseline** and hold still for about four seconds.
4. Once you see a match score, press `Esc` to keep monitoring in the system tray. Click the tray icon to reopen Poise.

The [v1.0.0 release](https://github.com/Jaynik-S/Poise/releases/tag/v1.0.0) predates the new tray controls, keyboard shortcuts, adjustable cooldown and sign-in option. [Build from source](#build-from-source) for the current version described below.

## Tune reminders

The score measures how closely you match your saved position. A higher **Alert below** threshold makes Poise more sensitive. If a quick reach for your coffee triggers a reminder, increase **Wait before alerting**.

![Alerts tab with threshold, wait time, reminder cooldown, desktop and sound options, and Start with Windows](assets/alerts.png)

| Setting | Range | Default |
| --- | --- | --- |
| Alert below | 50–95% | 75% |
| Wait before alerting | 2–60 seconds | 8 seconds |
| Reminder cooldown | 1–15 minutes | 1 minute |

The Monitor countdown shows how long you have to return to your baseline. Cooldown sets the minimum time between alerts. Poise waits for you to recover before it alerts again, even if the cooldown has elapsed.

Desktop reminders are on by default and sound is off. Use **Test alert** to preview the result. Poise skips automatic reminders when Windows reports a busy, presentation, Direct3D full-screen or quiet-time state. For a meeting or screen share, use **Snooze** to ensure silence.

## Work from the tray

Right-click the tray icon to switch desks, pause, resume, snooze or quit. **Pause** releases the camera until you resume. **Snooze** releases it for 15 minutes, 30 minutes or an hour. A live reminder also has a **Snooze 15m** button.

![Live reminder with a posture cue and a 15-minute snooze button](assets/reminder.png)

Under **Alerts**, enable **Start with Windows** to launch directly into the tray at sign-in. This is off by default. If you move the portable folder, turn the option off and back on from the new location.

| With the Poise window focused | Action |
| --- | --- |
| `1`, `2`, `3` | Open Monitor, Alerts or Desks |
| `P` | Pause or resume |
| `Esc` | Hide the window in the tray |

## Change desks or cameras

Create a desk for each camera angle or chair height. Each desk remembers its camera, baseline and alert settings. You can rename a desk while its camera is disconnected. Choosing a different camera clears that desk’s baseline.

If the camera is offline, reconnect it and select **Retry camera**. If tracking is inconsistent, light your face from the front and recalibrate. Poise can track your head alone, but shoulder and torso cues depend on which landmarks are visible during calibration and monitoring.

## Privacy and storage

YuNet and MoveNet run locally through ONNX Runtime. Poise saves settings, camera identifiers and numeric baselines in `%LOCALAPPDATA%\Poise\profiles.json`. It does not save or upload webcam frames. To stop capture, pause monitoring or quit from the tray. Closing a calibrated window keeps monitoring active.

## Build from source

Use PowerShell on Windows 11 with the .NET 10 SDK and NuGet access for the first restore. Both models are included. Quit any running copy of Poise, then run this from the repository root.

```powershell
.\Build.ps1
```

The [build script](Build.ps1) restores locked dependencies, builds Release, runs core and WPF UI checks, and packages both architectures. Open `dist\Poise.lnk` to run the native build or take the portable ZIPs from `dist\`.

Use `.\Build.ps1 -Runtimes win-x64` or `.\Build.ps1 -Runtimes win-arm64` to package one architecture. Add `-CameraTests` to exercise a physical webcam.

## Credits and licenses

See [model sources and checksums](App/Assets/Sources.txt) for provenance.

- Google MoveNet SinglePose Lightning, converted by Xenova — [Apache 2.0](App/Assets/MoveNet-LICENSE.txt)
- YuNet by Shiqi Yu — [MIT](App/Assets/YuNet-LICENSE.txt)
- ONNX Runtime — [MIT](App/Assets/ONNXRuntime-LICENSE.txt) and [third-party notices](App/Assets/ONNXRuntime-Notices.txt)
- NASA test portrait — [fixture attribution](Tests/NOTICE.txt)

These licenses cover the listed components. The repository has no separate license for Poise itself.
