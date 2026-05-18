using System;
using System.IO;

namespace UltimateSystemMonitor.Helpers
{
    public static class Logger
    {
        private static readonly string LogPath = string.Empty;
        private static readonly object Lock = new object();

        static Logger()
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string dir = Path.Combine(appData, "ultimate-system-monitor");
                Directory.CreateDirectory(dir);
                LogPath = Path.Combine(dir, "debug.log");
                
                // Rotate log if it gets too big (> 1MB)
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 1024 * 1024)
                {
                    File.Move(LogPath, LogPath + ".old", true);
                }
            }
            catch { }
        }

        public static void Log(string message)
        {
            try
            {
                lock (Lock)
                {
                    if (string.IsNullOrEmpty(LogPath)) return;

                    // Runtime rotation check (> 1MB)
                    try
                    {
                        if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 1024 * 1024)
                        {
                            string oldLog = LogPath + ".old";
                            if (File.Exists(oldLog)) File.Delete(oldLog);
                            File.Move(LogPath, oldLog);
                        }
                    }
                    catch { /* Best effort rotation */ }

                    string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}";
                    
                    // Resilient write with retry for sharing violations
                    for (int i = 0; i < 3; i++)
                    {
                        try
                        {
                            File.AppendAllText(LogPath, line);
                            break;
                        }
                        catch (IOException) { System.Threading.Thread.Sleep(50); }
                    }
                }
            }
            catch { }
        }

        public static void Log(string message, Exception? ex)
        {
            if (ex == null)
            {
                Log(message + " (Exception is null)");
                return;
            }
            Log($"{message} ERROR: {ex.Message}{Environment.NewLine}Stack Trace: {ex.StackTrace}");
            if (ex.InnerException != null)
            {
                Log($"INNER EXCEPTION: {ex.InnerException.Message}{Environment.NewLine}Inner Stack Trace: {ex.InnerException.StackTrace}");
            }
        }
    }
}
