using System;
using System.IO;
using System.Text.Json;
using UltimateSystemMonitor.Models;

namespace UltimateSystemMonitor.Services
{
    public class ConfigService
    {
        private readonly string _configPath;
        public AppConfig Config { get; private set; }
        public bool SilentMode { get; set; } = false;
        private readonly System.Timers.Timer _saveThrottleTimer;

        public ConfigService()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string configDir = Path.Combine(appData, "ultimate-system-monitor");
            Directory.CreateDirectory(configDir);
            _configPath = Path.Combine(configDir, "config.json");

            Config = LoadConfig();
            
            // If this is a first run (no config file), save the defaults immediately
            if (!File.Exists(_configPath)) SaveConfig();

            _saveThrottleTimer = new System.Timers.Timer(1000);
            _saveThrottleTimer.AutoReset = false;
            _saveThrottleTimer.Elapsed += (s, e) => 
            {
                if (!SilentMode) SaveConfig();
            };

            // Ensure Windows Registry matches the loaded config unconditionally
            StartupService.SetStartup(Config.LaunchOnStartup);

            // Auto-save and sync any future changes made from UI directly
            Config.PropertyChanged += (s, e) =>
            {
                if (SilentMode) return;

                if (e.PropertyName == nameof(AppConfig.X) || e.PropertyName == nameof(AppConfig.Y))
                {
                    _saveThrottleTimer.Stop();
                    _saveThrottleTimer.Start();
                }
                else
                {
                    SaveConfig();
                }

                if (e.PropertyName == nameof(AppConfig.LaunchOnStartup))
                {
                    StartupService.SetStartup(Config.LaunchOnStartup);
                }
            };
        }

        private AppConfig LoadConfig()
        {
            AppConfig? config = null;

            // 1. Try Primary
            if (File.Exists(_configPath))
            {
                try
                {
                    string json = File.ReadAllText(_configPath);
                    config = JsonSerializer.Deserialize<AppConfig>(json);
                }
                catch (Exception ex)
                {
                    UltimateSystemMonitor.Helpers.Logger.Log("ConfigService: Primary config corrupted. Attempting backup recovery...", ex);
                }
            }

            // 2. Try Backup
            string bakPath = _configPath + ".bak";
            if (config == null && File.Exists(bakPath))
            {
                try
                {
                    string json = File.ReadAllText(bakPath);
                    config = JsonSerializer.Deserialize<AppConfig>(json);
                    if (config != null)
                    {
                        UltimateSystemMonitor.Helpers.Logger.Log("ConfigService: Successfully recovered from backup.");
                        // Try to restore primary immediately
                        try { File.Copy(bakPath, _configPath, true); } catch { }
                    }
                }
                catch (Exception ex)
                {
                    UltimateSystemMonitor.Helpers.Logger.Log("ConfigService: Backup also corrupted.", ex);
                }
            }

            return config ?? new AppConfig();
        }

        public event Action? SettingsChanged;
        
        public void SaveConfig()
        {
            try
            {
                string json = JsonSerializer.Serialize(Config, new JsonSerializerOptions { WriteIndented = true });
                string tempPath = _configPath + ".tmp";
                File.WriteAllText(tempPath, json);
                if (File.Exists(_configPath))
                {
                    File.Replace(tempPath, _configPath, _configPath + ".bak");
                    try { File.Delete(_configPath + ".bak"); } catch { }
                }
                else
                {
                    File.Move(tempPath, _configPath);
                }
                SettingsChanged?.Invoke();
            }
            catch (Exception ex)
            {
                UltimateSystemMonitor.Helpers.Logger.Log("ConfigService: Critical failure saving config.json", ex);
            }
        }
    }
}
