using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using UltimateSystemMonitor.Helpers;
using UltimateSystemMonitor.Services;
using UltimateSystemMonitor.ViewModels;
using UltimateSystemMonitor.Models;

namespace UltimateSystemMonitor.Views
{
    public class OverlayWindow : IDisposable
    {
        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        private readonly WndProcDelegate _wndProc = null!;
        private IntPtr _hWnd;
        private IntPtr _hIcon;

        private readonly MainViewModel _viewModel = null!;
        private readonly ConfigService _config = null!;
        private readonly TelemetryService _telemetry = null!;
        private readonly DataUsageService _dataUsage = null!;
        private readonly System.Threading.Timer _zOrderTimer = null!;
        private readonly Microsoft.UI.Dispatching.DispatcherQueue _dispatcher = null!;

        private bool _isHovered = false;
        private bool _trackingMouse = false;
        private DateTime? _fullscreenSince = null; // debounce: only hide after consistently fullscreen for 800ms
        private DateTime? _taskbarRetractedSince = null; // debounce: handle transient taskbar layout changes
        private bool? _lastVisibilityState = null;
        private readonly object _renderLock = new object();
        private readonly Action<SystemMetrics>? _onMetricsUpdated;
        private readonly System.ComponentModel.PropertyChangedEventHandler? _onConfigPropertyChanged;
        private uint _currentDpi = 96;
        private float _dpiScale = 1.0f;
        
        // GDI+ Cache
        private readonly System.Collections.Generic.Dictionary<(string family, float size, FontStyle style), Font> _fontCache = new();
        private readonly System.Collections.Generic.Dictionary<(string text, string family, float size, FontStyle style), float> _measureCache = new();
        private Brush? _cachedBgBrush;
        private Brush? _cachedAccentBrush;
        private Brush? _cachedIconBrush;
        private Pen? _cachedHoverPen;
        private Brush? _cachedHoverBrush;
        private Bitmap? _offscreenBitmap;
        private Graphics? _offscreenGraphics;
        private float[]? _cachedColWidths;
        private float _cachedBaseContentWidth;
        private float _lastNormalWidth = 0;
        private uint _lastRenderedDpi = 0;
        private double _lastRenderedScale = 0;

        // Win32 Constants
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const uint WS_POPUP = 0x80000000;

        private const int WM_NCHITTEST = 0x0084;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_COMMAND = 0x0111;
        private const int HTCAPTION = 2;
        private const int HTCLIENT = 1;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONDBLCLK = 0x0203;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_MOUSELEAVE = 0x02A3;

        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const int WM_WINDOWPOSCHANGED = 0x0047;
        private const int WM_EXITSIZEMOVE = 0x0232;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private const int WM_DPICHANGED = 0x02E0;
        private const int WM_SETTINGCHANGE = 0x001A;
        private const uint TME_LEAVE = 0x00000002;
        public const int WM_SETICON = 0x0080;
        public const int ICON_BIG = 1;
        public const int ICON_SMALL = 0;

        public const int WM_SHOW_SETTINGS = 0x8001; // WM_APP + 1

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        public OverlayWindow(MainViewModel viewModel, ConfigService config, TelemetryService telemetry, DataUsageService dataUsage)
        {
            try
            {
                _viewModel = viewModel;
                _config = config;
                _telemetry = telemetry;
                _dataUsage = dataUsage;

                // Capture the WinUI dispatcher NOW while we are on the UI thread.
                // WndProc runs on a separate Win32 thread where GetForCurrentThread() returns null.
                _dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()!
                              ?? Microsoft.UI.Dispatching.DispatcherQueueController.CreateOnCurrentThread().DispatcherQueue;

                _wndProc = WndProc;

                WNDCLASSEX wc = new WNDCLASSEX();
                wc.cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEX));
                wc.style = 0x0008; // CS_DBLCLKS — required to receive WM_LBUTTONDBLCLK
                wc.lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc);
                wc.hInstance = GetModuleHandle(null);
                wc.lpszClassName = "UltimateOverlayWndClass_Main";
                wc.hCursor = LoadCursor(IntPtr.Zero, 32512); // IDC_ARROW

                // Use the reliable HICON method from icon.png for the Win32 class
                try
                {
                    string iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Icons", "icon.png");
                    if (System.IO.File.Exists(iconPath))
                    {
                        using (var bmp = new System.Drawing.Bitmap(iconPath))
                        {
                            _hIcon = bmp.GetHicon();
                        }
                    }
                }
                catch { }

                wc.hIcon = _hIcon;
                wc.hIconSm = _hIcon;

                ushort regResult = RegisterClassEx(ref wc);

                // We must NOT destroy hIcon here if we want the class to use it, 
                // but for WS_SETICON later we might need to be careful.
                // However, the class registration usually takes ownership or copies.
                // For safety in this specific app's lifecycle, we'll keep it until the window is destroyed.

                int x = (int)_config.Config.X;
                int y = (int)_config.Config.Y;
                if (x < -10000 || x > 10000 || y < -10000 || y > 10000)
                {
                    x = 100; y = 100;
                }

                IntPtr taskbarHwnd = Win32Helper.FindWindow("Shell_TrayWnd", null!);
                _hWnd = CreateWindowEx(
                    0x00080000 | 0x00000008 | 0x00000080, // WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW
                    "UltimateOverlayWndClass_Main",
                    "Ultimate System Monitor Overlay",
                    0x80000000, // WS_POPUP
                    (int)_config.Config.X, (int)_config.Config.Y, 1000, 60,
                    IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);

                if (_hWnd != IntPtr.Zero)
                {
                    // Reinforce icons for the specific window handle
                    if (_hIcon != IntPtr.Zero)
                    {
                        SendMessage(_hWnd, WM_SETICON, (IntPtr)ICON_BIG, _hIcon);
                        SendMessage(_hWnd, WM_SETICON, (IntPtr)ICON_SMALL, _hIcon);
                    }
                    
                    // In Windows 11, parenting a layered window to Shell_TrayWnd causes the Desktop Window Manager (DWM)
                    // and XAML islands to occasionally clip or hide the overlay when the taskbar is clicked.
                    // We rely on WS_EX_TOPMOST and a periodic Z-order check instead.
                }
                else
                {
                    int err = Marshal.GetLastWin32Error();
                    UltimateSystemMonitor.Helpers.Logger.Log($"OverlayWindow ERROR: CreateWindowEx failed. Error code: {err}");
                }

                // Context set

                
                // Initialize DPI
                _currentDpi = GetDpiForWindow(_hWnd);
                if (_currentDpi == 0) _currentDpi = 96;
                _dpiScale = _currentDpi / 96.0f;
                // We explicitly do NOT parent the overlay to the taskbar (GWL_HWNDPARENT) anymore.
                // In Windows 11, parenting a layered window to Shell_TrayWnd causes the Desktop Window Manager (DWM)
                // and XAML islands to occasionally clip or hide the overlay when the taskbar is clicked.
                
