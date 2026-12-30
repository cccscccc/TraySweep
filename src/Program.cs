using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TraySweep
{
    internal static class Program
    {
        private static Mutex _singleMutex;

        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length >= 1 && string.Equals(args[0], "--test-scan", StringComparison.OrdinalIgnoreCase))
            {
                string outFile = args.Length >= 2 ? args[1] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scan_report.txt");
                RunDiagnosticScan(outFile);
                return;
            }

            bool startMinimized = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                    }
                }
            }

            bool createdNew;
            _singleMutex = new Mutex(true, "Local\\TraySweep_SingleInstance_v1", out createdNew);
            if (!createdNew)
            {
                NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, NativeMethods.WM_SHOW_EXISTING, IntPtr.Zero, IntPtr.Zero);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Application.Run(new TrayApplicationContext(startMinimized));

            try
            {
                _singleMutex.ReleaseMutex();
                _singleMutex.Dispose();
            }
            catch
            {
            }
        }

        private static void RunDiagnosticScan(string outFile)
        {
            StringBuilder sb = new StringBuilder();
            SystemMemoryInfo mem = NativeMethods.GetSystemMemoryInfo();
            double totalGb = mem.TotalBytes / (1024.0 * 1024.0 * 1024.0);
            double availGb = mem.AvailableBytes / (1024.0 * 1024.0 * 1024.0);
            double usedGb = mem.UsedBytes / (1024.0 * 1024.0 * 1024.0);

            sb.AppendLine("=== TraySweep Diagnostic Scan ===");
            sb.AppendLine(string.Format("Time: {0}", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")));
            sb.AppendLine(string.Format("RAM: {0:0.0} / {1:0.0} GB ({2}%) | Free: {3:0.0} GB", usedGb, totalGb, mem.MemoryLoadPercent, availGb));
            sb.AppendLine(string.Format("IsAdmin: {0}", NativeMethods.IsRunAsAdmin()));
            sb.AppendLine();

            AppConfig cfg = AppConfig.Load();
            List<AppGroupInfo> groups = ProcessScanner.Scan(cfg);

            int keepCount = 0;
            int cleanCount = 0;
            long cleanBytes = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i].IsKept) keepCount++;
                else
                {
                    cleanCount++;
                    cleanBytes += groups[i].WorkingSetBytes;
                }
            }

            sb.AppendLine(string.Format("Total Groups: {0} | Keep: {1} | Clean: {2} (Est. Reclaim: {3})",
                groups.Count, keepCount, cleanCount, NativeMethods.FormatBytes(cleanBytes)));
            sb.AppendLine();
            sb.AppendLine(string.Format("{0,-6} {1,-10} {2,-4} {3,-10} {4,-26} {5}",
                "ACT", "MEM", "CNT", "CAT", "NAME", "LAUNCH_EXE"));
            sb.AppendLine(new string('-', 120));

            for (int i = 0; i < groups.Count; i++)
            {
                AppGroupInfo g = groups[i];
                string act = g.IsKept ? "KEEP" : "CLEAN";
                string cat = g.IsElevated ? (g.Category + "*") : g.Category;
                sb.AppendLine(string.Format("{0,-6} {1,-10} {2,-4} {3,-10} {4,-26} {5}",
                    act,
                    NativeMethods.FormatBytes(g.WorkingSetBytes),
                    g.ProcessIds.Count,
                    cat,
                    g.DisplayName,
                    g.MainExePath));
            }

            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false));
        }
    }

    internal class TrayApplicationContext : ApplicationContext
    {
        private AppConfig _config;
        private RecallQueue _recallQueue;
        private NotifyIcon _notifyIcon;
        private ContextMenuStrip _trayMenu;
        private System.Windows.Forms.Timer _refreshTimer;
        private MainForm _mainForm;
        private Icon _currentTrayIcon;
        private int _lastIconPct;
        private string _lastTip;
        private bool _trayBusy;

        public TrayApplicationContext(bool startMinimized)
        {
            _config = AppConfig.Load();
            _recallQueue = RecallQueue.Load();
            _lastIconPct = -1;
            _lastTip = "";

            _trayMenu = new ContextMenuStrip();
            _trayMenu.BackColor = Color.FromArgb(32, 32, 36);
            _trayMenu.ForeColor = Color.FromArgb(244, 244, 245);
            _trayMenu.Font = new Font("Microsoft YaHei UI", 9.0f);
            _trayMenu.Renderer = new TrayDarkRenderer();
            _trayMenu.Opening += TrayMenu_Opening;

            _notifyIcon = new NotifyIcon();
            _notifyIcon.ContextMenuStrip = _trayMenu;
            _notifyIcon.MouseClick += NotifyIcon_MouseClick;

            UpdateTrayIndicator();
            _notifyIcon.Visible = true;

            _refreshTimer = new System.Windows.Forms.Timer();
            _refreshTimer.Interval = 5000;
            _refreshTimer.Tick += delegate { UpdateTrayIndicator(); };
            _refreshTimer.Start();

            if (!startMinimized)
            {
                EnsureMainForm().Show();
            }
            else
            {
                NativeMethods.TrimSelfWorkingSet();
            }
        }

        private MainForm EnsureMainForm()
        {
            if (_mainForm == null || _mainForm.IsDisposed)
            {
                _mainForm = new MainForm(
                    _config,
                    _recallQueue,
                    delegate { UpdateTrayIndicator(); },
                    RestartAsAdmin,
                    ShowBalloon);
            }
            return _mainForm;
        }

        private void ShowBalloon(string title, string text, ToolTipIcon icon)
        {
            try
            {
                _notifyIcon.ShowBalloonTip(3000, title, text, icon);
            }
            catch
            {
            }
        }

        private void UpdateTrayIndicator()
        {
            try
            {
                SystemMemoryInfo mem = NativeMethods.GetSystemMemoryInfo();
                int pct = (int)mem.MemoryLoadPercent;
                if (pct != _lastIconPct)
                {
                    _lastIconPct = pct;
                    Icon nextIcon = TrayIconGenerator.CreateMemoryBadgeIcon(pct);
                    Icon oldIcon = _currentTrayIcon;
                    _currentTrayIcon = nextIcon;
                    _notifyIcon.Icon = nextIcon;
                    if (oldIcon != null)
                    {
                        oldIcon.Dispose();
                    }
                }

                string freeShort = NativeMethods.FormatBytesShort(mem.AvailableBytes);
                int recallCount = _recallQueue.Items.Count;
                string tip;
                if (recallCount > 0)
                {
                    tip = string.Format("AI清理 | 内存 {0}% (可用{1})\n待召回: {2} 个 | 右键操作", pct, freeShort, recallCount);
                }
                else
                {
                    tip = string.Format("AI清理 | 内存 {0}% (可用{1})\n左键管理 | 右键一键清理", pct, freeShort);
                }
                // NotifyIcon.Text hard limit is 63 chars in .NET Framework
                if (tip.Length > 63)
                {
                    tip = tip.Substring(0, 63);
                }
                if (tip != _lastTip)
                {
                    _lastTip = tip;
                    _notifyIcon.Text = tip;
                }
            }
            catch
            {
            }
        }

        private void NotifyIcon_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_mainForm != null && !_mainForm.IsDisposed && _mainForm.Visible && _mainForm.WindowState != FormWindowState.Minimized)
                {
                    _mainForm.Hide();
                    NativeMethods.TrimSelfWorkingSet();
                }
                else
                {
                    EnsureMainForm().RestoreFromTray();
                }
            }
        }

        private void TrayMenu_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _trayMenu.Items.Clear();

            SystemMemoryInfo mem = NativeMethods.GetSystemMemoryInfo();
            double availGb = mem.AvailableBytes / (1024.0 * 1024.0 * 1024.0);
            double totalGb = mem.TotalBytes / (1024.0 * 1024.0 * 1024.0);

            List<AppGroupInfo> groups = ProcessScanner.Scan(_config);
            List<AppGroupInfo> cleanTargets = new List<AppGroupInfo>();
            long estBytes = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                if (!groups[i].IsKept)
                {
                    cleanTargets.Add(groups[i]);
                    estBytes += groups[i].WorkingSetBytes;
                }
            }

            int recallSelected = _recallQueue.SelectedCount;

            ToolStripMenuItem header = new ToolStripMenuItem(
                string.Format("内存 {0}%  ·  可用 {1:0.0} / {2:0.0} GB", mem.MemoryLoadPercent, availGb, totalGb));
            header.Enabled = false;
            header.Font = new Font(_trayMenu.Font, FontStyle.Bold);
            _trayMenu.Items.Add(header);

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem itemClean = new ToolStripMenuItem(
                cleanTargets.Count > 0
                    ? string.Format("一键清理后台（释放约 {0} · {1} 个）", NativeMethods.FormatBytes(estBytes), cleanTargets.Count)
                    : "一键清理后台（无待清理软件）");
            itemClean.Enabled = !_trayBusy && cleanTargets.Count > 0;
            itemClean.Font = new Font(_trayMenu.Font, FontStyle.Bold);
            itemClean.Click += delegate { RunTrayClean(cleanTargets); };
            _trayMenu.Items.Add(itemClean);

            ToolStripMenuItem itemRecall = new ToolStripMenuItem(
                recallSelected > 0
                    ? string.Format("一键召回已关软件（{0} 个）", recallSelected)
                    : "一键召回已关软件（暂无）");
            itemRecall.Enabled = !_trayBusy && recallSelected > 0;
            itemRecall.Click += delegate { RunTrayRecall(); };
            _trayMenu.Items.Add(itemRecall);

            ToolStripMenuItem itemOpen = new ToolStripMenuItem("打开管理面板（保留设置 / 召回列表）");
            itemOpen.Click += delegate { EnsureMainForm().RestoreFromTray(); };
            _trayMenu.Items.Add(itemOpen);

            if (_recallQueue.Items.Count > 0)
            {
                ToolStripMenuItem itemViewRecall = new ToolStripMenuItem(string.Format("查看待召回列表（{0} 个）...", _recallQueue.Items.Count));
                itemViewRecall.Click += delegate { EnsureMainForm().ShowRecallTab(); };
                _trayMenu.Items.Add(itemViewRecall);
            }

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem itemAutoStart = new ToolStripMenuItem("开机自动启动");
            itemAutoStart.Checked = AppConfig.IsAutoStartEnabled();
            itemAutoStart.Click += delegate
            {
                AppConfig.SetAutoStart(!AppConfig.IsAutoStartEnabled());
                if (_mainForm != null && !_mainForm.IsDisposed) _mainForm.SyncSettingsFromConfig();
            };
            _trayMenu.Items.Add(itemAutoStart);

            ToolStripMenuItem itemConfirm = new ToolStripMenuItem("清理前弹出确认");
            itemConfirm.Checked = _config.ConfirmBeforeClean;
            itemConfirm.Click += delegate
            {
                _config.ConfirmBeforeClean = !_config.ConfirmBeforeClean;
                _config.Save();
                if (_mainForm != null && !_mainForm.IsDisposed) _mainForm.SyncSettingsFromConfig();
            };
            _trayMenu.Items.Add(itemConfirm);

            if (!NativeMethods.IsRunAsAdmin())
            {
                ToolStripMenuItem itemAdmin = new ToolStripMenuItem("以管理员身份重启");
                itemAdmin.Click += delegate { RestartAsAdmin(); };
                _trayMenu.Items.Add(itemAdmin);
            }

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem itemExit = new ToolStripMenuItem("退出程序");
            itemExit.Click += delegate { ExitApp(); };
            _trayMenu.Items.Add(itemExit);
        }

        private void RunTrayClean(List<AppGroupInfo> targets)
        {
            if (_trayBusy || targets.Count == 0) return;

            if (_config.ConfirmBeforeClean)
            {
                MainForm form = EnsureMainForm();
                form.RestoreFromTray();
                form.TriggerCleanAll();
                return;
            }

            _trayBusy = true;
            Thread worker = new Thread(delegate()
            {
                CleanResult res = ProcessCleaner.CleanTargets(targets, _config, _recallQueue, true);
                _trayBusy = false;
                long freed = res.ActualFreedBytes > 0 ? res.ActualFreedBytes : res.ReclaimedEstimateBytes;
                string msg = string.Format("关闭 {0} 个软件，释放约 {1}；已加入待召回列表 ({2} 个)",
                    res.ClosedAppCount, NativeMethods.FormatBytes(freed), _recallQueue.Items.Count);
                ShowBalloon("一键清理完成", msg, ToolTipIcon.Info);
                UpdateTrayIndicator();
                if (_mainForm != null && !_mainForm.IsDisposed && _mainForm.Visible)
                {
                    _mainForm.BeginInvoke(new Action(delegate
                    {
                        _mainForm.SetStatusText(msg);
                        _mainForm.RefreshData();
                    }));
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void RunTrayRecall()
        {
            if (_trayBusy) return;
            List<RecallAppEntry> selected = new List<RecallAppEntry>();
            for (int i = 0; i < _recallQueue.Items.Count; i++)
            {
                if (_recallQueue.Items[i].SelectedForRecall)
                {
                    selected.Add(_recallQueue.Items[i]);
                }
            }
            if (selected.Count == 0) return;

            _trayBusy = true;
            ShowBalloon("正在一键召回", string.Format("正在依次启动 {0} 个已关闭的软件...", selected.Count), ToolTipIcon.Info);

            Thread worker = new Thread(delegate()
            {
                RecallResult res = ProcessCleaner.RecallApps(selected, _recallQueue, null);
                _trayBusy = false;
                string msg = string.Format("已启动 {0} 个软件", res.LaunchedCount);
                if (res.AlreadyRunningCount > 0) msg += string.Format("，{0} 个已在运行", res.AlreadyRunningCount);
                if (res.FailedCount > 0) msg += string.Format("，{0} 个失败", res.FailedCount);
                ShowBalloon("一键召回完成", msg, ToolTipIcon.Info);
                UpdateTrayIndicator();
                if (_mainForm != null && !_mainForm.IsDisposed && _mainForm.Visible)
                {
                    _mainForm.BeginInvoke(new Action(delegate
                    {
                        _mainForm.SetStatusText("召回完成：" + msg);
                        _mainForm.RefreshData();
                    }));
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void RestartAsAdmin()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Application.ExecutablePath;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                ExitApp();
            }
            catch
            {
            }
        }

        private void ExitApp()
        {
            if (_refreshTimer != null)
            {
                _refreshTimer.Stop();
                _refreshTimer.Dispose();
                _refreshTimer = null;
            }
            if (_mainForm != null && !_mainForm.IsDisposed)
            {
                _mainForm.SetAllowRealClose(true);
                _mainForm.Close();
                _mainForm.Dispose();
            }
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            if (_currentTrayIcon != null)
            {
                _currentTrayIcon.Dispose();
                _currentTrayIcon = null;
            }
            Application.Exit();
        }

        private class TrayDarkRenderer : ToolStripProfessionalRenderer
        {
            public TrayDarkRenderer() : base(new TrayDarkColors())
            {
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? Color.FromArgb(244, 244, 245) : Color.FromArgb(148, 163, 184);
                base.OnRenderItemText(e);
            }
        }

        private class TrayDarkColors : ProfessionalColorTable
        {
            public override Color MenuBorder { get { return Color.FromArgb(62, 62, 70); } }
            public override Color MenuItemBorder { get { return Color.FromArgb(72, 72, 82); } }
            public override Color MenuItemSelected { get { return Color.FromArgb(46, 56, 78); } }
            public override Color ToolStripDropDownBackground { get { return Color.FromArgb(32, 32, 36); } }
            public override Color ImageMarginGradientBegin { get { return Color.FromArgb(32, 32, 36); } }
            public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(32, 32, 36); } }
            public override Color ImageMarginGradientEnd { get { return Color.FromArgb(32, 32, 36); } }
            public override Color SeparatorDark { get { return Color.FromArgb(54, 54, 62); } }
            public override Color SeparatorLight { get { return Color.FromArgb(32, 32, 36); } }
        }
    }
}
