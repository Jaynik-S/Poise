<div align="center">
  <img src="App/Poise.ico" alt="Poise icon" width="64" height="64" />
  <h1>Poise</h1>
  <p><strong>Quiet alignment for long desk hours.</strong></p>
  <p>A local, privacy-first posture monitor for Windows 11 (ARM64 &amp; x64) — no account, installer, or internet connection required.</p>
  <p>
    <img src="https://img.shields.io/badge/Windows_11-ARM64_%7C_x64-3B6E5C?style=flat-square" alt="Windows 11 ARM64 and x64" />
    <img src="https://img.shields.io/badge/.NET_10-WPF-1D201F?style=flat-square" alt=".NET 10 WPF" />
    <img src="https://img.shields.io/badge/Inference-100%25_On--Device_ONNX-3B6E5C?style=flat-square" alt="100% On-Device ONNX" />
  </p>
</div>

---

## Overview

Poise watches for gradual posture drift during desk work using your existing webcam and nudges you back with calm, specific cues — without ever uploading video or interrupting your focus.

### Why Poise is different

- **100% on-device, zero video retention:** Runs YuNet and MoveNet locally through ONNX Runtime with telemetry disabled. Only compact numeric posture measurements are saved to disk — never webcam frames, recordings, or score logs.
- **Relative to *your* setup, not a rigid formula:** Calibrates against your own comfortable sitting posture over a ~4-second steady capture and supports independent **Desk profiles** for different cameras, chairs, or angles.
- **Calm, non-nagging alerts:** Smooths jitter, ignores brief reaches or looking away, waits through a configurable grace period, and limits reminders to at most once per minute via a 6-second floating card that never steals keyboard focus.
- **Designed to live in the tray:** Uses shared read-only camera access (so it coexists with video calls), software-only rendering (no persistent GPU surface), single-threaded inference, and adaptive frame rates that drop to ~1 fps when you step away.
- **Portable zero-install bundles:** Self-contained builds for **ARM64** and **x64** include .NET 10, ONNX Runtime, and both ONNX models. Extract and run `Poise.exe`.

---

## Visuals

> [!NOTE]
> Screenshots are not yet committed to the repository. Capture the views below and save them under `assets/`, then replace these placeholders with embedded images.
>
> You can generate fresh PNG renders of the live WPF flyout and reminder directly from the test harness:
> ```powershell
> dotnet run --project Tests -c Release -r win-arm64 -- --ui --screenshots
> ```
> *(Use `-r win-x64` on x64 machines.)* Output PNGs (`dashboard.png`, `alerts.png`, `desks.png`, `reminder.png`, `paused.png`) are written to `Tests/bin/Release/net10.0-windows10.0.22621.0/<rid>/`. Add `--camera` to also capture `profile.png`.

| Planned Asset | What to Capture |
| --- | --- |
| `assets/monitor.png` | **Monitor tab** — live mirrored camera preview with sage landmark overlay, coverage pill (`Head & shoulders`), similarity score, threshold meter, and `Recalibrate` / `Pause` actions. |
| `assets/alerts.png` | **Alerts tab** — `Alert below` and `Wait before alerting` sliders, `Desktop reminder` and `Notification sound` toggles, and `Test alert`. |
| `assets/desks.png` | **Desks tab** — desk profile list with active selection indicator, `+ New desk`, and `Edit`. |
| `assets/reminder.png` | **Floating reminder** — compact `Poise · Gentle check` toast showing a targeted posture cue (e.g., *"Lift your head a little."*). |

---

## Key Features & Use Cases

### Core Capabilities