                ShowWindow(_hWnd, 5); // SW_SHOW
                
                // Set initial Y to taskbar center if it's reasonably close
                AlignToTaskbarCenter();
                UpdateCachedColors();
                UpdateLayer();

                _onMetricsUpdated = (m) =>
                {
                    _dispatcher.TryEnqueue(() => 
                    {
                        // Check for significant differences to avoid redundant GDI+ re-draws
                        bool hasDataLimitWarning = m.IsDataLimitReached;
                        
                        // Compare strings for differences to avoid redraw if rounding didn't change display
                        bool dataChanged = hasDataLimitWarning || 
                                          m.CpuUsage != _viewModel.Metrics.CpuUsage || 
                                          m.RamPercent != _viewModel.Metrics.RamPercent ||
                                          m.GpuUsage != _viewModel.Metrics.GpuUsage ||
                                          m.NetUpText != _viewModel.Metrics.NetUpText ||
                                          m.NetDownText != _viewModel.Metrics.NetDownText ||
                                          m.DiskUsage != _viewModel.Metrics.DiskUsage ||
                                          m.DiskSpaceText != _viewModel.Metrics.DiskSpaceText ||
                                          m.GpuTemperature != _viewModel.Metrics.GpuTemperature;
 
                        _viewModel.Metrics = m;
                        if (dataChanged)
                        {
                            UpdateLayer();
                        }
                    });
                };
                _telemetry.MetricsUpdated += _onMetricsUpdated;

                // Enforce TopMost Z-order against Win11 taskbar
                // Fast fallback timer (500ms) to ensure we pop back over the taskbar if clicked
                _zOrderTimer = new System.Threading.Timer(EnforceZOrder, null, 0, 500);

                _onConfigPropertyChanged = (s, e) =>
                {
                    _dispatcher.TryEnqueue(() => {
                        if (e.PropertyName == null ||
                            e.PropertyName == nameof(_config.Config.AccentColorHex) || 
                            e.PropertyName == nameof(_config.Config.IconColorHex) || 
                            e.PropertyName == nameof(_config.Config.BackgroundColorHex) ||
                            e.PropertyName == nameof(_config.Config.FontFamily) ||
                            e.PropertyName == nameof(_config.Config.WidthOffset) ||
                            e.PropertyName == nameof(_config.Config.ItemSpacing) ||
                            e.PropertyName == nameof(_config.Config.ColumnSpacing) ||
                            e.PropertyName == nameof(_config.Config.IconStyle) ||
                            e.PropertyName == nameof(_config.Config.DisplayStyle) ||
                            e.PropertyName.StartsWith("Custom"))
                        {
                            ClearCaches();
                            UpdateCachedColors();
                        }
                        
                        if (e.PropertyName == null ||
                            e.PropertyName == nameof(_config.Config.ShowOverlay) || 
                            e.PropertyName == nameof(_config.Config.HideOnFullscreen) || 
                            e.PropertyName == nameof(_config.Config.StickToTaskbar) || 
                            e.PropertyName == nameof(_config.Config.ShowBackground))
                        {
                            UpdateVisibility();
                        }

                        UpdateLayer(); // Always exactly once at the end
                    });
                };
                _config.Config.PropertyChanged += _onConfigPropertyChanged;

