using Windows.UI;
using Microsoft.UI;
using System.Linq;

namespace UltimateSystemMonitor.Models
{
    public class SystemMetrics
    {
        public float CpuUsage { get; set; }
        public float RamPercent { get; set; }
        public string RamUsageText { get; set; } = "0/0 GB";
        public float GpuUsage { get; set; }
        public float GpuTemperature { get; set; }
        public float NetUpKbps { get; set; }
        public float NetDownKbps { get; set; }
        public string NetUpText { get; set; } = "0 KB/s";
        public string NetDownText { get; set; } = "0 KB/s";
        public float DiskUsage { get; set; }
        public string DiskSpaceText { get; set; } = "0%";
        public string DailyNetTotalText { get; set; } = "0 B";
        public bool IsDataLimitReached { get; set; }
    }

    public class AppConfig : System.ComponentModel.INotifyPropertyChanged
    {
        private bool _showOverlay = true;
        private bool _lockPosition = false;
        private bool _launchOnStartup = true;
        private bool _showCpu = true;
        private bool _showRam = false;
        private bool _showGpu = false;
        private bool _showTemp = false;
        private bool _showDisk = false;
        private bool _showNetUp = true;
        private bool _showNetDown = true;
        private string _networkAdapter = "Default";
        private string _gpuAdapter = "Default";
        private string _diskDrive = "All";
        private string _displayStyle = "Icon";
        private string _fontFamily = "Segoe UI";
        private string _accentColorHex = "#FFFFFF";
        private string _iconColorHex = "#00CCFF";
        private double _x = 100;
        private double _y = 100;
        private bool _hideOnFullscreen = true;
        private bool _stickToTaskbar = true;
        private bool _showBackground = true;
        private string _backgroundColorHex = "#B4141414";
        private double _scaleFactor = 1.3;
        private bool _isTextBold = true;
        private bool _isIconBold = true;
        private string _theme = "Default";
        private bool _showDailyData = true;
        private double _widthOffset = 30;
        private double _itemSpacing = 2.0;
        private double _columnSpacing = 28.0;
        private bool _dataLimitEnabled = false;
        private double _dataLimitValue = 0;
        private string _dataLimitUnit = "GB";
        private string _dataLimitPeriod = "Day";
        private bool _isInternetBlocked = false;
        private string _iconStyle = "Standard";
        private string? _customCpuIcon;
        private string? _customRamIcon;
        private string? _customGpuIcon;
        private string? _customTempIcon;
        private string? _customNetUpIcon;
        private string? _customNetDownIcon;
        private string? _customDiskIcon;
        private string? _customDiskIOIcon;
        private string? _customDailyIcon;

        public bool ShowOverlay { get => _showOverlay; set { _showOverlay = value; OnPropertyChanged(); } }
        public bool LockPosition { get => _lockPosition; set { _lockPosition = value; OnPropertyChanged(); } }
        public bool LaunchOnStartup { get => _launchOnStartup; set { _launchOnStartup = value; OnPropertyChanged(); } }

        public bool ShowCpu { get => _showCpu; set { _showCpu = value; OnPropertyChanged(); } }
        public bool ShowRam { get => _showRam; set { _showRam = value; OnPropertyChanged(); } }
        public bool ShowGpu { get => _showGpu; set { _showGpu = value; OnPropertyChanged(); } }
        public bool ShowTemp { get => _showTemp; set { _showTemp = value; OnPropertyChanged(); } }
        public bool ShowDisk { get => _showDisk; set { _showDisk = value; OnPropertyChanged(); } }
        public bool ShowNetUp { get => _showNetUp; set { _showNetUp = value; OnPropertyChanged(); } }
        public bool ShowNetDown { get => _showNetDown; set { _showNetDown = value; OnPropertyChanged(); } }

        public string NetworkAdapter { get => _networkAdapter; set { _networkAdapter = value; OnPropertyChanged(); } }
        public string GpuAdapter { get => _gpuAdapter; set { _gpuAdapter = value; OnPropertyChanged(); } }
        public string DiskDrive { get => _diskDrive; set { _diskDrive = value; OnPropertyChanged(); } }
        public string DisplayStyle { get => _displayStyle; set { _displayStyle = value; OnPropertyChanged(); } }
        public string FontFamily { get => _fontFamily; set { _fontFamily = value; OnPropertyChanged(); } }

        public string AccentColorHex { get => _accentColorHex; set { _accentColorHex = value; OnPropertyChanged(); OnPropertyChanged(nameof(AccentColor)); } }
        public string IconColorHex { get => _iconColorHex; set { _iconColorHex = value; OnPropertyChanged(); OnPropertyChanged(nameof(IconColor)); } }
        public string BackgroundColorHex { get => _backgroundColorHex; set { _backgroundColorHex = value; OnPropertyChanged(); OnPropertyChanged(nameof(BackgroundColor)); } }

