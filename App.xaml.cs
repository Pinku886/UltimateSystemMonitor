using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Navigation;
using System;

namespace UltimateSystemMonitor
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default Application class.
    /// </summary>
    public partial class App : Application
    {

        /// <summary>
        /// Initializes the singleton application object.  This is the first line of authored code
        /// executed, and as such is the logical equivalent of main() or WinMain().
        /// </summary>
        public App()
        {
            this.InitializeComponent();
            
            // Set a unique identity for the taskbar icon to bypass caching
            // UltimateSystemMonitor.Helpers.Win32Helper.SetCurrentProcessExplicitAppUserModelID("Pinku.UltimateSystemMonitor.v1");
            UltimateSystemMonitor.Helpers.Logger.Log("App Constructor: Initializing...");

            // Global Error Handling
            this.UnhandledException += (s, e) => {
                UltimateSystemMonitor.Helpers.Logger.Log("WinUI UnhandledException caught", e.Exception);
                LogFatalError(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => {
                var ex = e.ExceptionObject as Exception;
                UltimateSystemMonitor.Helpers.Logger.Log("AppDomain UnhandledException caught", ex);
                LogFatalError(ex);
            };
            UltimateSystemMonitor.Helpers.Logger.Log("App Constructor: Handlers attached.");
        }

        /// <summary>
        /// Invoked when the application is launched normally by the end user.  Other entry points
        /// will be used such as when the application is launched to open a specific file.
        /// </summary>
        /// <param name="e">Details about the launch request and process.</param>
        // Replaced dummy window with a persistent single SettingsWindow instance
        private OverlayWindow? m_overlay;
        private UltimateSystemMonitor.Services.TelemetryService? m_telemetry;
        private UltimateSystemMonitor.Services.DataUsageService? m_dataUsage;
        private UltimateSystemMonitor.Services.TrayIconService? m_tray;
        private static System.Threading.Mutex? s_mutex;
        public static SettingsWindow? SettingsWindow { get; private set; }

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        public const int WM_SHOW_SETTINGS = 0x8001; // WM_APP + 1

        private static UltimateSystemMonitor.Helpers.Win32Helper.WndProc? s_anchorWndProc;

        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            try 
            {
                // Robust single-instance check using Mutex
                bool createdNew;
                s_mutex = new System.Threading.Mutex(true, "Local\\UltimateSystemMonitor_SingleInstance_Mutex", out createdNew);
                UltimateSystemMonitor.Helpers.Logger.Log($"OnLaunched: Mutex created, createdNew={createdNew}");
                
                if (!createdNew)
                {
                    // Try to find the existing window to show settings before exiting
                    IntPtr existingWnd = FindWindow("UltimateOverlayWndClass_Main", null);
                    if (existingWnd != IntPtr.Zero)
                    {
                        SendMessage(existingWnd, WM_SHOW_SETTINGS, IntPtr.Zero, IntPtr.Zero);
                    }
                    s_mutex.Dispose();
                    System.Environment.Exit(0);
                    return;
                }

                if (m_overlay != null) return;
                
                UltimateSystemMonitor.Helpers.Logger.Log("OnLaunched: Initializing Services...");
                var config = new UltimateSystemMonitor.Services.ConfigService();
                
                var viewModel = new UltimateSystemMonitor.ViewModels.MainViewModel();
                viewModel.Config = config.Config;

                m_dataUsage = new UltimateSystemMonitor.Services.DataUsageService();
                UltimateSystemMonitor.Helpers.Logger.Log("OnLaunched: DataUsage initialized.");

                // Instantiate the single persistent SettingsWindow.
                // It will be hidden or shown instead of destroyed to prevent the WinUI 3 framework from exiting.
                SettingsWindow = new SettingsWindow(viewModel, config, m_dataUsage);
                IntPtr settingsHWnd = WinRT.Interop.WindowNative.GetWindowHandle(SettingsWindow);

                UltimateSystemMonitor.Helpers.Win32Helper.SetWindowAppId(settingsHWnd, "Pinku.UltimateSystemMonitor.v1");
                UltimateSystemMonitor.Helpers.Logger.Log($"OnLaunched: Persistent SettingsWindow created, HWND={settingsHWnd}");
                
                // Initialize background services without blocking the UI thread
                System.Threading.Tasks.Task.Run(() => {
                    try 
                    {
                        // Ensure silent network blocking tasks are registered (requires 1-time UAC)
                        UltimateSystemMonitor.Services.NetworkBlockerService.EnsureTasksRegistered();
                    }
                    catch (Exception ex) 
                    {
                        UltimateSystemMonitor.Helpers.Logger.Log("App: Failed to ensure network tasks registered", ex);
                    }
                });

                m_telemetry = new UltimateSystemMonitor.Services.TelemetryService(config, m_dataUsage);
                UltimateSystemMonitor.Helpers.Logger.Log("OnLaunched: Telemetry initialized.");

                // Launch the pure Win32 GDI+ Overlay bypassing WinUI 3 composition
                m_overlay = new OverlayWindow(viewModel, config, m_telemetry, m_dataUsage);
                UltimateSystemMonitor.Helpers.Logger.Log("OnLaunched: Overlay initialized.");

                // Initialize System Tray (pass the SettingsWindow HWND)
                m_tray = new UltimateSystemMonitor.Services.TrayIconService(settingsHWnd, viewModel, config, m_dataUsage);
                UltimateSystemMonitor.Helpers.Logger.Log("OnLaunched: Tray initialized.");

                // SMART LAUNCH: Open settings if not a background startup
                string[] argsArray = System.Environment.GetCommandLineArgs();
                bool isStartup = System.Linq.Enumerable.Contains(argsArray, "--startup");
                if (!isStartup)
                {
                    UltimateSystemMonitor.Helpers.Logger.Log("OnLaunched: Opening Settings Window.");
                    OpenSettings(viewModel, config, m_dataUsage!);
                }
            }
            catch (Exception ex)
            {
                LogFatalError(ex);
            }
        }

        private static void LogFatalError(Exception? ex)
        {
            if (ex == null) return;
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string dir = System.IO.Path.Combine(appData, "ultimate-system-monitor");
                System.IO.Directory.CreateDirectory(dir);
                string logPath = System.IO.Path.Combine(dir, "crash.log");
                
                string msg = $"[{DateTime.Now}] CRITICAL ERROR:\n{ex.Message}\n{ex.StackTrace}\n";
                if (ex.InnerException != null)
                {
                    msg += $"\nInner Exception: {ex.InnerException.Message}\n{ex.InnerException.StackTrace}\n";
                }
                
                System.IO.File.AppendAllText(logPath, msg + "\n" + new string('-', 40) + "\n");
                
                // Show a standard Win32 MessageBox on fatal crash
                UltimateSystemMonitor.Helpers.Win32Helper.MessageBox(IntPtr.Zero, 
                    $"Ultimate System Monitor encountered a fatal error and must close.\n\nError: {ex.Message}\n\nTechnical details have been saved to: {logPath}", 
                    "Critical Error", 0x00000010); // MB_ICONERROR
            }
            catch { }
            finally
            {
                System.Environment.Exit(1);
            }
        }

        public static void OpenSettings(UltimateSystemMonitor.ViewModels.MainViewModel viewModel, UltimateSystemMonitor.Services.ConfigService config, UltimateSystemMonitor.Services.DataUsageService dataUsage)
        {
            if (SettingsWindow != null)
            {
                IntPtr settingsHWnd = WinRT.Interop.WindowNative.GetWindowHandle(SettingsWindow);
                var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(settingsHWnd);
                var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
                
                appWindow.Show();
                SettingsWindow.Activate();
            }
        }

        public static void Terminate()
        {
            try
            {
                var app = (App)Application.Current;
                app.m_tray?.Dispose();
                app.m_overlay?.Dispose();
                app.m_telemetry?.Dispose();
                app.m_dataUsage?.Flush();
                s_mutex?.ReleaseMutex();
                s_mutex?.Dispose();
            }
            catch { }
            finally
            {
                System.Environment.Exit(0);
            }
        }

        /// <summary>
        /// Invoked when Navigation to a certain page fails
        /// </summary>
        /// <param name="sender">The Frame which failed navigation</param>
        /// <param name="e">Details about the navigation failure</param>
        void OnNavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            throw new Exception("Failed to load Page " + e.SourcePageType.FullName);
        }
    }
}
