# Ultimate System Monitor

<div align="center">

<img src="Assets/Icons/icon.png" width="100" height="100" alt="Ultimate System Monitor" />

**The ultimate high-precision, low-latency system monitor for Windows.**  
Built with C#, WinUI 3, and raw Win32 power  

[Download v1.4.0](https://github.com/PinkuMaharana/ultimate-system-monitor/releases/latest) | [User Guide](GUIDE.md) | [Report Bug](https://github.com/PinkuMaharana/ultimate-system-monitor/issues)

[![GitHub release](https://img.shields.io/github/v/release/PinkuMaharana/ultimate-system-monitor?style=flat-square)](https://github.com/PinkuMaharana/ultimate-system-monitor/releases)
[![Build Status](https://github.com/PinkuMaharana/ultimate-system-monitor/actions/workflows/check-build.yml/badge.svg)](https://github.com/PinkuMaharana/ultimate-system-monitor/actions/workflows/check-build.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg?style=flat-square)](LICENSE)
[![.NET 8](https://img.shields.io/badge/.NET-8.0-blueviolet?style=flat-square)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)

</div>

---

## ✨ Why Ultimate System Monitor?

Ultimate System Monitor is a professional hardware monitoring tool designed for **Windows power users** who need accurate, real-time metrics without the bloat of Electron or the overhead of high-level monitoring tools.

### 📊 Core Features
- **🚀 Zero Dependencies** — Built with .NET and WinUI 3 bundled inside. No runtime download required!
- **⚡ Ultra-Low Overhead** — Uses low-level Win32 APIs and GDI+ for near-zero CPU usage.
- **🖥️ Taskbar Integration** — Sits directly inside your taskbar. Always visible, never in your way.
- **🏠 Modern Dashboard** — A streamlined WinUI 3 control center for all your hardware settings.
- **🎨 Pixel-Perfect Design** — Glassmorphism, Mica effects, and fully customizable themes.
- **🛡️ High-DPI Ready** — Precision rendering that looks sharp on 4K and Ultrawide displays.
- **⚙️ Power-User Settings** — Customize sensors (CPU, GPU, Network, Disk), colors, and smart startup behavior.
- **🛑 Silent Data Limit** — Automatically block internet access when your data cap is reached. Uses high-privilege scheduled tasks for a seamless, UAC-free experience after setup.
- **📊 Detailed Data Tracking** — Separate Download and Upload tracking for daily and monthly statistics.

---

## ✨ v1.4.0 Highlights
- **🌙 Smart Sleep Engine**: Intelligent power-saving mode reduces background telemetry overhead when the system is idle or the display is off.
- **📌 Taskbar Persistence**: Advanced window style enforcement ensures the overlay never disappears when the Start menu or Task View is active.
- **🛡️ Hardened Stability**: Comprehensive audit of thread-safety and resource management in core telemetry services.
- **🌍 Locale Resilience**: Task registration now works seamlessly across all Windows system locales and languages.
- **🎨 Pro Icon Library**: Integrated over 50 new Segoe MDL2 Assets icons for precision metric customization.
- **🚀 Optimized Rendering**: Intelligent re-draw skipping avoids GDI+ overhead when system metrics are idle.
- **🛡️ Multi-Task blocker**: Multi-task verification for network blocker ensures reliable internet control.
- **🔒 Confirmed Actions**: Added safety dialogues for critical operations like purging network history.

## 🔒 Privacy & Security

Ultimate System Monitor is built for users who value their privacy. 
- **Local Execution**: All hardware monitoring is done via local system APIs.
- **Silent Elevation**: Uses standard Windows Task Scheduler to perform administrative actions (internet blocking) without manual intervention.
- **Zero Network Activity**: The app does not connect to the internet (except when you manually click GitHub/Update links).
- **Offline Persistence**: Your data usage history is stored locally in a single JSON file on your machine.


## 📸 Screenshots

### 🛠️ Hardware Monitoring Dashboard
![Settings Dashboard](Assets/Preview/1.PNG)

### 📊 Transparent Overlays
![Overlay Comparison](Assets/Preview/2.PNG)

---

## 📂 Repository Structure

| Path | Purpose |
|---|---|
| **`Core/`** | Core service logic and hardware telemetry engine. |
| **`Views/`** | WinUI 3 XAML windows and overlay definitions. |
| **`Services/`** | Background monitoring and data persistence services. |
| **`Assets/`** | Application icons, graphics, and theme resources. |
| **`Setup/`** | Installer configuration (`.iss`) and application manifests. |
| **`build.ps1`** | Automated standalone build script. |

---

## 📥 Installation

### 1. Download the Installer
Head over to the [**Releases**](https://github.com/PinkuMaharana/ultimate-system-monitor/releases) page and download:
- **`Ultimate_System_Monitor_Setup.exe`**: Professional Installer (Recommended).

### 2. Run & Enjoy
Just run the installer and follow the prompts. On the first launch, the app will request administrator privileges **once** to set up silent network blocking. Thereafter, it runs as a standard user.

---

## 🧰 The Tech Stack

| Layer | Technology |
|---|---|
| **Language** | C# |
| **Framework** | WinUI 3 (Windows App SDK) |
| **Runtime** | .NET 8.0 |
| **Graphics** | Win32 GDI+ (BitBlt, AlphaBlend) |
| **Persistence** | JSON (`ConfigService`) |

---

## ❤️ Credits & Support

| Platform | Link |
|---|---|
| **Developer** | Pinku Maharana |
| **Version** | 1.4.0 |

Built with ❤️ by **Pinku Maharana**.