        public double ScaleFactor { get => _scaleFactor; set { _scaleFactor = value; OnPropertyChanged(); } }
        public bool IsTextBold { get => _isTextBold; set { _isTextBold = value; OnPropertyChanged(); } }
        public bool IsIconBold { get => _isIconBold; set { _isIconBold = value; OnPropertyChanged(); } }
        public string Theme { get => _theme; set { _theme = value; OnPropertyChanged(); } }

        public double X { get => _x; set { _x = value; OnPropertyChanged(); } }
        public double Y { get => _y; set { _y = value; OnPropertyChanged(); } }
        public bool HideOnFullscreen { get => _hideOnFullscreen; set { _hideOnFullscreen = value; OnPropertyChanged(); } }
        public bool StickToTaskbar { get => _stickToTaskbar; set { _stickToTaskbar = value; OnPropertyChanged(); } }
        public bool ShowBackground { get => _showBackground; set { _showBackground = value; OnPropertyChanged(); } }
        public bool ShowDailyData { get => _showDailyData; set { _showDailyData = value; OnPropertyChanged(); } }
        public double WidthOffset { get => _widthOffset; set { _widthOffset = value; OnPropertyChanged(); } }
        public double ItemSpacing { get => _itemSpacing; set { _itemSpacing = value; OnPropertyChanged(); } }
        public double ColumnSpacing { get => _columnSpacing; set { _columnSpacing = value; OnPropertyChanged(); } }

        public bool DataLimitEnabled { get => _dataLimitEnabled; set { _dataLimitEnabled = value; OnPropertyChanged(); } }
        public double DataLimitValue { get => _dataLimitValue; set { _dataLimitValue = value; OnPropertyChanged(); } }
        public string DataLimitUnit { get => _dataLimitUnit; set { _dataLimitUnit = value; OnPropertyChanged(); } }
        public string DataLimitPeriod { get => _dataLimitPeriod; set { _dataLimitPeriod = value; OnPropertyChanged(); } }
        public bool IsInternetBlocked { get => _isInternetBlocked; set { _isInternetBlocked = value; OnPropertyChanged(); } }
        public string IconStyle { get => _iconStyle; set { _iconStyle = value; OnPropertyChanged(); } }

        public string? CustomCpuIcon { get => _customCpuIcon; set { _customCpuIcon = value; OnPropertyChanged(); } }
        public string? CustomRamIcon { get => _customRamIcon; set { _customRamIcon = value; OnPropertyChanged(); } }
        public string? CustomGpuIcon { get => _customGpuIcon; set { _customGpuIcon = value; OnPropertyChanged(); } }
        public string? CustomTempIcon { get => _customTempIcon; set { _customTempIcon = value; OnPropertyChanged(); } }
        public string? CustomNetUpIcon { get => _customNetUpIcon; set { _customNetUpIcon = value; OnPropertyChanged(); } }
        public string? CustomNetDownIcon { get => _customNetDownIcon; set { _customNetDownIcon = value; OnPropertyChanged(); } }
        public string? CustomDiskIcon { get => _customDiskIcon; set { _customDiskIcon = value; OnPropertyChanged(); } }
        public string? CustomDiskIOIcon { get => _customDiskIOIcon; set { _customDiskIOIcon = value; OnPropertyChanged(); } }
        public string? CustomDailyIcon { get => _customDailyIcon; set { _customDailyIcon = value; OnPropertyChanged(); } }

        [System.Text.Json.Serialization.JsonIgnore]
        public Color AccentColor { get => HexToColor(AccentColorHex); set => AccentColorHex = ColorToHex(value); }

        [System.Text.Json.Serialization.JsonIgnore]
        public Color IconColor { get => HexToColor(IconColorHex); set => IconColorHex = ColorToHex(value); }

        [System.Text.Json.Serialization.JsonIgnore]
        public Color BackgroundColor { get => HexToColor(BackgroundColorHex); set => BackgroundColorHex = ColorToHex(value); }

        private Color HexToColor(string hex)
        {
            try
            {
                hex = hex.TrimStart('#');
                if (hex.Length == 8) // ARGB
                {
                    return Color.FromArgb(
                        byte.Parse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber),
                        byte.Parse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber),
                        byte.Parse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber),
                        byte.Parse(hex.Substring(6, 2), System.Globalization.NumberStyles.HexNumber));
                }
                if (hex.Length == 6) // RGB
                {
                    return Color.FromArgb(255,
                        byte.Parse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber),
                        byte.Parse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber),
                        byte.Parse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber));
                }
            }
            catch { }
            return Microsoft.UI.Colors.White;
        }

        private string ColorToHex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
        }
    }
}
