using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace UltimateSystemMonitor.Services
{
    public class DailyUsage
    {
        public long BytesUsed { get; set; } // Total
        public long BytesDownloaded { get; set; }
        public long BytesUploaded { get; set; }
    }

    public class DataUsageRecord
    {
        public Dictionary<string, DailyUsage> History { get; set; } = new();
        public long LifetimeBytes { get; set; }
    }

    public class DataUsageService
    {
        private readonly string _filePath;
        private DataUsageRecord _record = new();
        private readonly object _lock = new();
        private readonly object _fileLock = new();
        private DateTime _lastSaveTime = DateTime.MinValue;
        private readonly System.Threading.SemaphoreSlim _saveSemaphore = new(1, 1);
        private bool _isSavePending = false;

        public DataUsageService()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "ultimate-system-monitor");
            Directory.CreateDirectory(dir);
            _filePath = Path.Combine(dir, "data_usage.json");
            Load();
        }

        public void AddData(long downloadedBytes, long uploadedBytes)
        {
            long total = downloadedBytes + uploadedBytes;
            if (total <= 0) return;

            bool shouldTriggerSave = false;
            lock (_lock)
            {
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                if (!_record.History.TryGetValue(today, out var usage))
                {
                    usage = new DailyUsage();
                    _record.History[today] = usage;
                }
                
                usage.BytesUsed += total;
                usage.BytesDownloaded += downloadedBytes;
                usage.BytesUploaded += uploadedBytes;
                
                _record.LifetimeBytes += total;

                // Throttle saving to disk to once every 30 seconds to save SSD wear
                if (!_isSavePending && (DateTime.Now - _lastSaveTime).TotalSeconds > 30)
                {
                    _isSavePending = true;
                    _lastSaveTime = DateTime.Now;
                    shouldTriggerSave = true;
                }
            }

            if (shouldTriggerSave)
            {
                // Run save on background thread to prevent telemetry loop stutter.
                System.Threading.Tasks.Task.Run(async () => {
                    try 
                    {
                        await _saveSemaphore.WaitAsync();
                        Save(); 
                    }
                    finally 
                    { 
                        lock (_lock) { _isSavePending = false; }
                        _saveSemaphore.Release(); 
                    }
                });
            }
        }

        public void Flush()
        {
            lock (_lock)
            {
                Save();
            }
        }

        public DailyUsage GetTodayUsageDetails()
        {
            lock (_lock)
            {
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                if (_record.History.TryGetValue(today, out var usage))
                {
                    return new DailyUsage { 
                        BytesUsed = usage.BytesUsed, 
                        BytesDownloaded = usage.BytesDownloaded, 
                        BytesUploaded = usage.BytesUploaded 
                    };
                }
                return new DailyUsage();
            }
        }

        public long GetTodayUsage()
        {
            lock (_lock)
            {
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                if (_record.History.TryGetValue(today, out var usage))
                {
                    return usage.BytesUsed;
                }
                return 0;
            }
        }

        public long GetLifetimeUsage()
        {
            lock (_lock)
            {
                return _record.LifetimeBytes;
            }
        }

        public Dictionary<string, DailyUsage> GetFullHistory()
        {
            lock (_lock)
            {
                return _record.History.ToDictionary(k => k.Key, v => new DailyUsage {
                    BytesUsed = v.Value.BytesUsed,
                    BytesDownloaded = v.Value.BytesDownloaded,
                    BytesUploaded = v.Value.BytesUploaded
                });
            }
        }

        public Dictionary<string, long> GetHistory()
        {
            lock (_lock)
            {
                return _record.History.ToDictionary(k => k.Key, v => v.Value.BytesUsed);
            }
        }

        public long GetWeeklyUsage()
        {
            lock (_lock)
            {
                long total = 0;
                for (int i = 0; i < 7; i++)
                {
                    string date = DateTime.Now.AddDays(-i).ToString("yyyy-MM-dd");
                    if (_record.History.TryGetValue(date, out var usage))
                    {
                        total += usage.BytesUsed;
                    }
                }
                return total;
            }
        }

        public long GetMonthlyUsage()
        {
            var details = GetMonthlyUsageDetails();
            return details.BytesUsed;
        }

        public DailyUsage GetMonthlyUsageDetails()
        {
            lock (_lock)
            {
                long total = 0, down = 0, up = 0;
                // Last 30 days
                for (int i = 0; i < 30; i++)
                {
                    string date = DateTime.Now.AddDays(-i).ToString("yyyy-MM-dd");
                    if (_record.History.TryGetValue(date, out var usage))
                    {
                        total += usage.BytesUsed;
                        down += usage.BytesDownloaded;
                        up += usage.BytesUploaded;
                    }
                }
                return new DailyUsage { BytesUsed = total, BytesDownloaded = down, BytesUploaded = up };
            }
        }

        public long GetUsageForPeriod(string period)
        {
            return period.ToLower() switch
            {
                "day" => GetTodayUsage(),
                "week" => GetWeeklyUsage(),
                "month" => GetMonthlyUsage(),
                _ => GetTodayUsage()
            };
        }

        public void ClearAll()
        {
            lock (_lock)
            {
                _record.History.Clear();
                // We keep LifetimeBytes as it's meant to "remember everything"
                // But if the user really wants to clear EVERYTHING including lifetime, 
                // we could have a separate button. For now, following the "permenent memory" request.
                Save();
            }
        }

        public void ClearHistoryOnly()
        {
             lock (_lock)
            {
                _record.History.Clear();
                Save();
            }
        }

        public void ResetLifetime()
        {
            lock(_lock)
            {
                _record.LifetimeBytes = 0;
                Save();
            }
        }

        private void PruneHistory()
        {
            try
            {
                var cutoff = DateTime.Now.AddDays(-365);
                var toRemove = new List<string>();
                foreach (var key in _record.History.Keys)
                {
                    if (DateTime.TryParse(key, out var date) && date < cutoff)
                        toRemove.Add(key);
                }
                foreach (var key in toRemove) _record.History.Remove(key);
            }
            catch { }
        }

        private void Load()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    string json = File.ReadAllText(_filePath);
                    
                    // Try parsing as the new Record format
                    try 
                    {
                        var data = JsonSerializer.Deserialize<DataUsageRecord>(json);
                        if (data != null && data.History != null) 
                        {
                            _record.History = data.History;
                            _record.LifetimeBytes = Math.Max(0, data.LifetimeBytes);
                            PruneHistory(); // Validate on load
                            return;
                        }
                    }
                    catch (Exception ex) 
                    { 
                        UltimateSystemMonitor.Helpers.Logger.Log("DataUsageService: Failed to parse primary record format", ex); 
                    }

                    // Try parsing as the old Dictionary format
                    try
                    {
                        var history = JsonSerializer.Deserialize<Dictionary<string, DailyUsage>>(json);
                        if (history != null) 
                        {
                            _record.History = history;
                            _record.LifetimeBytes = history.Values.Sum(v => v.BytesUsed);
                            PruneHistory();
                        }
                    }
                    catch (Exception ex)
                    {
                        UltimateSystemMonitor.Helpers.Logger.Log("DataUsageService: Failed to parse legacy record format", ex);
                    }
                }
            }
            catch (Exception ex)
            {
                UltimateSystemMonitor.Helpers.Logger.Log("DataUsageService: Critical failure loading data usage file", ex);
            }
        }

        private void Save()
        {
            DataUsageRecord toSave;
            lock (_lock)
            {
                PruneHistory(); // Ensure history is clean before cloning for save

                // Create a clone for saving to prevent concurrent modification exceptions during serialization
                toSave = new DataUsageRecord
                {
                    LifetimeBytes = _record.LifetimeBytes,
                    History = _record.History.ToDictionary(k => k.Key, v => new DailyUsage
                    {
                        BytesUsed = v.Value.BytesUsed,
                        BytesDownloaded = v.Value.BytesDownloaded,
                        BytesUploaded = v.Value.BytesUploaded
                    })
                };
            }

            try
            {
                string json = JsonSerializer.Serialize(toSave, new JsonSerializerOptions { WriteIndented = true });
                string tempPath = _filePath + ".tmp";
                
                lock (_fileLock)
                {
                    File.WriteAllText(tempPath, json);
                    
                    if (File.Exists(_filePath))
                    {
                        // Atomic replace with backup as a safety net
                        File.Replace(tempPath, _filePath, _filePath + ".bak");
                        try { File.Delete(_filePath + ".bak"); } catch { }
                    }
                    else
                    {
                        File.Move(tempPath, _filePath);
                    }
                }
            }
            catch (Exception ex)
            {
                UltimateSystemMonitor.Helpers.Logger.Log("DataUsageService: Critical failure saving data usage", ex);
            }
        }

        public static string FormatBytes(long bytes)
        {
            const long MB = 1024 * 1024;
            const long GB = 1024 * 1024 * 1024;
            const long TB = 1024L * 1024 * 1024 * 1024;

            if (bytes < MB)
            {
                return $"{(double)bytes / 1024:F2} KB";
            }
            else if (bytes < GB)
            {
                return $"{(double)bytes / MB:F2} MB";
            }
            else if (bytes < TB)
            {
                return $"{(double)bytes / GB:F2} GB";
            }
            else
            {
                return $"{(double)bytes / TB:F2} TB";
            }
        }
    }
}
