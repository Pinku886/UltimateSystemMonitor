using Microsoft.UI.Xaml;
using UltimateSystemMonitor.ViewModels;
using UltimateSystemMonitor.Services;
using UltimateSystemMonitor.Helpers;
using Microsoft.UI.Xaml.Controls;
using System;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using System.Linq;
using System.Drawing;
using System.IO;
using Microsoft.UI.Xaml.Media;
using System.Collections.Generic;

namespace UltimateSystemMonitor.Views
{
    public sealed partial class SettingsWindow : Window
    {
        private MainViewModel _viewModel;
        private ConfigService _config;
        private DataUsageService _dataUsage;
        private DispatcherTimer? _uiTimer;
        private bool _suppressEvents = true;

        public SettingsWindow(MainViewModel viewModel, ConfigService config, DataUsageService dataUsage)
        {
            _viewModel = viewModel;
            _config = config;
            _dataUsage = dataUsage;
            _config.SilentMode = true; // CRITICAL: Stop auto-saves during UI sync
            _suppressEvents = true;

            try 
            {
                this.InitializeComponent();
                this.ExtendsContentIntoTitleBar = true;
                
                // Configure Title Bar for WinUI 3
                if (Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
                {
                    var titleBar = this.AppWindow.TitleBar;
                    titleBar.ExtendsContentIntoTitleBar = true;
                    titleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
                    titleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
                    titleBar.ButtonHoverBackgroundColor = Microsoft.UI.ColorHelper.FromArgb(20, 255, 255, 255);
                    titleBar.ButtonPressedBackgroundColor = Microsoft.UI.ColorHelper.FromArgb(40, 255, 255, 255);
                    this.SetTitleBar(AppTitleBar);
                }

                if (this.Content is FrameworkElement fe)
                {
                    fe.DataContext = _viewModel;
                }

                // Set taskbar icon
                string iconPng = Path.Combine(AppContext.BaseDirectory, "Assets", "Icons", "icon.png");
                string iconIco = Path.Combine(AppContext.BaseDirectory, "Assets", "Icons", "icon.ico");
                
                IntPtr hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                Win32Helper.SetAppIcon(hWnd, iconPng);
                if (File.Exists(iconIco)) try { this.AppWindow.SetIcon(iconIco); } catch { }

                PopulateGpuList();
                PopulateDiskList();
                PopulateNetworkList();
                EnsureValidSelections();
                this.Activated += SettingsWindow_Activated;
                this.Activated += SettingsWindow_StateChanged;
                this.AppWindow.Closing += AppWindow_Closing;

                _uiTimer = new DispatcherTimer();
                _uiTimer.Interval = TimeSpan.FromSeconds(1);
                _uiTimer.Tick += (s, e) => UpdateRealtimeUI();
                _uiTimer.Start();
            }
            catch (Exception ex)
            {
                UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: CRITICAL error in constructor", ex);
            }
        }

        private void PopulateNetworkList()
        {
            try
            {
                var adapters = TelemetryService.GetAvailableNetworkAdapters();
                foreach (var adapter in adapters)
                {
                    NetAdapterCombo.Items.Add(new ComboBoxItem { Content = adapter });
                }
            }
            catch (Exception ex) { UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: Failed to populate network adapters", ex); }
        }

        private void SetFixedSize(int width, int height)
        {
            var appWindow = this.AppWindow;
            if (appWindow != null)
            {
                appWindow.Resize(new SizeInt32 { Width = width, Height = height });
                var presenter = appWindow.Presenter as OverlappedPresenter;
                if (presenter != null)
                {
                    presenter.IsResizable = false;
                    presenter.IsMaximizable = false;
                }
            }
        }

        private void PopulateGpuList()
        {
            try
            {
                var gpus = TelemetryService.GetAvailableGpus();
                foreach (var gpu in gpus)
                {
                    GpuAdapterCombo.Items.Add(new ComboBoxItem { Content = gpu });
                }
            }
            catch (Exception ex) { UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: Failed to populate GPUs", ex); }
        }

        private void EnsureValidSelections()
        {
            try
            {
                // Force migration of old 'All' values if they no longer exist in UI
                // Only modify if necessary to avoid triggering redundant PropertyChanged events
                if (_config.Config.NetworkAdapter == "All") _config.Config.NetworkAdapter = "Default";
                if (_config.Config.GpuAdapter == "All") _config.Config.GpuAdapter = "Default";
                if (_config.Config.DiskDrive == "Default") _config.Config.DiskDrive = "All";

                // CRITICAL FIX: Do NOT force Index 0 just because Index is -1 during initialization.
                // WinUI 3 bindings might take a frame or two to synchronize.
                // If the config value exists but isn't matched in the combo yet, forcing 0 will OVERWRITE the user's setting.
                
                // We only fall back to 0 if the value in Config is actually null or empty, 
                // which indicates a fresh install or corrupted config.
                if (string.IsNullOrEmpty(_config.Config.NetworkAdapter) && NetAdapterCombo.Items.Count > 0) 
                    NetAdapterCombo.SelectedIndex = 0;
                
                if (string.IsNullOrEmpty(_config.Config.GpuAdapter) && GpuAdapterCombo.Items.Count > 0) 
                    GpuAdapterCombo.SelectedIndex = 0;
                
                if (string.IsNullOrEmpty(_config.Config.DiskDrive) && DiskDriveCombo.Items.Count > 0) 
                    DiskDriveCombo.SelectedIndex = 0;
            }
            catch { }
        }

        private void PopulateDiskList()
        {
            try
            {
                var disks = TelemetryService.GetAvailableDisks();
                foreach (var disk in disks)
                {
                    DiskDriveCombo.Items.Add(new ComboBoxItem { Content = disk });
                }
            }
            catch (Exception ex) { UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: Failed to populate Disks", ex); }
        }

        private void SettingsRoot_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshIconPreviews();
        }

        private void SettingsWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            this.Activated -= SettingsWindow_Activated;
            try 
            {
                // UI is now fully composed and bindings should be synchronized.
                // We wait two ticks to be absolutely sure layout passes and binding surges are done.
                this.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => {
                    _suppressEvents = false;
                    _config.SilentMode = false;
                });

                var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
                var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
                var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
                
                if (appWindow != null)
                {
                    appWindow.Resize(new Windows.Graphics.SizeInt32(900, 600));

                    // Re-force icon for taskbar robustness
                    string iconPng = Path.Combine(AppContext.BaseDirectory, "Assets", "Icons", "icon.png");
                    string iconIco = Path.Combine(AppContext.BaseDirectory, "Assets", "Icons", "icon.ico");
                    Win32Helper.SetAppIcon(hWnd, iconPng);
                    if (File.Exists(iconIco)) try { appWindow.SetIcon(iconIco); } catch { }

                    // Enable Mica Backdrop via DWM
                    int backdropType = Win32Helper.DWMSBT_MAINWINDOW; // Mica
                    Win32Helper.DwmSetWindowAttribute(hWnd, Win32Helper.DWMWA_SYSTEMBACKDROP_TYPE, ref backdropType, sizeof(int));

                    // Force Immersive Dark Mode for the title bar system buttons
                    int darkMode = 1;
                    Win32Helper.DwmSetWindowAttribute(hWnd, Win32Helper.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));
                    
                    if (this.Content is FrameworkElement root)
                    {
                        root.RequestedTheme = ElementTheme.Dark;
                    }

                    if (appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                    {
                        presenter.IsResizable = false;
                        presenter.IsMaximizable = false;
                        presenter.IsMinimizable = true;
                        presenter.IsAlwaysOnTop = false;
                    }

                    // Force the AppUserModelID onto this specific window handle using the Shell Property Store.
                    Win32Helper.SetWindowAppId(hWnd, "Pinku.UltimateSystemMonitor.v1");
                    
                    // Enforce WS_EX_APPWINDOW style to ensure stable taskbar presence
                    int exStyle = Win32Helper.GetWindowLong(hWnd, Win32Helper.GWL_EXSTYLE);
                    Win32Helper.SetWindowLongPtr(hWnd, Win32Helper.GWL_EXSTYLE, (IntPtr)(exStyle | (int)Win32Helper.WS_EX_APPWINDOW));
                    
                    Win32Helper.SetWindowLongPtr(hWnd, Win32Helper.GWL_HWNDPARENT, IntPtr.Zero);

                    // Ensure title bar buttons are visible and correctly colored
                    if (Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
                    {
                        var titleBar = appWindow.TitleBar;
                        titleBar.ButtonForegroundColor = Microsoft.UI.Colors.White;
                        titleBar.ButtonHoverForegroundColor = Microsoft.UI.Colors.White;
                        titleBar.ButtonPressedForegroundColor = Microsoft.UI.Colors.White;
                        titleBar.ButtonInactiveForegroundColor = Microsoft.UI.ColorHelper.FromArgb(100, 255, 255, 255);
                    }
                }
            }
            catch (Exception ex)
            {
                UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: Error in Activated handler", ex);
                _suppressEvents = false; // Emergency fallback to ensure UI isn't stuck
            }
        }

        private void SettingsWindow_StateChanged(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated)
            {
                _uiTimer?.Stop();
            }
            else
            {
                _uiTimer?.Start();
            }
        }

        public void SelectSection(string tag)
        {
            try
            {

                if (GeneralSection != null) GeneralSection.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
                if (MonitoringSection != null) MonitoringSection.Visibility = tag == "Monitoring" ? Visibility.Visible : Visibility.Collapsed;
                if (AppearanceSection != null) AppearanceSection.Visibility = tag == "Appearance" ? Visibility.Visible : Visibility.Collapsed;
                if (AboutSection != null) AboutSection.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;
                if (DataUsageSection != null) 
                {
                    DataUsageSection.Visibility = tag == "DataUsage" ? Visibility.Visible : Visibility.Collapsed;
                    if (tag == "DataUsage") LoadDataUsageHistory();
                }
                
                // Update NavigationView selection if possible
                foreach (var item in SettingsNav.MenuItems.OfType<NavigationViewItem>())
                {
                    if (item.Tag?.ToString() == tag)
                    {
                        SettingsNav.SelectedItem = item;
                        break;
                    }
                }
            }
            catch (Exception ex) { UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: Error selecting section", ex); }
        }

        private void SettingsNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            try 
            {
                if (args.SelectedItemContainer != null)
                {
                    string tag = args.SelectedItemContainer?.Tag?.ToString() ?? string.Empty;
                    

                    if (GeneralSection != null) GeneralSection.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
                    if (MonitoringSection != null) MonitoringSection.Visibility = tag == "Monitoring" ? Visibility.Visible : Visibility.Collapsed;
                    if (AppearanceSection != null) AppearanceSection.Visibility = tag == "Appearance" ? Visibility.Visible : Visibility.Collapsed;
                    if (AboutSection != null) AboutSection.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;
                    if (DataUsageSection != null) 
                    {
                        DataUsageSection.Visibility = tag == "DataUsage" ? Visibility.Visible : Visibility.Collapsed;
                        if (tag == "DataUsage") LoadDataUsageHistory();
                    }
                }
            }
            catch (Exception ex) { UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: Error in Nav SelectionChanged", ex); }
        }

        private void AboutLink_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string url)
            {
                Win32Helper.ShellExecute(url);
            }
        }



