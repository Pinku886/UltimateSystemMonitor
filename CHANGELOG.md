# Changelog

All notable changes to this project will be documented in this file.

## [1.4.0] - 2026-04-28

### Added
- **Smart Sleep Mode**: Implementation of power-saving logic that reduces system footprint when the display is off or the system is idle.
- **Taskbar Persistence**: Permanent fix for the overlay disappearing when the Windows Start menu is opened.
- **Hardened Services**: Complete audit and stability improvements for `TelemetryService` and `DataUsageService`.
- **Locale-Resilient Tasks**: Improved network blocker task registration to handle diverse system locales (e.g., Turkish 'i' issue).
- **Enhanced UI Lifecycle**: Better management of window styles (`WS_EX_APPWINDOW`, `WS_EX_TOOLWINDOW`) and shell integration.

### Updated
- Bumped project version to 1.4.0.
- Updated Inno Setup script with latest build path configurations.

## [1.3.2] - 2026-04-21

### Added
- Expanded Segoe MDL2 Assets icon library with over 50 new symbols.
- New specialized icon categories for Download, Upload, Daily Usage, RAM, and CPU metrics.

## [1.3.1] - 2026-04-19

### Added
- Created formal `CONTRIBUTING.md`, `CHANGELOG.md`, and `SECURITY.md` for GitHub readiness.
- Implemented GitHub Issue Templates (Bug Report, Feature Request) and Pull Request Template.

### Updated
- Synchronized all project version strings to `1.3.1`.
- Updated `LICENSE` copyright holder to Pinku Maharana.
- Refined `README.md` with better project structure and navigation badges.
- Improved Inno Setup configuration for more robust build packaging.

---

## [1.3.0] - 2026-04-19

### Added
- Individual icon selection system for all metrics.
- Pro icon set with high-DPI symbols.
- Confirmations for critical actions (purge history).

---

## [1.2.0] - 2026-04-18

### Added
- macOS-inspired "Glass" theme and professional presets.
- Redesigned "Compact" mode for minimal screen footprint.
- Vertical/Taskbar style layouts.

### Fixed
- Overlay clipping issues on multi-monitor setups.