- **Adaptive Multi-Feature Tracking:** Always measures eye height, apparent distance, head tilt (roll), and chin angle (pitch). Automatically incorporates head-to-shoulder gaps, shoulder tilt, torso lean, and torso height whenever those landmarks are reliable in both the baseline and current frame.
- **Live Landmark Preview:** Mirrored camera view with color-coded geometry overlays (sage when on target, warm amber when below target, mist while calibrating) plus a live coverage badge (`Head only`, `Head & one shoulder`, `Head & shoulders`, or `Head, shoulders & torso`).
- **Outlier-Resistant Calibration:** Waits 1 second to settle, collects at least 10 samples across 2.4+ seconds, takes per-feature medians, and requires ≥80% frame stability before saving. Canceled or expired captures keep your previous baseline intact.
- **Per-Desk Profiles:** Maintain separate profiles in the **Desks** tab for different cameras or desk positions — each with its own camera binding, baseline, sensitivity threshold, grace period, and alert preferences.
- **Power- and Privacy-Aware Camera Lifecycle:** Pausing releases the camera immediately. Locking Windows, suspending the PC, or hiding an uncalibrated window also stops capture until you return.
- **Targeted Posture Cues:** Reminders pinpoint the primary deviation (*"Lift your head a little."*, *"Ease back from the screen."*, *"Bring your head level."*, *"Return your chin to its usual angle."*, *"Relax your shoulders and sit tall."*, *"Level your shoulders."*, *"Center your upper body."*, *"Sit a little taller."*).

### When It Shines

- **Long focus blocks:** Catch slow neck droop and screen-creep during coding, reading, or writing without wearing a sensor.
- **Hybrid workspaces:** Switch cleanly between a laptop webcam, external monitor camera, or standing desk height via saved **Desks**.
- **Video-call heavy days:** Opens the camera in shared read-only mode so meetings work alongside it, or release the camera in one click with **Pause**.
- **Privacy-strict machines:** Run posture feedback with zero cloud accounts, network traffic, or stored media.

---

## Getting Started & Usage

### Prerequisites

- **Running a portable release:** Windows 11 (x64 or ARM64) and a webcam with desktop access enabled under **Settings → Privacy & security → Camera → Let desktop apps access your camera**.
- **Building from source:** PowerShell on Windows 11 with the **.NET 10 SDK** installed (or a workspace-local SDK at `.tools/dotnet/dotnet.exe`). NuGet access is required for the first restore; both ONNX models are already included in `App/Assets/`.

### Option 1: Download a Prebuilt Release (Recommended)