        private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Only proceed if NOT suppressed AND it's a genuine new selection from the user
            if (_suppressEvents || e.AddedItems.Count == 0) return;
            
            var item = e.AddedItems[0] as ComboBoxItem;
            if (item == null) return;

            string themeName = item.Content?.ToString() ?? "Default";
            
            // If the theme hasn't actually changed in the model, skip to avoid resetting custom colors
            if (themeName == _config.Config.Theme && !ThemeCombo.IsDropDownOpen) return;
            
            // Apply presets without overriding if user manually changed colors (optional, but requested as "themes")
            switch (themeName)
            {
                case "Default":
                    _config.Config.AccentColorHex = "#FFFFFF"; // Standard White
                    _config.Config.IconColorHex = "#00CCFF";   // Standard Azure
                    _config.Config.BackgroundColorHex = "#B4141414"; // Default Translucent
                    _config.Config.FontFamily = "Segoe UI";
                    _config.Config.IsTextBold = false;
                    _config.Config.IsIconBold = false;
                    _config.Config.ShowBackground = true;
                    break;
                case "macOS Glass":
                    _config.Config.AccentColorHex = "#007AFF"; // Apple Blue
                    _config.Config.IconColorHex = "#007AFF";   
                    _config.Config.BackgroundColorHex = "#A01A1A1A"; // Dark Glass Translucent
                    _config.Config.FontFamily = "Segoe UI Variable Display";
                    _config.Config.IsTextBold = true;
                    _config.Config.IsIconBold = true;
                    _config.Config.ShowBackground = true;
                    break;
                case "Midnight Graphite":
                    _config.Config.AccentColorHex = "#FFFFFF"; // Pure White
                    _config.Config.IconColorHex = "#8E8E93";   // Graphite Grey
                    _config.Config.BackgroundColorHex = "#E6121212"; // Deep Charcoal
                    _config.Config.FontFamily = "Inter";
                    _config.Config.IsTextBold = true;
                    _config.Config.IsIconBold = false;
                    break;
                case "Pure Gold":
                    _config.Config.AccentColorHex = "#D4AF37"; // Metallic Gold
                    _config.Config.IconColorHex = "#D4AF37";   
                    _config.Config.BackgroundColorHex = "#E6050505"; // Pure Black
                    _config.Config.FontFamily = "Inter";
                    _config.Config.IsTextBold = true;
                    _config.Config.IsIconBold = true;
                    break;
                case "Emerald Glass":
                    _config.Config.AccentColorHex = "#34C759"; // Apple Green
                    _config.Config.IconColorHex = "#34C759";   
                    _config.Config.BackgroundColorHex = "#A00A1A0F"; // Emerald Translucent
                    _config.Config.FontFamily = "Inter";
                    _config.Config.IsTextBold = true;
                    _config.Config.IsIconBold = true;
                    _config.Config.ShowBackground = true;
                    break;
                case "Royal Velvet":
                    _config.Config.AccentColorHex = "#FFD700"; // Gold
                    _config.Config.IconColorHex = "#FFD700";   
                    _config.Config.BackgroundColorHex = "#E61A0505"; // Deep Burgundy
                    _config.Config.FontFamily = "Roboto";
                    _config.Config.IsTextBold = true;
                    _config.Config.IsIconBold = true;
                    break;
                case "Arctic Frost":
                    _config.Config.AccentColorHex = "#00BFFF"; // Sky Blue
                    _config.Config.IconColorHex = "#00BFFF";   
                    _config.Config.BackgroundColorHex = "#A01F2F3F"; // Frost Translucent
                    _config.Config.FontFamily = "Segoe UI Variable Display";
                    _config.Config.IsTextBold = true;
                    _config.Config.IsIconBold = false;
                    _config.Config.ShowBackground = true;
                    break;
                case "Obsidian Tech":
                    _config.Config.AccentColorHex = "#00FF00"; // Matrix Green
                    _config.Config.IconColorHex = "#00FF00";   
                    _config.Config.BackgroundColorHex = "#FF000000"; // Solid Black
                    _config.Config.FontFamily = "Cascadia Code";
                    _config.Config.IsTextBold = true;
                    _config.Config.IsIconBold = true;
                    break;
                case "Champagne":
                    _config.Config.AccentColorHex = "#F7E7CE"; // Champagne
                    _config.Config.IconColorHex = "#F7E7CE";   
                    _config.Config.BackgroundColorHex = "#E61F140A"; // Warm Dark
                    _config.Config.FontFamily = "Inter";
                    _config.Config.IsTextBold = true;
                    _config.Config.IsIconBold = true;
                    break;
                case "Deep Oceanic":
                    _config.Config.AccentColorHex = "#40E0D0"; // Turquoise
                    _config.Config.IconColorHex = "#40E0D0";   
                    _config.Config.BackgroundColorHex = "#A0051F1F"; // Oceanic Translucent
                    _config.Config.FontFamily = "Segoe UI";
                    _config.Config.IsTextBold = false;
                    _config.Config.IsIconBold = false;
                    _config.Config.ShowBackground = true;
                    break;
                case "Minimalist":
                    _config.Config.AccentColorHex = "#FFFFFF"; // High Contrast White
                    _config.Config.IconColorHex = "#FFFFFF";   
                    _config.Config.BackgroundColorHex = "#60000000"; // Ghost Translucent
                    _config.Config.FontFamily = "Inter";
                    _config.Config.IsTextBold = false;
                    _config.Config.IsIconBold = false;
                    _config.Config.ShowBackground = true;
                    _config.Config.IconStyle = "Minimalist"; // Match theme
                    break;
            }
            RefreshIconPreviews();
        }

