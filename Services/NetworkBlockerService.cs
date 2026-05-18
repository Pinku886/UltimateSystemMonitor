using System;
using System.Diagnostics;
using System.Security.Principal;
using UltimateSystemMonitor.Helpers;

namespace UltimateSystemMonitor.Services
{
    public static class NetworkBlockerService
    {
        private static string SchtasksPath => System.IO.Path.Combine(Environment.SystemDirectory, "schtasks.exe");
        private static string NetshPath => System.IO.Path.Combine(Environment.SystemDirectory, "netsh.exe");

        private const string RuleName = "USM_DataLimitBlock";
        private const string BlockTaskName = "USM_BlockNet";
        private const string UnblockTaskName = "USM_UnblockNet";

        public static void EnsureTasksRegistered()
        {
            try
            {
                if (IsTasksRegistered()) return;

                Logger.Log("NetworkBlockerService: Registering scheduled tasks for silent elevation...");

                // We need to run these commands with elevation to create the tasks
                // Use absolute path for netsh inside the task for maximum security
                string blockCmd = $@"advfirewall firewall add rule name=""{RuleName}"" dir=out action=block profile=any";
                string unblockCmd = $@"advfirewall firewall delete rule name=""{RuleName}""";

                bool success1 = RegisterTask(BlockTaskName, blockCmd);
                bool success2 = RegisterTask(UnblockTaskName, unblockCmd);

                if (success1 && success2)
                    Logger.Log("NetworkBlockerService: Tasks registered successfully.");
                else
                    Logger.Log("NetworkBlockerService: Failed to register one or more tasks.");
            }
            catch (Exception ex)
            {
                Logger.Log("NetworkBlockerService: Error in EnsureTasksRegistered", ex);
            }
        }

        private static bool IsTasksRegistered()
        {
            try
            {
                return IsTaskRegistered(BlockTaskName) && IsTaskRegistered(UnblockTaskName);
            }
            catch { return false; }
        }

        private static bool IsTaskRegistered(string taskName)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = SchtasksPath,
                Arguments = $"/query /tn \"{taskName}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var process = Process.Start(startInfo);
            if (process != null)
            {
                process.WaitForExit(5000); // 5s timeout for query
                return process.ExitCode == 0;
            }
            return false;
        }

        private static bool RegisterTask(string name, string command)
        {
            // /SC ONCE with a date in the past allows manual execution via /run without a trigger
            // Note: We use the absolute path to netsh in the task trigger command (/tr)
            string args = $"/create /tn \"{name}\" /tr \"\\\"{NetshPath}\\\" {command.Replace("\"", "\\\"")}\" /sc once /st 00:00 /rl highest /f";
            
            var startInfo = new ProcessStartInfo
            {
                FileName = SchtasksPath,
                Arguments = args,
                Verb = "runas", // Triggers UAC once
                UseShellExecute = true,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            try
            {
                using var process = Process.Start(startInfo);
                process?.WaitForExit(10000);
                return process?.ExitCode == 0;
            }
            catch { return false; }
        }

        public static bool SetInternetAccess(bool block)
        {
            try
            {
                Logger.Log($"NetworkBlockerService: Requesting {(block ? "BLOCK" : "ALLOW")}");

                // Try running via schtasks first (silent)
                string taskName = block ? BlockTaskName : UnblockTaskName;
                if (RunTaskSilently(taskName))
                {
                    return true;
                }

                // Fallback to direct netsh if task fails or not registered
                string args = block 
                    ? $@"advfirewall firewall add rule name=""{RuleName}"" dir=out action=block profile=any"
                    : $@"advfirewall firewall delete rule name=""{RuleName}""";

                return RunNetsh(args);
            }
            catch (Exception ex)
            {
                Logger.Log("NetworkBlockerService: Error setting internet access", ex);
                return false;
            }
        }

        private static bool RunTaskSilently(string taskName)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = SchtasksPath,
                    Arguments = $"/run /tn \"{taskName}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                using var process = Process.Start(startInfo);
                if (process != null)
                {
                    process.WaitForExit(5000);
                    return process.ExitCode == 0;
                }
                return false;
            }
            catch { return false; }
        }

        private static bool RunNetsh(string args)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = NetshPath,
                    Arguments = args,
                    Verb = IsAdministrator() ? "" : "runas",
                    UseShellExecute = true,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                using var process = Process.Start(startInfo);
                if (process != null)
                {
                    bool exited = process.WaitForExit(5000);
                    return exited && process.ExitCode == 0;
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.Log($"NetworkBlockerService: Failed to run netsh {args}", ex);
                return false;
            }
        }

        private static bool IsAdministrator()
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}
