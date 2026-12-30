using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace TraySweep
{
    public class CleanResult
    {
        public int ClosedAppCount { get; set; }
        public int ClosedProcessCount { get; set; }
        public int FailedAppCount { get; set; }
        public bool UserCancelledUac { get; set; }
        public ulong BeforeFreeBytes { get; set; }
        public ulong AfterFreeBytes { get; set; }
        public long ReclaimedEstimateBytes { get; set; }
        public List<string> ClosedAppNames { get; set; }
        public List<string> FailedDetails { get; set; }
        public int AddedToRecallCount { get; set; }

        public CleanResult()
        {
            this.ClosedAppNames = new List<string>();
            this.FailedDetails = new List<string>();
        }

        public long ActualFreedBytes
        {
            get
            {
                if (this.AfterFreeBytes > this.BeforeFreeBytes)
                {
                    return (long)(this.AfterFreeBytes - this.BeforeFreeBytes);
                }
                return 0;
            }
        }
    }

    public class RecallResult
    {
        public int LaunchedCount { get; set; }
        public int AlreadyRunningCount { get; set; }
        public int FailedCount { get; set; }
        public List<string> LaunchedNames { get; set; }
        public List<string> FailedNames { get; set; }

        public RecallResult()
        {
            this.LaunchedNames = new List<string>();
            this.FailedNames = new List<string>();
        }
    }

    internal static class ProcessCleaner
    {
        public static CleanResult CleanTargets(List<AppGroupInfo> targets, AppConfig config, RecallQueue recallQueue, bool elevateIfNeeded)
        {
            CleanResult result = new CleanResult();
            if (targets == null || targets.Count == 0)
            {
                return result;
            }

            SystemMemoryInfo beforeMem = NativeMethods.GetSystemMemoryInfo();
            result.BeforeFreeBytes = beforeMem.AvailableBytes;

            List<int> allTargetPids = new List<int>();
            for (int i = 0; i < targets.Count; i++)
            {
                for (int j = 0; j < targets[i].ProcessIds.Count; j++)
                {
                    allTargetPids.Add(targets[i].ProcessIds[j]);
                }
            }

            // Phase 1: Graceful close via CloseMainWindow
            if (config != null && config.CloseMainWindowFirst)
            {
                for (int i = 0; i < allTargetPids.Count; i++)
                {
                    try
                    {
                        using (Process p = Process.GetProcessById(allTargetPids[i]))
                        {
                            if (p.MainWindowHandle != IntPtr.Zero)
                            {
                                p.CloseMainWindow();
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                int maxWait = config.GracefulWaitMs > 0 ? config.GracefulWaitMs : 1500;
                int waited = 0;
                while (waited < maxWait)
                {
                    if (!AnyProcessAlive(allTargetPids))
                    {
                        break;
                    }
                    Thread.Sleep(150);
                    waited += 150;
                }
            }

            // Phase 2: Force kill remaining PIDs
            List<int> elevatedPids = new List<int>();
            for (int i = 0; i < allTargetPids.Count; i++)
            {
                int pid = allTargetPids[i];
                try
                {
                    using (Process p = Process.GetProcessById(pid))
                    {
                        if (!p.HasExited)
                        {
                            p.Kill();
                        }
                    }
                }
                catch (Win32Exception wex)
                {
                    if (wex.NativeErrorCode == NativeMethods.ERROR_ACCESS_DENIED)
                    {
                        elevatedPids.Add(pid);
                    }
                }
                catch
                {
                }
            }

            // Phase 3: Elevated taskkill fallback for AccessDenied processes
            if (elevatedPids.Count > 0 && elevateIfNeeded)
            {
                try
                {
                    StringBuilder args = new StringBuilder("/c taskkill /F");
                    for (int i = 0; i < elevatedPids.Count; i++)
                    {
                        args.Append(" /PID ");
                        args.Append(elevatedPids[i].ToString());
                    }

                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "cmd.exe";
                    psi.Arguments = args.ToString();
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;

                    using (Process elevProc = Process.Start(psi))
                    {
                        if (elevProc != null)
                        {
                            elevProc.WaitForExit(10000);
                        }
                    }
                }
                catch (Win32Exception wex)
                {
                    if (wex.NativeErrorCode == 1223) // ERROR_CANCELLED (user declined UAC)
                    {
                        result.UserCancelledUac = true;
                    }
                }
                catch
                {
                }
            }

            Thread.Sleep(500);

            // Evaluate results per target group and populate RecallQueue
            string closedTime = DateTime.Now.ToString("HH:mm");
            List<RecallAppEntry> newRecalls = new List<RecallAppEntry>();

            for (int i = 0; i < targets.Count; i++)
            {
                AppGroupInfo g = targets[i];
                int aliveCount = 0;
                int deadCount = 0;

                for (int j = 0; j < g.ProcessIds.Count; j++)
                {
                    if (IsProcessAlive(g.ProcessIds[j]))
                    {
                        aliveCount++;
                    }
                    else
                    {
                        deadCount++;
                    }
                }

                result.ClosedProcessCount += deadCount;

                if (aliveCount == 0 || deadCount > 0 && aliveCount < g.ProcessIds.Count)
                {
                    result.ClosedAppCount++;
                    result.ClosedAppNames.Add(g.DisplayName);
                    result.ReclaimedEstimateBytes += g.WorkingSetBytes;

                    if (!string.IsNullOrEmpty(g.MainExePath))
                    {
                        try
                        {
                            if (File.Exists(g.MainExePath))
                            {
                                RecallAppEntry entry = new RecallAppEntry();
                                entry.AppKey = g.AppKey;
                                entry.DisplayName = g.DisplayName;
                                entry.ExePath = g.MainExePath;
                                entry.WorkingDir = Path.GetDirectoryName(g.MainExePath);
                                entry.ClosedAtText = closedTime;
                                entry.FreedBytes = g.WorkingSetBytes;
                                entry.SelectedForRecall = true;
                                newRecalls.Add(entry);
                            }
                        }
                        catch
                        {
                        }
                    }
                }
                else
                {
                    result.FailedAppCount++;
                    result.FailedDetails.Add(g.DisplayName + (g.IsElevated ? " (需要管理员权限)" : ""));
                }
            }

            if (recallQueue != null && newRecalls.Count > 0)
            {
                recallQueue.AddOrUpdate(newRecalls);
                result.AddedToRecallCount = newRecalls.Count;
            }

            SystemMemoryInfo afterMem = NativeMethods.GetSystemMemoryInfo();
            result.AfterFreeBytes = afterMem.AvailableBytes;

            if (config != null)
            {
                string freedText = NativeMethods.FormatBytes(
                    result.ActualFreedBytes > 0 ? result.ActualFreedBytes : result.ReclaimedEstimateBytes);
                config.LastCleanSummary = string.Format(
                    "上次清理 {0}: 关闭 {1} 个软件，释放约 {2}（已加入待召回列表）",
                    closedTime, result.ClosedAppCount, freedText);
                config.Save();
            }

            return result;
        }

        public static RecallResult RecallApps(List<RecallAppEntry> entries, RecallQueue recallQueue, Action<int, int, string> onProgress)
        {
            RecallResult result = new RecallResult();
            if (entries == null || entries.Count == 0)
            {
                return result;
            }

            HashSet<string> runningPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> runningNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            SnapshotRunningApps(runningPaths, runningNames);

            List<string> keysToRemove = new List<string>();
            int total = entries.Count;

            for (int i = 0; i < total; i++)
            {
                RecallAppEntry entry = entries[i];
                if (onProgress != null)
                {
                    onProgress(i + 1, total, entry.DisplayName);
                }

                if (string.IsNullOrEmpty(entry.ExePath) || !File.Exists(entry.ExePath))
                {
                    result.FailedCount++;
                    result.FailedNames.Add(entry.DisplayName + " (程序文件不存在)");
                    continue;
                }

                string normPath = NormalizePath(entry.ExePath);
                string exeNameNoExt = "";
                try { exeNameNoExt = Path.GetFileNameWithoutExtension(entry.ExePath); } catch { }

                if (runningPaths.Contains(normPath) ||
                    (!string.IsNullOrEmpty(exeNameNoExt) && runningNames.Contains(exeNameNoExt)))
                {
                    result.AlreadyRunningCount++;
                    keysToRemove.Add(entry.AppKey);
                    continue;
                }

                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = entry.ExePath;
                    if (!string.IsNullOrEmpty(entry.WorkingDir) && Directory.Exists(entry.WorkingDir))
                    {
                        psi.WorkingDirectory = entry.WorkingDir;
                    }
                    else
                    {
                        psi.WorkingDirectory = Path.GetDirectoryName(entry.ExePath);
                    }
                    psi.UseShellExecute = true;

                    Process.Start(psi);
                    result.LaunchedCount++;
                    result.LaunchedNames.Add(entry.DisplayName);
                    keysToRemove.Add(entry.AppKey);

                    // Mark as running to avoid duplicate starts in same batch
                    runningPaths.Add(normPath);
                    if (!string.IsNullOrEmpty(exeNameNoExt))
                    {
                        runningNames.Add(exeNameNoExt);
                    }

                    // Stagger launches to avoid CPU/disk spikes
                    if (i < total - 1)
                    {
                        Thread.Sleep(600);
                    }
                }
                catch (Exception ex)
                {
                    result.FailedCount++;
                    result.FailedNames.Add(entry.DisplayName + " (" + ex.Message + ")");
                }
            }

            if (recallQueue != null && keysToRemove.Count > 0)
            {
                recallQueue.RemoveKeys(keysToRemove);
            }

            return result;
        }

        private static void SnapshotRunningApps(HashSet<string> runningPaths, HashSet<string> runningNames)
        {
            int currentSession = Process.GetCurrentProcess().SessionId;
            Process[] procs = Process.GetProcesses();
            for (int i = 0; i < procs.Length; i++)
            {
                Process p = procs[i];
                try
                {
                    if (p.SessionId != currentSession) continue;
                    string name = p.ProcessName;
                    if (!string.IsNullOrEmpty(name))
                    {
                        runningNames.Add(name);
                    }
                    string path = NativeMethods.GetProcessImagePath(p.Id);
                    if (!string.IsNullOrEmpty(path))
                    {
                        runningPaths.Add(NormalizePath(path));
                    }
                }
                catch
                {
                }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }
        }

        private static string NormalizePath(string path)
        {
            try
            {
                return Path.GetFullPath(path).TrimEnd('\\').ToLowerInvariant();
            }
            catch
            {
                return path.ToLowerInvariant();
            }
        }

        private static bool IsProcessAlive(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return !p.HasExited;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool AnyProcessAlive(List<int> pids)
        {
            for (int i = 0; i < pids.Count; i++)
            {
                if (IsProcessAlive(pids[i]))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