        private void IconStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents || e.AddedItems.Count == 0) return;
            var item = e.AddedItems[0] as ComboBoxItem;
            if (item == null) return;

            string styleName = item.Content?.ToString() ?? "Standard";
            
            // Only reset if it's a genuine change in style from user OR the value is actually different.
            // If it's the same value and the dropdown isn't even open, it's definitely a binding surge.
            if (styleName == _config.Config.IconStyle && !IconStyleCombo.IsDropDownOpen) return;

            _config.Config.IconStyle = styleName;
            
            // Reset custom overrides when selecting a global style
            _config.Config.CustomCpuIcon = null;
            _config.Config.CustomRamIcon = null;
            _config.Config.CustomGpuIcon = null;
            _config.Config.CustomTempIcon = null;
            _config.Config.CustomNetUpIcon = null;
            _config.Config.CustomNetDownIcon = null;
            _config.Config.CustomDiskIcon = null;
            _config.Config.CustomDiskIOIcon = null;
            _config.Config.CustomDailyIcon = null;

            RefreshIconPreviews();
        }

        public void OnCustomIconClick(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            if (btn == null) return;
            string glyph = btn.Content?.ToString();
            if (string.IsNullOrEmpty(glyph)) return;

            var itemsControl = FindParent<ItemsControl>(btn);
            if (itemsControl == null) return;

            string feature = itemsControl.Tag?.ToString();
            if (string.IsNullOrEmpty(feature)) return;

            if (feature == "CPU") _config.Config.CustomCpuIcon = glyph;
            else if (feature == "RAM") _config.Config.CustomRamIcon = glyph;
            else if (feature == "GPU") _config.Config.CustomGpuIcon = glyph;
            else if (feature == "Temp") _config.Config.CustomTempIcon = glyph;
            else if (feature == "NetUp") _config.Config.CustomNetUpIcon = glyph;
            else if (feature == "NetDown") _config.Config.CustomNetDownIcon = glyph;
            else if (feature == "Disk") { _config.Config.CustomDiskIcon = glyph; _config.Config.CustomDiskIOIcon = glyph; }
            else if (feature == "Daily") _config.Config.CustomDailyIcon = glyph;

            RefreshIconPreviews();
            
            // To hide the flyout, we can try to find the FlyoutPresenter and then the Flyout
            var parent = VisualTreeHelper.GetParent(itemsControl);
            while (parent != null && !(parent is FlyoutPresenter)) 
                parent = VisualTreeHelper.GetParent(parent);
            
            if (parent is FlyoutPresenter fp)
            {
                // In WinUI 3, FlyoutPresenter's parent is the Popup
                // But there's no direct way to get Flyout from Presenter easily.
                // However, clicking outside closes it anyway. 
            }
        }

        private T FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            DependencyObject parentObject = VisualTreeHelper.GetParent(child);
            if (parentObject == null) return null;
            T parent = parentObject as T;
            if (parent != null) return parent;
            else return FindParent<T>(parentObject);
        }

        private void RefreshIconPreviews()
        {
            if (PreviewCpu == null) return; // Not loaded yet
            
            string style = _config.Config.IconStyle;
            var iconFont = (style == "Compact Text") 
                ? new Microsoft.UI.Xaml.Media.FontFamily(_config.Config.FontFamily == "Default" || string.IsNullOrEmpty(_config.Config.FontFamily) ? "Segoe UI" : _config.Config.FontFamily) 
                : new Microsoft.UI.Xaml.Media.FontFamily("Segoe MDL2 Assets");

            // Resolve Icons (Custom vs Style)
            string cpu = _config.Config.CustomCpuIcon ?? IconService.GetIcon("CPU", style);
            string ram = _config.Config.CustomRamIcon ?? IconService.GetIcon("RAM", style);
            string gpu = _config.Config.CustomGpuIcon ?? IconService.GetIcon("GPU", style);
            string temp = _config.Config.CustomTempIcon ?? IconService.GetIcon("Temp", style);
            string up = _config.Config.CustomNetUpIcon ?? IconService.GetIcon("NetUp", style);
            string down = _config.Config.CustomNetDownIcon ?? IconService.GetIcon("NetDown", style);
            string disk = _config.Config.CustomDiskIcon ?? IconService.GetIcon("Disk", style);
            string daily = _config.Config.CustomDailyIcon ?? IconService.GetIcon("Daily", style);

            // Update Appearance Previews
            PreviewCpu.Glyph = cpu; PreviewCpu.FontFamily = iconFont;
            PreviewRam.Glyph = ram; PreviewRam.FontFamily = iconFont;
            PreviewGpu.Glyph = gpu; PreviewGpu.FontFamily = iconFont;
            PreviewTemp.Glyph = temp; PreviewTemp.FontFamily = iconFont;
            PreviewUp.Glyph = up; PreviewUp.FontFamily = iconFont;
            PreviewDown.Glyph = down; PreviewDown.FontFamily = iconFont;
            PreviewDisk.Glyph = disk; PreviewDisk.FontFamily = iconFont;
            PreviewDaily.Glyph = daily; PreviewDaily.FontFamily = iconFont;

            // Update Monitoring Tab Icons
            if (MonIconCpu != null) { MonIconCpu.Glyph = cpu; MonIconCpu.FontFamily = iconFont; }
            if (MonIconRam != null) { MonIconRam.Glyph = ram; MonIconRam.FontFamily = iconFont; }
            if (MonIconGpu != null) { MonIconGpu.Glyph = gpu; MonIconGpu.FontFamily = iconFont; }
            if (MonIconTemp != null) { MonIconTemp.Glyph = temp; MonIconTemp.FontFamily = iconFont; }
            if (MonIconUp != null) { MonIconUp.Glyph = up; MonIconUp.FontFamily = iconFont; }
            if (MonIconDown != null) { MonIconDown.Glyph = down; MonIconDown.FontFamily = iconFont; }
            if (MonIconDisk != null) { MonIconDisk.Glyph = disk; MonIconDisk.FontFamily = iconFont; }
            if (MonIconDaily != null) { MonIconDaily.Glyph = daily; MonIconDaily.FontFamily = iconFont; }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try 
            {
                StartupService.SetStartup(_config.Config.LaunchOnStartup);
                _config.SaveConfig();
                this.AppWindow.Hide();
            }
            catch (Exception)
            {
                this.AppWindow.Hide();
            }
        }

        private void ResetAppearance_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _config.Config.ScaleFactor = 1.3;
                _config.Config.AccentColorHex = "#FFFFFF"; 
                _config.Config.IconColorHex = "#00CCFF";
                _config.Config.FontFamily = "Segoe UI";
                _config.Config.DisplayStyle = "Icon";
                _config.Config.IsTextBold = true;
                _config.Config.IsIconBold = true;
                _config.Config.Theme = "Default";
                _config.Config.ShowBackground = true;
                _config.Config.WidthOffset = 30;
                _config.Config.ItemSpacing = 2.0;
                _config.Config.ColumnSpacing = 28.0;

                // Refresh UI if necessary (bindings should handle it)
            }
            catch (Exception ex) { UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: Error resetting appearance", ex); }
        }

        private void LoadDataUsageHistory()
        {
            try
            {
                var history = _dataUsage.GetFullHistory()
                    .OrderByDescending(x => x.Key)
                    .Select(x => new 
                    { 
                        Date = DateTime.TryParse(x.Key, out var dt) ? dt.ToString("dd-MM-yyyy") : x.Key, 
                        Down = DataUsageService.FormatBytes(x.Value.BytesDownloaded),
                        Up = DataUsageService.FormatBytes(x.Value.BytesUploaded),
                        Total = DataUsageService.FormatBytes(x.Value.BytesUsed) 
                    })
                    .ToList();
                DataUsageList.ItemsSource = history;
                
                LifetimeUsageText.Text = DataUsageService.FormatBytes(_dataUsage.GetLifetimeUsage());
            }
            catch (Exception ex) { UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: Error loading data usage history", ex); }
        }

        private async void ClearDataUsage_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            ContentDialog confirmDialog = new ContentDialog
            {
                Title = "Purge History?",
                Content = "This will permanently delete all network usage history. This action cannot be undone.",
                PrimaryButtonText = "Cancel",
                SecondaryButtonText = "Purge All Data",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.Content.XamlRoot
            };

            var result = await confirmDialog.ShowAsync();
            if (result == ContentDialogResult.Secondary)
            {
                _dataUsage.ClearAll();
                LoadDataUsageHistory();
            }
        }



        private void UpdateRealtimeUI()
        {
            try
            {
                if (DataUsageSection != null && DataUsageSection.Visibility == Visibility.Visible)
                {
                    string period = _config.Config.DataLimitPeriod;
                    CurrentDateText.Text = DateTime.Now.ToString("dd-MM-yyyy");

                    var details = (period.ToLower() == "month") 
                        ? _dataUsage.GetMonthlyUsageDetails() 
                        : (period.ToLower() == "day" ? _dataUsage.GetTodayUsageDetails() : null);

                    if (details != null)
                    {
                        CurrentPeriodUsageText.Text = DataUsageService.FormatBytes(details.BytesUsed);
                        CurrentPeriodDownText.Text = "↓ " + DataUsageService.FormatBytes(details.BytesDownloaded);
                        CurrentPeriodUpText.Text = "↑ " + DataUsageService.FormatBytes(details.BytesUploaded);
                    }
                    else
                    {
                        long usage = _dataUsage.GetUsageForPeriod(period);
                        CurrentPeriodUsageText.Text = DataUsageService.FormatBytes(usage);
                        CurrentPeriodDownText.Text = "Historical Period";
                        CurrentPeriodUpText.Text = "";
                    }

                    InternetBlockedInfo.IsOpen = _config.Config.IsInternetBlocked;
                    LifetimeUsageText.Text = DataUsageService.FormatBytes(_dataUsage.GetLifetimeUsage());
                }
            }
            catch (Exception ex) { UltimateSystemMonitor.Helpers.Logger.Log("SettingsWindow: Error in UpdateRealtimeUI", ex); }
        }

        private void AppWindow_Closing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
        {
            args.Cancel = true;
            sender.Hide();
            
            // Ensure SilentMode is OFF
            if (_config != null) _config.SilentMode = false;
        }
    }
}
