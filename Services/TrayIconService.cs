using System;
using System.Runtime.InteropServices;
using UltimateSystemMonitor.Helpers;
using UltimateSystemMonitor.ViewModels;
using UltimateSystemMonitor.Services;
using Microsoft.UI.Dispatching;

namespace UltimateSystemMonitor.Services
{
    public class TrayIconService : IDisposable
    {
        private readonly IntPtr _hWnd;
        private readonly MainViewModel _viewModel;
        private readonly ConfigService _config;
        private readonly DataUsageService _dataUsage;
        private readonly DispatcherQueue _dispatcher;
        private IntPtr _hIcon = IntPtr.Zero;
        private bool _isDisposed = false;
        private readonly uint _wmTaskbarCreated;

        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        private readonly WndProcDelegate _trayWndProc;
        private readonly IntPtr _oldWndProc;

        public TrayIconService(IntPtr parentHWnd, MainViewModel viewModel, ConfigService config, DataUsageService dataUsage)
        {
            _hWnd = parentHWnd;
            _viewModel = viewModel;
            _config = config;
            _dataUsage = dataUsage;
            _dispatcher = DispatcherQueue.GetForCurrentThread();
            _wmTaskbarCreated = RegisterWindowMessage("TaskbarCreated");

            // Load new icon
            string iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Icons", "icon.ico");
            if (System.IO.File.Exists(iconPath))
            {
                _hIcon = Win32Helper.LoadImage(IntPtr.Zero, iconPath, Win32Helper.IMAGE_ICON, 16, 16, Win32Helper.LR_LOADFROMFILE);
            }

            // Subclass the dummy window to handle tray messages
            _trayWndProc = TrayWndProc;
            _oldWndProc = SetWindowLongPtr(_hWnd, -4, Marshal.GetFunctionPointerForDelegate(_trayWndProc));

            AddTrayIcon();
        }

        private void AddTrayIcon()
        {
            var nid = new Win32Helper.NOTIFYICONDATA();
            nid.cbSize = (uint)Marshal.SizeOf(typeof(Win32Helper.NOTIFYICONDATA));
            nid.hWnd = _hWnd;
            nid.uID = 1;
            nid.uFlags = Win32Helper.NIF_ICON | Win32Helper.NIF_MESSAGE | Win32Helper.NIF_TIP;
            nid.uCallbackMessage = Win32Helper.WM_TRAYICON;
            nid.hIcon = _hIcon;
            nid.szTip = "Ultimate System Monitor";

            Win32Helper.Shell_NotifyIcon(Win32Helper.NIM_ADD, ref nid);
        }

        private IntPtr TrayWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == Win32Helper.WM_TRAYICON)
            {
                uint mouseMsg = (uint)lParam.ToInt32();
                if (mouseMsg == 0x0202) // WM_LBUTTONUP
                {
                    _dispatcher.TryEnqueue(() => App.OpenSettings(_viewModel, _config, _dataUsage));
                }
                else if (mouseMsg == 0x0205) // WM_RBUTTONUP
                {
                    Win32Helper.POINT pt;
                    Win32Helper.GetCursorPos(out pt);

                    // Required for tray icons to ensure the menu closes when clicking away
                    Win32Helper.SetForegroundWindow(hWnd);

                    IntPtr hMenu = Win32Helper.CreatePopupMenu();
                    if (hMenu != IntPtr.Zero)
                    {
                        // Ensure dark mode for the native menu
                        Win32Helper.SetPreferredAppMode((int)Win32Helper.PreferredAppMode.ForceDark);
                        Win32Helper.FlushMenuThemes();

                        Win32Helper.AppendMenu(hMenu, Win32Helper.MF_STRING, new IntPtr(1001), "Settings");
                        Win32Helper.AppendMenu(hMenu, Win32Helper.MF_STRING, new IntPtr(1002), "Task Manager");
                        Win32Helper.AppendMenu(hMenu, Win32Helper.MF_SEPARATOR, IntPtr.Zero, "");
                        Win32Helper.AppendMenu(hMenu, Win32Helper.MF_STRING, new IntPtr(1003), "About");
                        Win32Helper.AppendMenu(hMenu, Win32Helper.MF_SEPARATOR, IntPtr.Zero, "");
                        Win32Helper.AppendMenu(hMenu, Win32Helper.MF_STRING, new IntPtr(1004), "Exit");

                        // Show the menu at the cursor position
                        uint selectedId = (uint)Win32Helper.TrackPopupMenu(hMenu, 
                            Win32Helper.TPM_LEFTALIGN | Win32Helper.TPM_BOTTOMALIGN | Win32Helper.TPM_RETURNCMD, 
                            pt.X, pt.Y, 0, hWnd, IntPtr.Zero);

                        Win32Helper.DestroyMenu(hMenu);

                        if (selectedId > 0)
                        {
                            HandleMenuAction(selectedId);
                        }
                    }
                }
            }
            else if (msg == _wmTaskbarCreated)
            {
                AddTrayIcon();
            }
            return CallWindowProc(_oldWndProc, hWnd, msg, wParam, lParam);
        }

        private void HandleMenuAction(uint id)
        {
            switch (id)
            {
                case 1001: // Settings
                    _dispatcher.TryEnqueue(() => App.OpenSettings(_viewModel, _config, _dataUsage));
                    break;
                case 1002: // Task Manager
                    Win32Helper.ShellExecute("taskmgr");
                    break;
                case 1003: // About
                    Win32Helper.ShellExecute("https://github.com/PinkuMaharana/ultimate-system-monitor");
                    break;
                case 1004: // Exit
                    _dispatcher.TryEnqueue(() => App.Terminate());
                    break;
            }
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;

            var nid = new Win32Helper.NOTIFYICONDATA();
            nid.cbSize = (uint)Marshal.SizeOf(typeof(Win32Helper.NOTIFYICONDATA));
            nid.hWnd = _hWnd;
            nid.uID = 1;
            Win32Helper.Shell_NotifyIcon(Win32Helper.NIM_DELETE, ref nid);

            if (_hIcon != IntPtr.Zero)
            {
                Win32Helper.DestroyIcon(_hIcon);
            }

            // Un-subclass
            SetWindowLongPtr(_hWnd, -4, _oldWndProc);
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern IntPtr SetWindowLong32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            if (IntPtr.Size == 8) return SetWindowLongPtr64(hWnd, nIndex, dwNewLong);
            else return SetWindowLong32(hWnd, nIndex, dwNewLong);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr CallWindowProc(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern uint RegisterWindowMessage(string lpString);
    }
}