Download the latest portable ZIP from the [**GitHub Releases**](https://github.com/Jaynik-S/Poise/releases/latest) page:

| Architecture | Download | Best For |
| --- | --- | --- |
| **Windows x64** | [`Poise-win-x64.zip`](https://github.com/Jaynik-S/Poise/releases/latest/download/Poise-win-x64.zip) | Most Windows PCs (Intel / AMD) |
| **Windows ARM64** | [`Poise-win-arm64.zip`](https://github.com/Jaynik-S/Poise/releases/latest/download/Poise-win-arm64.zip) | Snapdragon / Copilot+ ARM64 PCs |

> Not sure which one you need? Open **Settings → System → About** and check **System type** (`x64-based processor` vs. `ARM-based processor`).

1. Extract the downloaded ZIP (keep the `Poise` folder and its `Assets` subfolder together).
2. Run **`Poise.exe`**.

### Option 2: Build & Verify from Source

```powershell
# Restore (locked mode), build Release, run core + UI checks, and package ARM64 & x64 ZIPs
.\Build.ps1

# Same as above, plus live physical webcam, reconnect, and hidden-process tests
.\Build.ps1 -CameraTests

# Optional: package a single architecture only
.\Build.ps1 -Runtimes win-x64
```

By default, `Build.ps1` produces:
- `dist/Poise-win-arm64.zip` and `dist/Poise-win-x64.zip` — portable self-contained archives
- `dist/win-arm64/Poise/Poise.exe` and `dist/win-x64/Poise/Poise.exe` — unpacked builds
- `dist/Poise.lnk` — local shortcut pointing to your machine's native build

> Quit any running instance of Poise before rebuilding.

### Quick Usage Guide

1. **Pick or create a desk profile:** Start with **My desk**, or open the **Desks** tab to add a profile with **+ New desk** or change the name/camera via **Edit**. *(Changing cameras clears that profile's saved baseline.)*
2. **Capture your baseline:** On the **Monitor** tab, sit in the position you want to return to with front lighting and your eyes and chin clearly visible (include both shoulders if possible). Click **Capture baseline** and hold still for ~4 seconds.
3. **Tune alerts:** On the **Alerts** tab, adjust:
   - **Alert below** (`50%–95%`, default `75%`) — higher values are stricter/more sensitive.
   - **Wait before alerting** (`2–60 sec`, default `8 sec`) — continuous drift required before a reminder fires.
   - **Desktop reminder** (default on) and **Notification sound** (default off, uses the Windows notification sound).
   - Click **Test alert** to preview your reminder.
4. **Hide to tray:** Click the hide button (`↓`), press `Esc`, or close the window. Poise keeps monitoring quietly in the background.

### Controls & Shortcuts

| Action | Control |
| --- | --- |
| Hide flyout to system tray | `Esc`, hide button (`↓`), minimize, or window close |
| Reposition flyout | Drag the top title bar |
| Reopen flyout | Left-click tray icon, or re-launch `Poise.exe` (single-instance) |
| Pause / Resume / Quit | Right-click tray icon (check Windows overflow menu if hidden) |
| Release camera immediately | **Pause** button on **Monitor** tab or tray menu |
| Recover offline camera | **Retry camera** button (also auto-retries every 15 seconds) |

### Reading the Score & Local Storage

- **Relative match only:** The `0–100%` score measures geometric similarity to your saved baseline — it is a personal alignment cue, not a clinical assessment.
- **Geometry tips:** Keep light in front of you, face the camera roughly head-on, and recalibrate after moving your camera or chair height.
- **Settings file:** Profiles, camera IDs, and numeric baselines are stored atomically in `%LOCALAPPDATA%\Poise\profiles.json` (automatically migrated from `%LOCALAPPDATA%\Plumb\profiles.json` if present). Corrupted settings files are preserved as `profiles.json.<timestamp>.bak`. Poise does not add itself to Windows startup.

---

## How It Works

### Processing Pipeline

```mermaid
flowchart LR
    Cam["Windows Camera (Shared Read-Only, <=480px BGRA)"] --> Face["YuNet ONNX (320x256 Face + 5 Keypoints)"]
    Face -->|Face found| Pose["MoveNet Lightning ONNX (192x192 Shoulders & Hips)"]
    Face -->|No face| Idle["Skip Pose & Slow Poll (~1 fps)"]
    Pose --> Geom["Posture Geometry (Head-Aligned & Optional Torso)"]
    Geom --> Score["Baseline Compare (Worst + 0.2x Second Drift)"]
    Score --> Alert["AlertMonitor (0.8s EMA, Grace, 60s Cooldown)"]
    Alert --> UI["WPF Flyout / Floating Reminder / Tray"]
```

1. **Shared Frame Capture (`Core/Camera.cs`, `App/CameraFeed.cs`):** A dedicated worker opens the selected color camera via WinRT `MediaCapture` in `SharedReadOnly` mode, scaling frames to at most 480 px on the long edge (`Bgra8`). A single frame buffer is reused and synchronized with the UI dispatcher to prevent backlog.
2. **Two-Stage Local Vision (`Core/FaceDetector.cs`, `Core/PoseEstimator.cs`):**
   - **YuNet** locates the primary nearby face (`confidence ≥ 0.75`) and its 5 facial landmarks (eyes, nose, mouth corners).
   - **MoveNet SinglePose Lightning** runs only when a valid face is detected, on a letterboxed `192×192` frame so aspect ratio never distorts angles, and verifies nose alignment before attaching shoulder and hip points.
   - Both sessions run with 1 thread (`ORT_SEQUENTIAL`) and ONNX telemetry disabled.
3. **Geometry & Scoring (`Core/Posture.cs`, `Core/Calibration.cs`):** Facial landmarks are projected onto head-aligned axes so head roll doesn't register as a nod. Comparing against a calibrated median baseline weights the strongest deviation plus `0.2×` the next strongest (`100 - 32 × (worst + 0.2 × second)`), so missing optional body landmarks never dilute or spike the score. Large head turns or extreme distance changes pause scoring instead of triggering false alerts.
4. **Debounced Alerting (`Core/AlertMonitor.cs`):** Scores pass through an exponential moving average (`τ = 0.8 s`). Brief detection gaps (`≤ 1.6 s`) freeze the grace countdown; longer gaps or looking away reset it. A continuing drift fires one reminder (60-second cooldown) and rearms only after recovering at least `4%` above threshold for 2 seconds — and never fires if the latest raw frame is already back on target.
5. **Adaptive Power Profile (`App/CameraFeed.cs`, `App/App.xaml.cs`):**
   - **Flyout visible:** ~6 fps (`155 ms` interval) with live landmark preview
   - **Hidden in tray (face tracked):** ~2 fps (`480 ms` interval), preview rendering skipped
   - **Hidden in tray (no face):** ~1 fps (`950 ms` interval), pose model skipped
   - **Rendering:** `RenderMode.SoftwareOnly` avoids keeping a persistent GPU surface for a tray utility.

### Architecture & Tech Stack

| Project / File | Responsibility |
| --- | --- |
| `App/` | Borderless dark-charcoal WPF tray flyout (`MainWindow`), mirrored landmark canvas (`Preview`), desk editor (`ProfileDialog`), non-activating toast (`Reminder`), tray menu, and lock/sleep lifecycle. |
| `Core/` | WinRT camera reader (`Camera`), YuNet + MoveNet ONNX inference (`FaceDetector`, `PoseEstimator`), posture math (`Posture`), median calibration (`Calibration`), alert state machine (`AlertMonitor`), and JSON profile store (`Preferences`). |
| `Tests/` | Self-contained executable verification suite (`Program.cs`, `UiChecks.cs`) covering ONNX inference, scoring, alert state transitions, atomic storage, WPF UI flows, and optional live webcam/resource checks. |
| `Build.ps1` | Locked-mode restore, Release build, automated verification, self-contained `win-arm64` & `win-x64` publish, notice bundling, shortcut creation, and ZIP packaging. |

**Tech stack:** C# / .NET 10 (`net10.0-windows10.0.22621.0`), WPF + WinForms `NotifyIcon`, Windows.Media.Capture (`MediaFrameReader`), `Microsoft.ML.OnnxRuntime` 1.26.0, YuNet ONNX, MoveNet SinglePose Lightning ONNX.

---

## Credits & Third-Party Licenses

Poise bundles unmodified local vision models and runtime components; full provenance and SHA-256 checksums are documented in [`App/Assets/Sources.txt`](App/Assets/Sources.txt).

- **MoveNet SinglePose Lightning** (Google; ONNX conversion by Xenova) — Apache License 2.0 ([`App/Assets/MoveNet-LICENSE.txt`](App/Assets/MoveNet-LICENSE.txt))
- **YuNet** (`face_detection_yunet_2026may.onnx`, Shiqi Yu / OpenCV Zoo) — MIT License ([`App/Assets/YuNet-LICENSE.txt`](App/Assets/YuNet-LICENSE.txt))
- **Microsoft.ML.OnnxRuntime 1.26.0** — MIT License ([`App/Assets/ONNXRuntime-LICENSE.txt`](App/Assets/ONNXRuntime-LICENSE.txt), [`App/Assets/ONNXRuntime-Notices.txt`](App/Assets/ONNXRuntime-Notices.txt))
- **Test fixture (`Tests/astronaut.png`)** — Public-domain NASA portrait of Eileen Collins via scikit-image v0.24.0; used only in `Tests/` and excluded from the packaged app ([`Tests/NOTICE.txt`](Tests/NOTICE.txt))
