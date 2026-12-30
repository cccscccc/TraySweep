using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TraySweep
{
    public class AppConfig
    {
        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "TraySweep";

        public List<string> KeepKeys { get; set; }
        public List<string> CleanKeys { get; set; }
        public bool ConfirmBeforeClean { get; set; }
        public bool CloseMainWindowFirst { get; set; }
        public int GracefulWaitMs { get; set; }
        public bool ShowSystemProcesses { get; set; }
        public string LastCleanSummary { get; set; }

        public AppConfig()
        {
            this.KeepKeys = new List<string>();
            this.CleanKeys = new List<string>();
            this.ConfirmBeforeClean = true;
            this.CloseMainWindowFirst = true;
            this.GracefulWaitMs = 1500;
            this.ShowSystemProcesses = false;
            this.LastCleanSummary = "";
        }

        public static string GetDataDirectory()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "TraySweep");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }

        public static string GetConfigPath()
        {
            return Path.Combine(GetDataDirectory(), "config.json");
        }

        public static AppConfig Load()
        {
            try
            {
                string path = GetConfigPath();
                if (!File.Exists(path))
                {
                    return new AppConfig();
                }
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                AppConfig cfg = ser.Deserialize<AppConfig>(json);
                if (cfg == null)
                {
                    return new AppConfig();
                }
                if (cfg.KeepKeys == null) cfg.KeepKeys = new List<string>();
                if (cfg.CleanKeys == null) cfg.CleanKeys = new List<string>();
                if (cfg.GracefulWaitMs < 300 || cfg.GracefulWaitMs > 10000) cfg.GracefulWaitMs = 1500;
                if (cfg.LastCleanSummary == null) cfg.LastCleanSummary = "";
                return cfg;
            }
            catch
            {
                return new AppConfig();
            }
        }

        public void Save()
        {
            try
            {
                string path = GetConfigPath();
                string tmpPath = path + ".tmp";
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(this);
                File.WriteAllText(tmpPath, json, Encoding.UTF8);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(tmpPath, path);
            }
            catch
            {
            }
        }

        public bool ContainsKey(List<string> list, string appKey)
        {
            if (list == null || string.IsNullOrEmpty(appKey))
            {
                return false;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], appKey, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void RemoveKey(List<string> list, string appKey)
        {
            if (list == null || string.IsNullOrEmpty(appKey))
            {
                return;
            }
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (string.Equals(list[i], appKey, StringComparison.OrdinalIgnoreCase))
                {
                    list.RemoveAt(i);
                }
            }
        }

        public void SetUserKeep(string appKey, bool keep)
        {
            if (string.IsNullOrEmpty(appKey))
            {
                return;
            }
            string normalized = appKey.Trim().ToLowerInvariant();
            if (keep)
            {
                RemoveKey(this.CleanKeys, normalized);
                if (!ContainsKey(this.KeepKeys, normalized))
                {
                    this.KeepKeys.Add(normalized);
                }
            }
            else
            {
                RemoveKey(this.KeepKeys, normalized);
                if (!ContainsKey(this.CleanKeys, normalized))
                {
                    this.CleanKeys.Add(normalized);
                }
            }
            Save();
        }

        public void ResetDefaults()
        {
            this.KeepKeys.Clear();
            this.CleanKeys.Clear();
            Save();
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        string exePath = Application.ExecutablePath;
                        key.SetValue(RunValueName, "\"" + exePath + "\" --minimized");
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }

    public class RecallAppEntry
    {
        public string AppKey { get; set; }
        public string DisplayName { get; set; }
        public string ExePath { get; set; }
        public string WorkingDir { get; set; }
        public string ClosedAtText { get; set; }
        public long FreedBytes { get; set; }
        public bool SelectedForRecall { get; set; }

        public RecallAppEntry()
        {
            this.AppKey = "";
            this.DisplayName = "";
            this.ExePath = "";
            this.WorkingDir = "";
            this.ClosedAtText = "";
            this.FreedBytes = 0;
            this.SelectedForRecall = true;
        }
    }

    public class RecallQueue
    {
        public List<RecallAppEntry> Items { get; set; }

        public RecallQueue()
        {
            this.Items = new List<RecallAppEntry>();
        }

        public static string GetQueuePath()
        {
            return Path.Combine(AppConfig.GetDataDirectory(), "recall_queue.json");
        }

        public static RecallQueue Load()
        {
            try
            {
                string path = GetQueuePath();
                if (!File.Exists(path))
                {
                    return new RecallQueue();
                }
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                RecallQueue q = ser.Deserialize<RecallQueue>(json);
                if (q == null || q.Items == null)
                {
                    return new RecallQueue();
                }
                return q;
            }
            catch
            {
                return new RecallQueue();
            }
        }

        public void Save()
        {
            try
            {
                string path = GetQueuePath();
                string tmpPath = path + ".tmp";
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(this);
                File.WriteAllText(tmpPath, json, Encoding.UTF8);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(tmpPath, path);
            }
            catch
            {
            }
        }

        public void AddOrUpdate(IEnumerable<RecallAppEntry> entries)
        {
            if (entries == null)
            {
                return;
            }
            foreach (RecallAppEntry entry in entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.AppKey) || string.IsNullOrEmpty(entry.ExePath))
                {
                    continue;
                }
                int existingIndex = -1;
                for (int i = 0; i < this.Items.Count; i++)
                {
                    if (string.Equals(this.Items[i].AppKey, entry.AppKey, StringComparison.OrdinalIgnoreCase))
                    {
                        existingIndex = i;
                        break;
                    }
                }
                if (existingIndex >= 0)
                {
                    this.Items[existingIndex] = entry;
                }
                else
                {
                    this.Items.Add(entry);
                }
            }
            this.Items.Sort(delegate(RecallAppEntry a, RecallAppEntry b)
            {
                return b.FreedBytes.CompareTo(a.FreedBytes);
            });
            Save();
        }

        public void RemoveKeys(IEnumerable<string> keys)
        {
            if (keys == null)
            {
                return;
            }
            HashSet<string> removeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string k in keys)
            {
                if (!string.IsNullOrEmpty(k))
                {
                    removeSet.Add(k);
                }
            }
            for (int i = this.Items.Count - 1; i >= 0; i--)
            {
                if (removeSet.Contains(this.Items[i].AppKey))
                {
                    this.Items.RemoveAt(i);
                }
            }
            Save();
        }

        public void Clear()
        {
            this.Items.Clear();
            Save();
        }

        public int SelectedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < this.Items.Count; i++)
                {
                    if (this.Items[i].SelectedForRecall) count++;
                }
                return count;
            }
        }
    }
}
