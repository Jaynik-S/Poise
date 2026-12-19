# Poise

Quiet alignment for long desk hours. A local posture monitor for Windows 11 on ARM64. The portable build includes .NET, ONNX Runtime and both vision models. It runs without an account, installer or internet connection.

## First run

1. Extract the ZIP if needed. Open **Poise.exe** in the Poise folder. Keep the folder together.
2. Choose **My desk**, or use **New profile** for a different camera or desk angle. The pencil button edits the name and camera. Changing cameras clears that profile’s baseline.
3. Sit in the position you want to return to. Keep your eyes and chin in view. Select **Capture baseline** and hold still for about four seconds. The ring shows capture progress, then the match score. A failed or canceled capture preserves the previous baseline.
4. Pick desktop notifications, the Windows notification sound, or both. **Test alert** previews your choices. A higher **Alert below** value is more sensitive. The defaults are 75% and eight seconds.
5. Hide or close the flyout to keep monitoring. Left-click the Poise icon in the system tray to reopen it. Right-click to pause, resume or quit. Windows may put the icon in the overflow menu. Opening the executable again restores the existing window.

**Pause** releases the camera. Locking Windows or suspending the computer also stops capture. Closing the window before calibration stops the camera until you reopen the flyout. Poise remembers the pause setting and selected profile. It does not add itself to Windows startup.

## How to read the score

The percentage measures similarity to your saved posture. A match near 100% means the measured features are close to the baseline. This is a relative cue, with no clinical interpretation.

- Poise checks eye height, apparent distance, head tilt and chin angle. It adds head-to-shoulder gaps, shoulder angle and torso measurements when those points are reliable in both the baseline and current frame. The preview shows current coverage.
- A moving chair or camera changes the geometry. Recalibrate after moving the camera. For repeat setups, keep one profile per position.
- The app expects one main person with a visible face. A strict side view, poor lighting, a covered face or several people can make tracking unreliable. Keep light in front of you. Include both shoulders when possible. It does not identify individuals.
- Scores are smoothed. Brief detection gaps freeze the timer. A longer absence or a large change in viewing direction resets it. A continuing episode produces one reminder, with a minimum minute between reminders. The notification appears for six seconds without taking keyboard focus.
- If the camera is unavailable, check **Settings → Privacy & security → Camera → Let desktop apps access your camera**. Reconnect the selected device, then choose **Retry camera**. Poise also retries automatically. The sound follows the Windows sound scheme and output volume.

## Local data and processing

Settings, the selected camera ID and numeric calibration measurements are stored in `%LOCALAPPDATA%\Poise\profiles.json` (migrated automatically from `%LOCALAPPDATA%\Plumb\profiles.json` if present). There are no saved webcam frames, recordings or score logs. An unreadable settings file is preserved with a dated backup. Quit the app before moving the settings file.

The camera is opened for shared color video only. A worker reads the newest frame at up to 480 pixels on the long edge. YuNet locates a face and MoveNet estimates upper-body points associated with that face. Both run locally with one inference thread. The app disables ONNX Runtime telemetry. It skips pose inference when no face is present and skips preview rendering while hidden. The dashboard samples up to about six times per second. Tray mode samples about twice per second, slowing to about once per second when no face is detected.

Model sources, checksums and notices are in `Assets` in the portable folder and `App/Assets` in the repository. The public NASA portrait in the test project is excluded from the application.

## Build and verify from source

Use PowerShell on Windows ARM64 with the .NET 10 SDK. The script also recognizes a workspace-local SDK in `.tools/dotnet`. The first build needs NuGet access. All model files are already present.

```powershell
.\Build.ps1
.\Build.ps1 -CameraTests
```

The default build runs model, scoring, storage, timing and WPF checks using a public test image and temporary settings. The second command additionally opens the physical webcam, tests reconnect and measures the hidden test process. The camera probe reports whether it observed a stable pose. A person need not be present for the camera transport checks. Both commands produce `dist/Poise/Poise.exe`, a local shortcut, and `dist/Poise-win-arm64.zip`. Quit any running copy before rebuilding. Keep the output folder dedicated to the application because the ZIP includes its contents.

The WPF dashboard, tray, session lifecycle and alerts live in `App`. The capture and ONNX inference code, geometry, robust calibration, alert state and profile store live in `Core`. The executable test harness is in `Tests`.