                // Initial visibility
                if (!_config.Config.ShowOverlay) ShowWindow(_hWnd, 0);
            }
            catch (Exception ex)
            {
                UltimateSystemMonitor.Helpers.Logger.Log("OverlayWindow ERROR in constructor", ex);
            }
        }

        private void EnforceZOrder(object? state)
        {
            _dispatcher.TryEnqueue(() => 
            {
                if (_hWnd == IntPtr.Zero) return;
                bool shouldShow = ShouldShowOverlay();
                bool isSettingsOpen = App.SettingsWindow != null;
                
                // Toggle Telemetry Pause based on visibility
                // We only pause if BOTH the overlay is hidden AND settings is closed.
                _telemetry.IsPaused = !shouldShow && !isSettingsOpen;

                // Adjust timer interval based on visibility to save CPU
                // 500ms when visible, 5000ms when hidden
                int newInterval = shouldShow ? 500 : 5000;
                _zOrderTimer.Change(newInterval, newInterval);

                // Only update visibility if the state actually changed to avoid flicker
                if (_lastVisibilityState != shouldShow)
                {
                    UpdateVisibility();
                }

                if (shouldShow)
                {
                    // SWP_NOACTIVATE (0x0010) is CRITICAL to prevent stealing focus.
                    // We only call SetWindowPos if we are not already at the top to minimize DWM churn.
                    SetWindowPos(_hWnd, (IntPtr)(-1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0010 | 0x0040); // HWND_TOPMOST | SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW
                }
            });
        }

        private void UpdateVisibility()
        {
            bool shouldShow = ShouldShowOverlay();
            if (_lastVisibilityState == shouldShow) return;
            
            _lastVisibilityState = shouldShow;
            ShowWindow(_hWnd, shouldShow ? 5 : 0); // SW_SHOW : SW_HIDE
        }

        /// <summary>
        /// Single source of truth: returns true when the overlay should be visible.
        /// Mirrors Windows taskbar behaviour exactly:
        ///   • Auto-hide taskbar retracted (≤4 px strip) → overlay hidden
        ///   • Fullscreen app on the SAME monitor as the taskbar → hidden (800 ms debounce)
        ///   • Fullscreen app on a DIFFERENT monitor → overlay stays visible
        ///   • Task View / any other case where taskbar is shown → overlay visible
        /// </summary>
        private bool ShouldShowOverlay()
        {
            if (!_config.Config.ShowOverlay) return false;

            IntPtr taskbarHwnd = Win32Helper.FindWindow("Shell_TrayWnd", null!);
            if (taskbarHwnd == IntPtr.Zero) return true; // Can't find taskbar — stay visible

            // ── Auto-hide / Retraction check ─────────────────────────────────────────────
            // When auto-hide is active and the taskbar has retracted it collapses to a
            // 1–4px edge strip. Height (or width) ≤ 4px = retracted. 
            // We use an 800ms debounce here because Windows often reports a 0-size 
            // rectangle momentarily during app launch transients, which causes flicker.
            if (Win32Helper.GetWindowRect(taskbarHwnd, out Win32Helper.RECT tbRect))
            {
                int h = tbRect.Bottom - tbRect.Top;
                int w = tbRect.Right  - tbRect.Left;
                
                // If the rectangle is 0,0,0,0 it's almost certainly a transient state
                bool isRetracted = (h > 0 && w > 0) && (h <= 4 || w <= 4);
                
                if (isRetracted)
                {
                    if (_taskbarRetractedSince == null) _taskbarRetractedSince = DateTime.UtcNow;
                    if ((DateTime.UtcNow - _taskbarRetractedSince.Value).TotalMilliseconds < 800)
                    {
                        // Stay visible during the debounce period
                        return _lastVisibilityState ?? true;
                    }
                    return false;
                }
                else
                {
                    _taskbarRetractedSince = null;
                }
            }

            // ── Fullscreen check ────────────────────────────────────────────────────────
            if (_config.Config.HideOnFullscreen)
            {
                IntPtr taskbarMonitor = MonitorFromWindow(taskbarHwnd, 2); // MONITOR_DEFAULTTONEAREST
                bool isFullscreen = IsFullscreenOnTaskbarMonitor(taskbarMonitor);
                if (isFullscreen)
                {
                    if (_fullscreenSince == null) _fullscreenSince = DateTime.UtcNow;
                    // 800ms debounce — prevents flicker during app launch transients
                    if ((DateTime.UtcNow - _fullscreenSince.Value).TotalMilliseconds < 800)
                    {
                        return _lastVisibilityState ?? true;
                    }
                    return false;
                }
                else
                {
                    _fullscreenSince = null;
                }
            }

            return true;
        }

        /// <summary>
        /// Returns true ONLY when the foreground window is fullscreen on
        /// <paramref name="taskbarMonitor"/>. A fullscreen app on a DIFFERENT monitor
        /// does not trigger this — matching real Windows taskbar behaviour.
        /// </summary>
        private bool IsFullscreenOnTaskbarMonitor(IntPtr taskbarMonitor)
        {
            IntPtr fgWindow = GetForegroundWindow();
            if (fgWindow == IntPtr.Zero || fgWindow == _hWnd) return false;

            System.Text.StringBuilder sb = new System.Text.StringBuilder(256);
            Win32Helper.GetClassName(fgWindow, sb, sb.Capacity);
            string className = sb.ToString();

            // Never hide for the shell, desktop, and transparent Windows 11 hit-testing/search overlays
            if (className == "Shell_TrayWnd" || 
                className == "Shell_SecondaryTrayWnd" || 
                className == "WorkerW" || 
                className == "Progman" || 
                className == "Windows.UI.Core.CoreWindow" || 
                className == "SearchHost.Window" ||
                className == "XamlExplorerHostIslandWindow" ||
                className == "StartMenuExperienceHost" ||
                className == "Windows.Internal.Shell.Experience.TextInput.InputApp.View" ||
                className == "ControlCenterWindow" ||
                className == "FlyoutWindow")
            {
                return false;
            }

            if (fgWindow == Win32Helper.GetDesktopWindow()) return false;

            // Only counts if the fullscreen window is on the SAME monitor as the taskbar
            IntPtr fgMonitor = MonitorFromWindow(fgWindow, 2);
            if (fgMonitor != taskbarMonitor) return false;

            // Verify the window actually covers the entire monitor rectangle
            if (Win32Helper.GetWindowRect(fgWindow, out Win32Helper.RECT rect))
            {
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO));
                if (GetMonitorInfo(taskbarMonitor, ref mi))
                {
                    return rect.Left   <= mi.rcMonitor.Left   &&
                           rect.Top    <= mi.rcMonitor.Top    &&
                           rect.Right  >= mi.rcMonitor.Right  &&
                           rect.Bottom >= mi.rcMonitor.Bottom;
                }
            }
            return false;
        }

        private void AlignToTaskbarCenter()
        {
            if (!_config.Config.StickToTaskbar) 
            {
                // In free-floating mode, just ensure current position is applied
                SetWindowPos(_hWnd, IntPtr.Zero, (int)_config.Config.X, (int)_config.Config.Y, 0, 0, 0x0001 | 0x0004 | 0x0010); // SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
                return;
            }

            IntPtr taskbarHwnd = Win32Helper.FindWindow("Shell_TrayWnd", null!);
            if (taskbarHwnd != IntPtr.Zero && Win32Helper.GetWindowRect(taskbarHwnd, out Win32Helper.RECT tbRect))
            {
                int tbHeight = tbRect.Bottom - tbRect.Top;
                // Use the actual DPI-scaled overlay height, not a hardcoded constant
                int overlayHeight = (int)(32 * _dpiScale * (float)_config.Config.ScaleFactor);
                int centerY = tbRect.Top + (tbHeight - overlayHeight) / 2;
                
                SetWindowPos(_hWnd, IntPtr.Zero, (int)_config.Config.X, centerY, 0, 0, 0x0001 | 0x0004 | 0x0010); // SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
                _config.Config.Y = centerY;
                _config.SaveConfig();
            }
        }

        private bool _flashState = true;

        private void UpdateLayer()
        {
            lock (_renderLock)
            {
                bool isIcon = _config.Config.DisplayStyle == "Icon";
                bool isCompact = _config.Config.DisplayStyle == "Compact";
                
                var allRows = new System.Collections.Generic.List<string>();

                if (_viewModel.Metrics.IsDataLimitReached)
                {
                    // Only show warning when limit is reached
                    if (_flashState)
                    {
                        allRows.Add("!! DATA LIMIT REACHED");
                    }
                    else
                    {
                        // Add a blank placeholder to maintain layout stability if needed, 
                        // or just an empty list for a full toggle effect.
                        allRows.Add("!! "); 
                    }
                    
                    // Toggle flash state for next update
                    _flashState = !_flashState;
                }
                else
                {
                    _flashState = true; // Reset flash state

                    // Network UP
                    if (_config.Config.ShowNetUp) {
                        string icon = _config.Config.CustomNetUpIcon ?? IconService.GetIcon("NetUp", _config.Config.IconStyle);
                        string prefix = isIcon ? $"{icon} " : (isCompact ? "U: " : "UP: "); 
                        allRows.Add(prefix + _viewModel.Metrics.NetUpText);
                    }
                    // Network DOWN
                    if (_config.Config.ShowNetDown) {
                        string icon = _config.Config.CustomNetDownIcon ?? IconService.GetIcon("NetDown", _config.Config.IconStyle);
                        string prefix = isIcon ? $"{icon} " : (isCompact ? "D: " : "DN: "); 
                        allRows.Add(prefix + _viewModel.Metrics.NetDownText);
                    }

                    // CPU
                    if (_config.Config.ShowCpu) {
                        string icon = _config.Config.CustomCpuIcon ?? IconService.GetIcon("CPU", _config.Config.IconStyle);
                        string prefix = isIcon ? $"{icon} " : (isCompact ? "C: " : "CPU: ");
                        allRows.Add(prefix + _viewModel.CpuText);
                    }

                    // RAM
                    if (_config.Config.ShowRam) {
                        string icon = _config.Config.CustomRamIcon ?? IconService.GetIcon("RAM", _config.Config.IconStyle);
                        string prefix = isIcon ? $"{icon} " : (isCompact ? "R: " : "RAM: ");
                        allRows.Add(prefix + _viewModel.RamPercentText);
                    }

                    // GPU
                    if (_config.Config.ShowGpu) {
                        string icon = _config.Config.CustomGpuIcon ?? IconService.GetIcon("GPU", _config.Config.IconStyle);
                        string prefix = isIcon ? $"{icon} " : (isCompact ? "G: " : "GPU: ");
                        allRows.Add(prefix + _viewModel.GpuText);
                    }

                    // Temp
                    if (_config.Config.ShowTemp) {
                        string icon = _config.Config.CustomTempIcon ?? IconService.GetIcon("Temp", _config.Config.IconStyle);
                        string prefix = isIcon ? $"{icon} " : (isCompact ? "T: " : "TMP: ");
                        allRows.Add(prefix + _viewModel.GpuTempText);
                    }
                    
                    // Disk Space & Usage
                    if (_config.Config.ShowDisk)
                    {
                        string iconS = _config.Config.CustomDiskIcon ?? IconService.GetIcon("Disk", _config.Config.IconStyle);
                        string tPrefix = isIcon ? $"{iconS} " : (isCompact ? "S: " : "DSK: ");
                        allRows.Add(tPrefix + _viewModel.Metrics.DiskSpaceText);
                        
                        string iconIO = _config.Config.CustomDiskIOIcon ?? IconService.GetIcon("DiskIO", _config.Config.IconStyle);
                        string bPrefix = isIcon ? $"{iconIO} " : (isCompact ? "IO: " : "I/O: ");
                        allRows.Add(bPrefix + $"{_viewModel.Metrics.DiskUsage:F0}%");
                    }
                    
                    // Daily Data
                    if (_config.Config.ShowDailyData)
                    {
                        string icon = _config.Config.CustomDailyIcon ?? IconService.GetIcon("Daily", _config.Config.IconStyle);
                        string prefix = isIcon ? $"{icon} " : (isCompact ? "A: " : "DAY: ");
                        allRows.Add(prefix + _viewModel.Metrics.DailyNetTotalText);
                    }
                }

                var columns = new System.Collections.Generic.List<(string Top, string Bottom)>();
                // Column Builder: Groups metrics into pairs vertically (standard taskbar behavior)
                for (int i = 0; i < allRows.Count; i += 2)
                {
                    string t = allRows[i];
                    string b = (i + 1 < allRows.Count) ? allRows[i + 1] : "";
                    columns.Add((t, b));
                }

                // Ensure we have a graphics object for measurement
                if (_offscreenGraphics == null)
                {
                    _offscreenBitmap ??= new Bitmap(1, 1);
                    _offscreenGraphics = Graphics.FromImage(_offscreenBitmap);
                    _offscreenGraphics.SmoothingMode = SmoothingMode.AntiAlias;
                    _offscreenGraphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                }

                string fontName = _config.Config.FontFamily;
                if (string.IsNullOrEmpty(fontName) || fontName == "Default") fontName = SystemFonts.CaptionFont?.Name ?? "Segoe UI";
                
                // Apply DPI scaling AND user scale factor to font sizes
                float effectiveScale = _dpiScale * (float)_config.Config.ScaleFactor;
                float baseFontSize = 8.5f * effectiveScale;
                float iconFontSize = 7.5f * effectiveScale;

                FontStyle textStyle = _config.Config.IsTextBold ? FontStyle.Bold : FontStyle.Regular;
                FontStyle iconStyle = _config.Config.IsIconBold ? FontStyle.Bold : FontStyle.Regular;

                Font textFont = GetCachedFont(fontName, baseFontSize, textStyle);
                Font iconFontMeasure = GetCachedFont("Segoe MDL2 Assets", iconFontSize, iconStyle);

                // Calculate individual widths for each column based on content type
                float internalPadding = (float)_config.Config.ItemSpacing * effectiveScale; 
                float columnGap = (float)_config.Config.ColumnSpacing * effectiveScale;
                float minLabelWidth = (isIcon ? 14 : 28) * effectiveScale; 
                
                // Layout Caching logic
                bool layoutDirty = _cachedColWidths == null || 
                                   _cachedColWidths.Length != columns.Count ||
                                   _lastRenderedDpi != _currentDpi ||
                                   Math.Abs(_lastRenderedScale - _config.Config.ScaleFactor) > 0.001;

                if (layoutDirty)
                {
                    _cachedColWidths = new float[columns.Count];
                    for (int i = 0; i < columns.Count; i++)
                    {
                        var col = columns[i];
                        float labelWidth;
                        if (isIcon)
                        {
                            // Measure using the MDL2 reference glyph so icon columns size correctly
                            labelWidth = Math.Max(minLabelWidth, GetCachedMeasure("\uE9D8", iconFontMeasure));
                        }
                        else if (isCompact)
                        {
                            string sampleLabel = "C: ";
                            string primary = !string.IsNullOrEmpty(col.Top) ? col.Top : col.Bottom;
                            int colonIdx = primary.IndexOf(':');
                            if (colonIdx > 0) sampleLabel = primary.Substring(0, colonIdx + 1);
     
                            labelWidth = Math.Max(12 * effectiveScale, GetCachedMeasure(sampleLabel.TrimEnd(), textFont));
                        }
                        else
                        {
                            string sampleLabel = "CPU: ";
                            string primary = !string.IsNullOrEmpty(col.Top) ? col.Top : col.Bottom;
                            int colonIdx = primary.IndexOf(':');
                            if (colonIdx > 0) sampleLabel = primary.Substring(0, colonIdx + 1);
     
                            labelWidth = Math.Max(minLabelWidth, GetCachedMeasure(sampleLabel.TrimEnd(), textFont));
                        }
     
                        // Reference strings for maximum possible widths for calculation
                        string maxValStr = "100%";
                        if (isCompact)
                        {
                             if (col.Top.Contains("/") || col.Bottom.Contains("/")) maxValStr = "1024.0 MB/S";
                             else if (col.Top.Contains("°C") || col.Bottom.Contains("°C")) maxValStr = "100.0°C";
                        }
                        else
                        {
                             if (col.Top.Contains("MB/S") || col.Bottom.Contains("MB/S")) maxValStr = "1024.00 MB/S"; 
                             else if (col.Top.Contains("°C") || col.Bottom.Contains("°C")) maxValStr = "100.0°C";
                        }
                        
                        float valueWidth = GetCachedMeasure(maxValStr, textFont);
                        _cachedColWidths[i] = labelWidth + internalPadding + (valueWidth * 1.02f);
                        
                        if (i < columns.Count - 1) _cachedColWidths[i] += columnGap;
                    }

                    float cWidth = 10 * effectiveScale; // Starting padding
                    foreach (var cw in _cachedColWidths) cWidth += cw;
                    _cachedBaseContentWidth = cWidth;
                    
                    _lastRenderedDpi = _currentDpi;
                    _lastRenderedScale = _config.Config.ScaleFactor;
                }

                // If data limit is reached, we override the layout measurement for the warning message
                if (_viewModel.Metrics.IsDataLimitReached)
                {
                    string msg = allRows[0].Substring(2).Trim();
                    float msgW = _offscreenGraphics!.MeasureString(msg, textFont, PointF.Empty, StringFormat.GenericTypographic).Width;
                    _cachedColWidths = new float[] { msgW + (8 * effectiveScale) };
                    _cachedBaseContentWidth = _cachedColWidths[0] + (10 * effectiveScale);
                }

                int height = (int)(32 * effectiveScale);
                _baseContentWidth = _cachedBaseContentWidth; 
                float totalWidth = _cachedBaseContentWidth + (float)_config.Config.WidthOffset * effectiveScale;

                // Caching and using 'Normal' width to provide a consistent 'given width' for the warning to fit into
                if (!_viewModel.Metrics.IsDataLimitReached)
                {
                    _lastNormalWidth = totalWidth;
                }
                else if (_lastNormalWidth > 0)
                {
                    totalWidth = _lastNormalWidth;
                }

                int width = (int)Math.Max(20, totalWidth);

                // Re-create offscreen buffer if size changed
                if (_offscreenBitmap == null || _offscreenBitmap.Width != width || _offscreenBitmap.Height != height)
                {
                    _offscreenGraphics?.Dispose();
                    _offscreenBitmap?.Dispose();
                    _offscreenBitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    _offscreenBitmap.SetResolution(96, 96); // Always 96 DPI — we handle DPI scaling manually via effectiveScale.
                                                            // Without this, GDI+ may inherit screen DPI and double-scale fonts on high-DPI systems.
                    _offscreenGraphics = Graphics.FromImage(_offscreenBitmap);
                    _offscreenGraphics.SmoothingMode = SmoothingMode.AntiAlias;
                    _offscreenGraphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                }

                _offscreenGraphics.Clear(Color.FromArgb(1, 0, 0, 0));

                if (_config.Config.ShowBackground && _cachedBgBrush != null)
                {
                    // Larger radius for macOS Glass
                    int r = (_config.Config.Theme?.Contains("macOS") == true) ? (int)(16 * effectiveScale) : (int)(12 * effectiveScale); 
                    using (GraphicsPath bgPath = new GraphicsPath())
                    {
                        bgPath.AddArc(0, 0, r, r, 180, 90);
                        bgPath.AddArc(width - r, 0, r, r, 270, 90);
                        bgPath.AddArc(width - r, height - r, r, r, 0, 90);
                        bgPath.AddArc(0, height - r, r, r, 90, 90);
                        bgPath.CloseFigure();
                        _offscreenGraphics.FillPath(_cachedBgBrush, bgPath);
                    }
                }

                if (_isHovered && _cachedHoverBrush != null && _cachedHoverPen != null)
                {
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        int d = (_config.Config.Theme?.Contains("macOS") == true) ? (int)(16 * _dpiScale) : (int)(12 * _dpiScale);
                        Rectangle r = new Rectangle(0, 0, width - 1, height - 1);
                        path.AddArc(r.X, r.Y, d, d, 180, 90);
                        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                        path.CloseFigure();
                        _offscreenGraphics.FillPath(_cachedHoverBrush, path);
                        _offscreenGraphics.DrawPath(_cachedHoverPen, path);
                    }
                }

                Brush valueBrush = _cachedAccentBrush ?? Brushes.White;
                Brush iconBrush = _cachedIconBrush ?? Brushes.Aqua;

                string iconFontFamily = (_config.Config.IconStyle == "Compact Text") ? fontName : "Segoe MDL2 Assets";
                Font iconFont = GetCachedFont(iconFontFamily, iconFontSize, iconStyle);

                float yTop = 0 * effectiveScale; 
                float yBot = 15 * effectiveScale; 
                float currentX = 5 * effectiveScale;
                
                for (int i = 0; i < columns.Count; i++)
                {
                    var col = columns[i];

                    if (!string.IsNullOrEmpty(col.Top) && !string.IsNullOrEmpty(col.Bottom))
                    {
                        float labelW = GetLabelWidth(col.Top, isIcon, isCompact, iconFont, textFont, minLabelWidth, effectiveScale);
                        RenderMetric(_offscreenGraphics, col.Top, currentX, yTop, isIcon, iconFont, textFont, iconBrush, valueBrush, labelW, width - (10 * effectiveScale));
                        
                        labelW = GetLabelWidth(col.Bottom, isIcon, isCompact, iconFont, textFont, minLabelWidth, effectiveScale);
                        RenderMetric(_offscreenGraphics, col.Bottom, currentX, yBot, isIcon, iconFont, textFont, iconBrush, valueBrush, labelW, width - (10 * effectiveScale));
                    }
                    else if (!string.IsNullOrEmpty(col.Top))
                    {
                        // Center vertically if only one item in column
                        float yCenter = (height - textFont.Height) / 2f - (1f * _dpiScale); 
                        float labelW = GetLabelWidth(col.Top, isIcon, isCompact, iconFont, textFont, minLabelWidth, effectiveScale);
                        RenderMetric(_offscreenGraphics, col.Top, currentX, yCenter, isIcon, iconFont, textFont, iconBrush, valueBrush, labelW, width - (10 * effectiveScale));
                    }
                    
                    currentX += _cachedColWidths[i];
                }

                SetBitmap(_offscreenBitmap);
            }
        }

        private float GetLabelWidth(string raw, bool isIcon, bool isCompact, Font iconFont, Font textFont, float minW, float effectiveScale)
        {
            if (isIcon) 
            {
                if (!string.IsNullOrEmpty(raw))
                {
                    // For icons, measure the actual first character (which is the glyph)
                    // instead of a hardcoded reference icon. Icons like arrows can be wider.
                    return Math.Max(minW, GetCachedMeasure(raw.Substring(0, 1), iconFont));
                }
                return Math.Max(minW, GetCachedMeasure("\uE9D8", iconFont));
            }
            if (isCompact) 
            {
                int cIdx = raw.IndexOf(':');
                if (cIdx > 0) return Math.Max(12 * effectiveScale, GetCachedMeasure(raw.Substring(0, cIdx + 1).TrimEnd(), textFont));
                return 0;
            }
            int colonIdx = raw.IndexOf(':');
            if (colonIdx > 0) return Math.Max(minW, GetCachedMeasure(raw.Substring(0, colonIdx + 1).TrimEnd(), textFont));
            return 0;
        }

        private void RenderMetric(Graphics g, string raw, float x, float y, bool isIcon, Font iconFont, Font textFont, Brush iconBrush, Brush valueBrush, float forcedLabelWidth, float maxWidth)
        {
            float effectiveScale = _dpiScale * (float)_config.Config.ScaleFactor;
            StringFormat sf = StringFormat.GenericTypographic;
            
            if (raw.StartsWith("!!"))
            {
                string msg = raw.Substring(2).Trim();
                float msgW = g.MeasureString(msg, textFont, PointF.Empty, sf).Width;
                
                // Automatic Resizing: Scale text down if it exceeds the available width of the UI
                float scale = 1.0f;
                if (msgW > maxWidth && maxWidth > 0)
                {
                    scale = maxWidth / msgW;
                }

                var state = g.Save();
                // If we are scaling, we often want to center it in the provided width
                float drawX = x + 2;
                if (scale < 1.0f && maxWidth > 0)
                {
                    drawX = (maxWidth - (msgW * scale)) / 2f + (5 * effectiveScale);
                }
                
                g.TranslateTransform(drawX, y);
                if (scale < 1.0f) g.ScaleTransform(scale, 1.0f);

                // Draw black background box
                using (Brush blackBrush = new SolidBrush(Color.Black))
                {
                    g.FillRectangle(blackBrush, 0, 0, msgW + 4, 14 * effectiveScale);
                }
                
                // Draw red text
                using (Brush redBrush = new SolidBrush(Color.Red))
                {
                    g.DrawString(msg, textFont, redBrush, new PointF(2, 0), sf);
                }
                
                g.Restore(state);
                return;
            }

            if (isIcon && raw.Length > 1)
            {
                // Icon mode: first char is a Segoe MDL2 Assets glyph rendered with iconFont.
                string icon = raw.Substring(0, 1);
                string val = raw.Substring(1).Trim();

                g.DrawString(icon, iconFont, iconBrush, new PointF(x, y + (2.5f * _dpiScale)), sf);
                g.DrawString(val, textFont, valueBrush, new PointF(x + forcedLabelWidth + ((float)_config.Config.ItemSpacing * effectiveScale), y), sf);
            }
            else
            {
                int colonIdx = raw.IndexOf(':');
                if (colonIdx > 0)
                {
                    string label = raw.Substring(0, colonIdx + 1);
                    string val = raw.Substring(colonIdx + 1).Trim();
                    
                    g.DrawString(label, textFont, iconBrush, new PointF(x, y), sf);
                    g.DrawString(val, textFont, valueBrush, new PointF(x + forcedLabelWidth + ((float)_config.Config.ItemSpacing * effectiveScale), y), sf);
                }
                else
                {
                    g.DrawString(raw, textFont, valueBrush, new PointF(x, y), sf);
                }
            }
        }

        private Color HexToColor(string hex)
        {
            try
            {
                hex = hex.Replace("#", "");
                if (hex.Length == 8)
                {
                    int a = int.Parse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber);
                    int r = int.Parse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber);
                    int g = int.Parse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber);
                    int b = int.Parse(hex.Substring(6, 2), System.Globalization.NumberStyles.HexNumber);
                    return Color.FromArgb(a, r, g, b);
                }
                if (hex.Length == 6)
                {
                    int r = int.Parse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber);
                    int g = int.Parse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber);
                    int b = int.Parse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber);
                    return Color.FromArgb(255, r, g, b);
                }
            }
            catch { }
            return Color.White;
        }

        private Font GetCachedFont(string family, float size, FontStyle style)
        {
            var key = (family, size, style);
            if (!_fontCache.TryGetValue(key, out var font))
            {
                try
                {
                    font = new Font(family, size, style);
                }
                catch
                {
                    // Fallback to a safe system font if the user provided an invalid family name
                    font = new Font(SystemFonts.CaptionFont?.Name ?? "Segoe UI", size, style);
                }
                _fontCache[key] = font;
            }
            return font;
        }

        private void UpdateCachedColors()
        {
            _cachedBgBrush?.Dispose();
            _cachedAccentBrush?.Dispose();
            _cachedIconBrush?.Dispose();
            _cachedHoverPen?.Dispose();
            _cachedHoverBrush?.Dispose();

            _cachedBgBrush = new SolidBrush(HexToColor(_config.Config.BackgroundColorHex ?? "#B4141414"));
            _cachedAccentBrush = new SolidBrush(HexToColor(_config.Config.AccentColorHex ?? "#FFFFFF"));
            _cachedIconBrush = new SolidBrush(HexToColor(_config.Config.IconColorHex ?? "#00CCFF"));
            _cachedHoverPen = new Pen(Color.FromArgb(20, 255, 255, 255));
            _cachedHoverBrush = new SolidBrush(Color.FromArgb(25, 255, 255, 255));
        }

        private DateTime _lastCacheClear = DateTime.Now;

        private float GetCachedMeasure(string text, Font font)
        {
            if (_offscreenGraphics == null) return 0;

            // Prevent indefinite growth of measurement cache by clearing it periodically
            if ((DateTime.Now - _lastCacheClear).TotalMinutes > 5)
            {
                _measureCache.Clear();
                _lastCacheClear = DateTime.Now;
            }

            var key = (text, font.Name, font.Size, font.Style);
            if (!_measureCache.TryGetValue(key, out var width))
            {
                width = _offscreenGraphics.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width;
                _measureCache[key] = width;
            }
            return width;
        }

        private void ClearCaches()
        {
            foreach (var font in _fontCache.Values) font.Dispose();
            _fontCache.Clear();
            _measureCache.Clear();
            _cachedColWidths = null;
        }

        public void ShowSettings()
        {
            _dispatcher.TryEnqueue(() => App.OpenSettings(_viewModel, _config, _dataUsage));
        }

        public void Dispose()
        {
            try
            {
                _telemetry.MetricsUpdated -= _onMetricsUpdated;
                _config.Config.PropertyChanged -= _onConfigPropertyChanged;
                _zOrderTimer?.Dispose();

                // Unsubscribe from dispatcher queue events if any (none currently but good practice)

                lock (_fontCache) { ClearCaches(); }
                
                _offscreenGraphics?.Dispose();
                _offscreenGraphics = null;
                _offscreenBitmap?.Dispose();
                _offscreenBitmap = null;

                _cachedBgBrush?.Dispose(); _cachedBgBrush = null;
                _cachedAccentBrush?.Dispose(); _cachedAccentBrush = null;
                _cachedIconBrush?.Dispose(); _cachedIconBrush = null;
                _cachedHoverPen?.Dispose(); _cachedHoverPen = null;
                _cachedHoverBrush?.Dispose(); _cachedHoverBrush = null;
                
                _baseContentWidth = 0;
                
                if (_hWnd != IntPtr.Zero)
                {
                    DestroyWindow(_hWnd);
                    _hWnd = IntPtr.Zero;
                }

                if (_hIcon != IntPtr.Zero)
                {
                    DestroyIcon(_hIcon);
                    _hIcon = IntPtr.Zero;
                }
            }
            catch (Exception ex)
            {
                UltimateSystemMonitor.Helpers.Logger.Log("OverlayWindow: Error during Dispose", ex);
            }
        }

        private float _baseContentWidth = 0;

        private void SetBitmap(Bitmap bitmap)
        {
            if (_hWnd == IntPtr.Zero) return;
            IntPtr windowDC = GetWindowDC(_hWnd);
            if (windowDC == IntPtr.Zero) return;
            IntPtr memDC = CreateCompatibleDC(windowDC);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;

            try
            {
                hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDC, hBitmap);

                SIZE size = new SIZE { cx = bitmap.Width, cy = bitmap.Height };
                POINT pointSource = new POINT { x = 0, y = 0 };
                // Use the live window rect for position — config values can be stale after a DPI change
                POINT topPos;
                if (Win32Helper.GetWindowRect(_hWnd, out Win32Helper.RECT wRect))
                    topPos = new POINT { x = wRect.Left, y = wRect.Top };
                else
                    topPos = new POINT { x = (int)_config.Config.X, y = (int)_config.Config.Y };
                
                BLENDFUNCTION blend = new BLENDFUNCTION();
                blend.BlendOp = 0; // AC_SRC_OVER
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1; // AC_SRC_ALPHA

                bool result = UpdateLayeredWindow(_hWnd, windowDC, ref topPos, ref size, memDC, ref pointSource, 0, ref blend, 2); // ULW_ALPHA
                if (!result)
                {
                    int err = Marshal.GetLastWin32Error();
                    // Layer update complete

                }
            }
            catch (Exception ex)
            {
                UltimateSystemMonitor.Helpers.Logger.Log("OverlayWindow ERROR in SetBitmap", ex);
            }
            finally
            {
                if (hBitmap != IntPtr.Zero)
                {
                    SelectObject(memDC, oldBitmap);
                    DeleteObject(hBitmap);
                }
                DeleteDC(memDC);
                ReleaseDC(_hWnd, windowDC);
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out Win32Helper.RECT lpRect);

        private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == 0x0084) // WM_NCHITTEST
            {
                if (_config.Config.LockPosition) return (IntPtr)1; // HTCLIENT

                // Only return HTCAPTION so user can drag, but no longer return HTLEFT/HTRIGHT to disable edge resizing.
                return (IntPtr)2; // HTCAPTION
            }
            if (msg == WM_WINDOWPOSCHANGING)
            {
                WINDOWPOS pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                
                // Allow resizing only if NOT locked
                if ((pos.flags & 0x0001) == 0 && !_config.Config.LockPosition) // !SWP_NOSIZE
                {
                    float effectiveScale = _dpiScale * (float)_config.Config.ScaleFactor;
                    
                    // Height is ALWAYS fixed by content scaling, only width is user-adjustable via Offset
                    int fixedHeight = (int)(32 * effectiveScale);
                    pos.cy = fixedHeight;

                    // Update WidthOffset config based on new width
                    if (_baseContentWidth > 0)
                    {
                        double newOffset = (pos.cx - _baseContentWidth) / effectiveScale;
                        // Clamp to reasonable values
                        if (newOffset < -50) newOffset = -50;
                        if (newOffset > 1000) newOffset = 1000;

                        if (Math.Abs(_config.Config.WidthOffset - newOffset) > 0.5)
                        {
                            _config.Config.WidthOffset = newOffset;
                        }
                    }

                    Marshal.StructureToPtr(pos, lParam, false);
                }

                if (_config.Config.StickToTaskbar)
                {
                    IntPtr taskbarHwnd = Win32Helper.FindWindow("Shell_TrayWnd", "");
                    if (taskbarHwnd != IntPtr.Zero && Win32Helper.GetWindowRect(taskbarHwnd, out Win32Helper.RECT tbRect))
                    {
                        int tbHeight = tbRect.Bottom - tbRect.Top;
                        int overlayHeight = (int)(32 * _dpiScale * (float)_config.Config.ScaleFactor);
                        int centerY = tbRect.Top + (tbHeight - overlayHeight) / 2;
                        pos.y = centerY;
                        Marshal.StructureToPtr(pos, lParam, false);
                    }
                }
                return IntPtr.Zero;
            }
            if (msg == WM_WINDOWPOSCHANGED)
            {
                // We no longer re-assert TopMost status immediately in response to Z-order changes.
                // Doing so during Shell transitions (like clicking Start) can cause the Taskbar 
                // to refresh our grouping icon repeatedly, leading to 2-3s disappearances.
                // The _zOrderTimer (500ms) is sufficient for maintaining the overlay's position.
                return IntPtr.Zero;
            }
            if (msg == WM_EXITSIZEMOVE)
            {
                // Final resting place after user drag
                if (Win32Helper.GetWindowRect(hWnd, out Win32Helper.RECT rect))
                {
                    _config.Config.X = rect.Left;
                    _config.Config.Y = rect.Top;
                    _config.SaveConfig();
                }
            }
            if (msg == WM_SHOW_SETTINGS)
            {
                ShowSettings();
                return IntPtr.Zero;
            }
            if (msg == WM_DPICHANGED)
            {
                _currentDpi = (uint)(wParam.ToInt32() & 0xFFFF);
                _dpiScale = _currentDpi / 96.0f;
                ClearCaches();
                AlignToTaskbarCenter();
                UpdateLayer();
                return IntPtr.Zero;
            }
            if (msg == WM_DISPLAYCHANGE || msg == WM_SETTINGCHANGE)
            {
                AlignToTaskbarCenter();
                UpdateLayer();
                return IntPtr.Zero;
            }
            if (msg == WM_MOUSEMOVE)
            {
                if (!_trackingMouse)
                {
                    TRACKMOUSEEVENT tme = new TRACKMOUSEEVENT();
                    tme.cbSize = (uint)Marshal.SizeOf(typeof(TRACKMOUSEEVENT));
                    tme.dwFlags = TME_LEAVE;
                    tme.hwndTrack = hWnd;
                    tme.dwHoverTime = 0;
                    TrackMouseEvent(ref tme);
                    _trackingMouse = true;
                    _isHovered = true;
                    UpdateLayer();
                }
            }
            if (msg == WM_MOUSELEAVE)
            {
                _trackingMouse = false;
                _isHovered = false;
                UpdateLayer();
            }
            if (msg == WM_LBUTTONDBLCLK)
            {
                // Double-click opens Settings
                ShowSettings();
                return IntPtr.Zero;
            }
            if (msg == WM_LBUTTONDOWN)
            {
                // If we are on an edge (calculated by NCHITTEST which runs before LBUTTONDOWN),
                // DefWindowProc will handle it as HTLEFT/HTRIGHT.
                // We only need to override for the HTCAPTION area if we want to drag it.
                // But since we return HTCAPTION in NCHITTEST, Windows handles dragging automatically.
                // The only reason to keep this is if we want to force HTCAPTION even when NCHITTEST
                // was something else, or for secondary click logic.
                
                // If LockPosition is ON, we don't allow NCHITTEST to return HTCAPTION/HTLEFT/HTRIGHT,
                // so we don't reach here for dragging.
                return IntPtr.Zero;
            }
            if (msg == WM_RBUTTONUP || msg == 0x00A5) // WM_RBUTTONUP or WM_NCRBUTTONUP
            {
                if (Win32Helper.GetCursorPos(out Win32Helper.POINT pt))
                {
                    // Enable dark mode for Win32 menus via undocumented uxtheme ordinals
                    SetPreferredAppMode(2); // PreferredAppMode::ForceDark
                    AllowDarkModeForWindow(hWnd, true);
                    FlushMenuThemes();                    IntPtr hMenu = CreatePopupMenu();
                    AppendMenu(hMenu, 0x0000, 1001, "Settings");
                    AppendMenu(hMenu, 0x0000, 1002, "Task Manager");
                    AppendMenu(hMenu, 0x0800, 0, null); // Separator
                    
                    uint lockFlags = _config.Config.LockPosition ? 0x0008U : 0x0000U;
                    uint snapFlags = _config.Config.StickToTaskbar ? 0x0008U : 0x0000U;
                    AppendMenu(hMenu, lockFlags | 0x0000U, 1006, "Lock Position");
                    AppendMenu(hMenu, snapFlags | 0x0000U, 1007, "Snap to Taskbar");
                    
                    AppendMenu(hMenu, 0x0800, 0, null); // Separator
                    AppendMenu(hMenu, 0x0000, 1003, "About");
                    AppendMenu(hMenu, 0x0800, 0, null); // Separator
                    AppendMenu(hMenu, 0x0000, 1004, "Exit");

                    SetForegroundWindow(hWnd);

                    // Anchor menu 4px above the taskbar top edge
                    int menuY = pt.Y;
                    IntPtr taskbarHwnd = Win32Helper.FindWindow("Shell_TrayWnd", "");
                    if (taskbarHwnd != IntPtr.Zero && Win32Helper.GetWindowRect(taskbarHwnd, out Win32Helper.RECT tbRect))
                    {
                        menuY = tbRect.Top - 4;
                    }

                    int chosen = TrackPopupMenuEx(hMenu, 0x0020 | 0x0002 | 0x0100, pt.X, menuY, hWnd, IntPtr.Zero);
                    DestroyMenu(hMenu);

                    if (chosen == 1001) // Settings
                    {
                        _dispatcher.TryEnqueue(() => App.OpenSettings(_viewModel, _config, _dataUsage));
                    }
                    else if (chosen == 1006) // Toggle Lock
                    {
                        _config.Config.LockPosition = !_config.Config.LockPosition;
                        _config.SaveConfig();
                    }
                    else if (chosen == 1007) // Toggle Snap
                    {
                        _config.Config.StickToTaskbar = !_config.Config.StickToTaskbar;
                        _config.SaveConfig();
                    }
                    else if (chosen == 1002) // Task Manager
                    {
                        Win32Helper.ShellExecute("taskmgr");
                    }
                    else if (chosen == 1003) // About
                    {
                        _dispatcher.TryEnqueue(() =>
                        {
                            App.OpenSettings(_viewModel, _config, _dataUsage);
                            App.SettingsWindow?.SelectSection("About");
                        });
                    }
                    else if (chosen == 1004) // Exit
                    {
                        _dispatcher.TryEnqueue(() => Microsoft.UI.Xaml.Application.Current.Exit());
                    }
                }
                return IntPtr.Zero;
            }

            return DefWindowProc(hWnd, msg, wParam, lParam);
        }



        // --- P/Invokes ---
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX
        {
            public uint cbSize;
            public uint style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string lpszMenuName;
            public string lpszClassName;
            public IntPtr hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr LoadImage(IntPtr hinst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern ushort RegisterClassEx(ref WNDCLASSEX pcWndClassEx);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWindowEx(int dwExStyle, string lpClassName, string lpWindowName, uint dwStyle, int x, int y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        static extern IntPtr DefWindowProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetModuleHandle(string? lpModuleName);

        [DllImport("user32.dll")]
        static extern IntPtr LoadCursor(IntPtr hInstance, int lpCursorName);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")]
        static extern IntPtr GetWindowDC(IntPtr hWnd);



        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern bool DestroyWindow(IntPtr hWnd);

        [StructLayout(LayoutKind.Sequential)]
        struct TRACKMOUSEEVENT
        {
            public uint cbSize;
            public uint dwFlags;
            public IntPtr hwndTrack;
            public uint dwHoverTime;
        }

        [DllImport("user32.dll")]
        static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT lpEventTrack);

        // Win32 menu P/Invokes
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool AppendMenu(IntPtr hMenu, uint uFlags, uint uIDNewItem, string? lpNewItem);

        [DllImport("user32.dll")]
        static extern int TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hWnd, IntPtr lptpm);

        [DllImport("user32.dll")]
        static extern bool DestroyMenu(IntPtr hMenu);

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);

        // Dark mode uxtheme ordinals (Windows 1903+)
        [DllImport("uxtheme.dll", EntryPoint = "#133")]
        static extern bool AllowDarkModeForWindow(IntPtr hWnd, bool allow);

        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        static extern int SetPreferredAppMode(int mode);

        [DllImport("uxtheme.dll", EntryPoint = "#136")]
        static extern void FlushMenuThemes();

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public uint cbSize;
            public Win32Helper.RECT rcMonitor;
            public Win32Helper.RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("shcore.dll")]
        static extern int GetProcessDpiAwareness(IntPtr hprocess, out int awareness);
    }
}
