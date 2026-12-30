using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace TraySweep
{
    public class MainForm : Form
    {
        private enum FilterMode
        {
            All,
            ToClean,
            Kept,
            Heavy,
            Recall
        }

        // Theme palette (Windows 11 Dark)
        private static readonly Color BgRoot = Color.FromArgb(24, 24, 27);
        private static readonly Color BgCard = Color.FromArgb(34, 34, 38);
        private static readonly Color BgRowAlt = Color.FromArgb(28, 28, 32);
        private static readonly Color BgSelected = Color.FromArgb(46, 56, 78);
        private static readonly Color BorderColor = Color.FromArgb(52, 52, 60);
        private static readonly Color TextPrimary = Color.FromArgb(244, 244, 245);
        private static readonly Color TextMuted = Color.FromArgb(161, 161, 170);
        private static readonly Color AccentBlue = Color.FromArgb(37, 99, 235);
        private static readonly Color AccentBlueHover = Color.FromArgb(59, 130, 246);
        private static readonly Color AccentGreen = Color.FromArgb(5, 150, 105);
        private static readonly Color AccentGreenText = Color.FromArgb(74, 222, 128);
        private static readonly Color AccentOrangeText = Color.FromArgb(251, 146, 60);
        private static readonly Color AccentRed = Color.FromArgb(239, 68, 68);
        private static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);

        private AppConfig _config;
        private RecallQueue _recallQueue;
        private Action _onStateChanged;
        private Action _onRequestRestartAdmin;
        private Action<string, string, ToolTipIcon> _onShowBalloon;

        private List<AppGroupInfo> _allGroups;
        private FilterMode _filterMode;
        private bool _isBusy;
        private bool _allowRealClose;
        private bool _shownMinimizeTip;
        private bool _suppressCheckEvent;

        private Dictionary<string, Bitmap> _iconCache;
        private Bitmap _defaultAppIcon;

        // Controls
        private Panel _headerPanel;
        private Label _lblTitle;
        private Label _lblRamStats;
        private Panel _ramBarPanel;
        private uint _currentRamPct;
        private Label _lblSummary;
        private Button _btnClean;
        private Button _btnRecall;
        private Button _btnRefresh;

        private Panel _toolbarPanel;
        private Button _btnFilterAll;
        private Button _btnFilterClean;
        private Button _btnFilterKept;
        private Button _btnFilterHeavy;
        private Button _btnFilterRecall;
        private TextBox _txtSearch;
        private CheckBox _chkConfirm;
        private CheckBox _chkAutoStart;
        private CheckBox _chkShowSystem;

        private DataGridView _grid;
        private ContextMenuStrip _gridMenu;
        private Label _lblEmptyHint;

        private Panel _footerPanel;
        private Label _lblStatus;
        private Button _btnFooterPrimary;
        private Button _btnFooterSecondary;
        private Button _btnAdmin;
        private Button _btnHideToTray;

        public MainForm(
            AppConfig config,
            RecallQueue recallQueue,
            Action onStateChanged,
            Action onRequestRestartAdmin,
            Action<string, string, ToolTipIcon> onShowBalloon)
        {
            this._config = config;
            this._recallQueue = recallQueue;
            this._onStateChanged = onStateChanged;
            this._onRequestRestartAdmin = onRequestRestartAdmin;
            this._onShowBalloon = onShowBalloon;

            this._allGroups = new List<AppGroupInfo>();
            this._filterMode = FilterMode.All;
            this._iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            this._defaultAppIcon = CreateDefaultAppBitmap();

            InitializeUi();
            ApplyThemeIcon();
            RefreshData();
        }

        private void ApplyThemeIcon()
        {
            try
            {
                this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.EnableDarkTitleBar(this.Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_SHOW_EXISTING)
            {
                RestoreFromTray();
                return;
            }
            base.WndProc(ref m);
        }

        public void SetAllowRealClose(bool allow)
        {
            this._allowRealClose = allow;
        }

        public void RestoreFromTray()
        {
            if (!this.Visible)
            {
                this.Show();
            }
            if (this.WindowState == FormWindowState.Minimized)
            {
                this.WindowState = FormWindowState.Normal;
            }
            NativeMethods.ShowWindow(this.Handle, NativeMethods.SW_RESTORE);
            NativeMethods.SetForegroundWindow(this.Handle);
            this.Activate();
            RefreshData();
        }

        public void ShowRecallTab()
        {
            RestoreFromTray();
            SetFilterMode(FilterMode.Recall);
        }

        public void SetStatusText(string text)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<string>(SetStatusText), text);
                return;
            }
            _lblStatus.Text = text;
        }

        public void SyncSettingsFromConfig()
        {
            if (this.IsDisposed) return;
            _chkConfirm.Checked = _config.ConfirmBeforeClean;
            _chkAutoStart.Checked = AppConfig.IsAutoStartEnabled();
            _chkShowSystem.Checked = _config.ShowSystemProcesses;
        }

        private void InitializeUi()
        {
            this.Text = "AI 内存一键清理助手";
            this.Size = new Size(980, 660);
            this.MinimumSize = new Size(820, 520);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = BgRoot;
            this.ForeColor = TextPrimary;
            this.Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular);
            this.DoubleBuffered = true;

            // --- Header Panel ---
            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Top;
            _headerPanel.Height = 104;
            _headerPanel.BackColor = BgCard;
            _headerPanel.Padding = new Padding(18, 12, 18, 10);
            _headerPanel.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(BorderColor, 1))
                {
                    e.Graphics.DrawLine(pen, 0, _headerPanel.Height - 1, _headerPanel.Width, _headerPanel.Height - 1);
                }
            };

            _lblTitle = new Label();
            _lblTitle.Text = "AI 内存一键清理助手";
            _lblTitle.Font = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold);
            _lblTitle.ForeColor = TextPrimary;
            _lblTitle.AutoSize = true;
            _lblTitle.Location = new Point(18, 10);

            _lblRamStats = new Label();
            _lblRamStats.Text = "系统内存: 读取中...";
            _lblRamStats.Font = new Font("Microsoft YaHei UI", 9.0f, FontStyle.Regular);
            _lblRamStats.ForeColor = TextMuted;
            _lblRamStats.AutoSize = true;
            _lblRamStats.Location = new Point(18, 40);

            _ramBarPanel = new Panel();
            _ramBarPanel.Location = new Point(18, 62);
            _ramBarPanel.Size = new Size(440, 10);
            _ramBarPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _ramBarPanel.Paint += RamBarPanel_Paint;

            _lblSummary = new Label();
            _lblSummary.Text = "正在扫描后台软件...";
            _lblSummary.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            _lblSummary.ForeColor = Color.FromArgb(200, 200, 210);
            _lblSummary.AutoSize = true;
            _lblSummary.Location = new Point(18, 78);

            // Right side header buttons (flow right-to-left anchored)
            FlowLayoutPanel actionFlow = new FlowLayoutPanel();
            actionFlow.Dock = DockStyle.Right;
            actionFlow.FlowDirection = FlowDirection.RightToLeft;
            actionFlow.WrapContents = false;
            actionFlow.AutoSize = true;
            actionFlow.Padding = new Padding(0, 16, 0, 0);
            actionFlow.BackColor = Color.Transparent;

            _btnRefresh = CreateStyledButton("刷新", Color.FromArgb(52, 52, 60), TextPrimary, 70, 42);
            _btnRefresh.Margin = new Padding(8, 0, 0, 0);
            _btnRefresh.Click += delegate { RefreshData(); };

            _btnRecall = CreateStyledButton("一键召回 (0)", AccentGreen, Color.White, 136, 42);
            _btnRecall.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _btnRecall.Margin = new Padding(8, 0, 0, 0);
            _btnRecall.Click += delegate { TriggerRecallSelected(); };

            _btnClean = CreateStyledButton("一键清理后台", AccentBlue, Color.White, 144, 42);
            _btnClean.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            _btnClean.Margin = new Padding(0, 0, 0, 0);
            _btnClean.Click += delegate { TriggerCleanAll(); };

            actionFlow.Controls.Add(_btnRefresh);
            actionFlow.Controls.Add(_btnRecall);
            actionFlow.Controls.Add(_btnClean);

            _headerPanel.Controls.Add(_lblTitle);
            _headerPanel.Controls.Add(_lblRamStats);
            _headerPanel.Controls.Add(_ramBarPanel);
            _headerPanel.Controls.Add(_lblSummary);
            _headerPanel.Controls.Add(actionFlow);

            // --- Toolbar Panel ---
            _toolbarPanel = new Panel();
            _toolbarPanel.Dock = DockStyle.Top;
            _toolbarPanel.Height = 46;
            _toolbarPanel.BackColor = BgRoot;
            _toolbarPanel.Padding = new Padding(16, 8, 16, 6);

            FlowLayoutPanel filterFlow = new FlowLayoutPanel();
            filterFlow.Dock = DockStyle.Left;
            filterFlow.WrapContents = false;
            filterFlow.AutoSize = true;
            filterFlow.BackColor = Color.Transparent;

            _btnFilterAll = CreateFilterButton("全部", FilterMode.All, 58);
            _btnFilterClean = CreateFilterButton("待清理", FilterMode.ToClean, 68);
            _btnFilterKept = CreateFilterButton("已保留", FilterMode.Kept, 68);
            _btnFilterHeavy = CreateFilterButton("高占用 >100M", FilterMode.Heavy, 102);
            _btnFilterRecall = CreateFilterButton("待召回 (0)", FilterMode.Recall, 98);

            filterFlow.Controls.Add(_btnFilterAll);
            filterFlow.Controls.Add(_btnFilterClean);
            filterFlow.Controls.Add(_btnFilterKept);
            filterFlow.Controls.Add(_btnFilterHeavy);
            filterFlow.Controls.Add(_btnFilterRecall);

            FlowLayoutPanel rightTools = new FlowLayoutPanel();
            rightTools.Dock = DockStyle.Right;
            rightTools.FlowDirection = FlowDirection.RightToLeft;
            rightTools.WrapContents = false;
            rightTools.AutoSize = true;
            rightTools.BackColor = Color.Transparent;

            _chkShowSystem = CreateCheckBox("系统进程");
            _chkShowSystem.Checked = _config.ShowSystemProcesses;
            _chkShowSystem.CheckedChanged += delegate
            {
                _config.ShowSystemProcesses = _chkShowSystem.Checked;
                _config.Save();
                RefreshData();
            };

            _chkAutoStart = CreateCheckBox("开机自启");
            _chkAutoStart.Checked = AppConfig.IsAutoStartEnabled();
            _chkAutoStart.CheckedChanged += delegate
            {
                AppConfig.SetAutoStart(_chkAutoStart.Checked);
                if (_onStateChanged != null) _onStateChanged();
            };

            _chkConfirm = CreateCheckBox("清理前确认");
            _chkConfirm.Checked = _config.ConfirmBeforeClean;
            _chkConfirm.CheckedChanged += delegate
            {
                _config.ConfirmBeforeClean = _chkConfirm.Checked;
                _config.Save();
                if (_onStateChanged != null) _onStateChanged();
            };

            _txtSearch = new TextBox();
            _txtSearch.Width = 150;
            _txtSearch.BackColor = BgCard;
            _txtSearch.ForeColor = TextPrimary;
            _txtSearch.BorderStyle = BorderStyle.FixedSingle;
            _txtSearch.Margin = new Padding(0, 3, 10, 0);
            _txtSearch.Font = new Font("Microsoft YaHei UI", 9.0f);
            _txtSearch.TextChanged += delegate { PopulateGrid(); };

            Label lblSearch = new Label();
            lblSearch.Text = "搜索:";
            lblSearch.ForeColor = TextMuted;
            lblSearch.AutoSize = true;
            lblSearch.Margin = new Padding(0, 6, 4, 0);

            rightTools.Controls.Add(_chkShowSystem);
            rightTools.Controls.Add(_chkAutoStart);
            rightTools.Controls.Add(_chkConfirm);
            rightTools.Controls.Add(_txtSearch);
            rightTools.Controls.Add(lblSearch);

            _toolbarPanel.Controls.Add(filterFlow);
            _toolbarPanel.Controls.Add(rightTools);

            // --- Footer Panel ---
            _footerPanel = new Panel();
            _footerPanel.Dock = DockStyle.Bottom;
            _footerPanel.Height = 46;
            _footerPanel.BackColor = BgCard;
            _footerPanel.Padding = new Padding(16, 8, 16, 8);
            _footerPanel.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(BorderColor, 1))
                {
                    e.Graphics.DrawLine(pen, 0, 0, _footerPanel.Width, 0);
                }
            };

            _lblStatus = new Label();
            _lblStatus.Text = "就绪 · 勾选【保留】的软件在一键清理时不会被关闭，设置自动保存";
            _lblStatus.ForeColor = TextMuted;
            _lblStatus.AutoSize = false;
            _lblStatus.AutoEllipsis = true;
            _lblStatus.Dock = DockStyle.Fill;
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;

            FlowLayoutPanel footerBtns = new FlowLayoutPanel();
            footerBtns.Dock = DockStyle.Right;
            footerBtns.FlowDirection = FlowDirection.RightToLeft;
            footerBtns.WrapContents = false;
            footerBtns.AutoSize = true;
            footerBtns.BackColor = Color.Transparent;

            _btnHideToTray = CreateStyledButton("最小化到托盘", Color.FromArgb(52, 52, 60), TextPrimary, 108, 30);
            _btnHideToTray.Margin = new Padding(6, 0, 0, 0);
            _btnHideToTray.Click += delegate { HideToTray(); };

            _btnAdmin = CreateStyledButton("管理员模式", Color.FromArgb(66, 56, 36), Color.FromArgb(253, 224, 71), 94, 30);
            _btnAdmin.Margin = new Padding(6, 0, 0, 0);
            _btnAdmin.Visible = !NativeMethods.IsRunAsAdmin();
            _btnAdmin.Click += delegate
            {
                if (_onRequestRestartAdmin != null) _onRequestRestartAdmin();
            };

            _btnFooterSecondary = CreateStyledButton("恢复默认建议", Color.FromArgb(44, 44, 52), TextPrimary, 106, 30);
            _btnFooterSecondary.Margin = new Padding(6, 0, 0, 0);
            _btnFooterSecondary.Click += BtnFooterSecondary_Click;

            _btnFooterPrimary = CreateStyledButton("全部保留", Color.FromArgb(44, 44, 52), TextPrimary, 82, 30);
            _btnFooterPrimary.Margin = new Padding(0, 0, 0, 0);
            _btnFooterPrimary.Click += BtnFooterPrimary_Click;

            footerBtns.Controls.Add(_btnHideToTray);
            footerBtns.Controls.Add(_btnAdmin);
            footerBtns.Controls.Add(_btnFooterSecondary);
            footerBtns.Controls.Add(_btnFooterPrimary);

            _footerPanel.Controls.Add(_lblStatus);
            _footerPanel.Controls.Add(footerBtns);

            // --- Center Grid Container ---
            Panel gridContainer = new Panel();
            gridContainer.Dock = DockStyle.Fill;
            gridContainer.Padding = new Padding(16, 2, 16, 10);
            gridContainer.BackColor = BgRoot;

            _grid = new DataGridView();
            _grid.Dock = DockStyle.Fill;
            _grid.BackgroundColor = Color.FromArgb(26, 26, 30);
            _grid.BorderStyle = BorderStyle.None;
            _grid.GridColor = Color.FromArgb(42, 42, 48);
            _grid.RowHeadersVisible = false;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.RowTemplate.Height = 36;
            _grid.EnableHeadersVisualStyles = false;
            _grid.ColumnHeadersHeight = 34;
            _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            _grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            _grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(36, 36, 42);
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = TextMuted;
            _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(36, 36, 42);
            _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            _grid.DefaultCellStyle.BackColor = Color.FromArgb(26, 26, 30);
            _grid.DefaultCellStyle.ForeColor = TextPrimary;
            _grid.DefaultCellStyle.SelectionBackColor = BgSelected;
            _grid.DefaultCellStyle.SelectionForeColor = TextPrimary;
            _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            _grid.AlternatingRowsDefaultCellStyle.BackColor = BgRowAlt;

            // Enable DoubleBuffered via reflection to eliminate scroll flicker
            PropertyInfo pi = typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
            if (pi != null)
            {
                pi.SetValue(_grid, true, null);
            }

            _grid.CurrentCellDirtyStateChanged += Grid_CurrentCellDirtyStateChanged;
            _grid.CellValueChanged += Grid_CellValueChanged;
            _grid.CellMouseDown += Grid_CellMouseDown;

            _gridMenu = new ContextMenuStrip();
            _gridMenu.BackColor = BgCard;
            _gridMenu.ForeColor = TextPrimary;
            _gridMenu.Renderer = new DarkMenuRenderer();
            _grid.ContextMenuStrip = _gridMenu;

            _lblEmptyHint = new Label();
            _lblEmptyHint.Text = "当前没有符合条件的软件";
            _lblEmptyHint.ForeColor = TextMuted;
            _lblEmptyHint.Font = new Font("Microsoft YaHei UI", 10.0f, FontStyle.Regular);
            _lblEmptyHint.TextAlign = ContentAlignment.MiddleCenter;
            _lblEmptyHint.Dock = DockStyle.Fill;
            _lblEmptyHint.BackColor = Color.FromArgb(26, 26, 30);
            _lblEmptyHint.Visible = false;

            gridContainer.Controls.Add(_lblEmptyHint);
            gridContainer.Controls.Add(_grid);

            this.Controls.Add(gridContainer);
            this.Controls.Add(_toolbarPanel);
            this.Controls.Add(_headerPanel);
            this.Controls.Add(_footerPanel);

            UpdateFilterButtonStyles();
            ConfigureGridColumnsForMode();
        }

        private Button CreateStyledButton(string text, Color bg, Color fg, int width, int height)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Size = new Size(width, height);
            btn.BackColor = bg;
            btn.ForeColor = fg;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        private Button CreateFilterButton(string text, FilterMode mode, int width)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Size = new Size(width, 28);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = BorderColor;
            btn.Cursor = Cursors.Hand;
            btn.Margin = new Padding(0, 1, 5, 0);
            btn.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            btn.Click += delegate { SetFilterMode(mode); };
            return btn;
        }

        private CheckBox CreateCheckBox(string text)
        {
            CheckBox chk = new CheckBox();
            chk.Text = text;
            chk.AutoSize = true;
            chk.ForeColor = TextMuted;
            chk.Margin = new Padding(0, 5, 10, 0);
            chk.Cursor = Cursors.Hand;
            chk.Font = new Font("Microsoft YaHei UI", 8.5f);
            return chk;
        }

        private void RamBarPanel_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _ramBarPanel.Width;
            int h = _ramBarPanel.Height;
            if (w <= 0 || h <= 0) return;

            using (GraphicsPath track = CreateRoundPath(new Rectangle(0, 0, w - 1, h - 1), 4))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(52, 52, 62)))
            {
                g.FillPath(tb, track);
            }

            int fillW = (int)Math.Round((w - 1) * Math.Min(100u, _currentRamPct) / 100.0);
            if (fillW > 2)
            {
                Color barColor;
                if (_currentRamPct < 65) barColor = Color.FromArgb(34, 197, 94);
                else if (_currentRamPct < 83) barColor = AccentAmber;
                else barColor = AccentRed;

                using (GraphicsPath fill = CreateRoundPath(new Rectangle(0, 0, fillW, h - 1), 4))
                using (SolidBrush fb = new SolidBrush(barColor))
                {
                    g.FillPath(fb, fill);
                }
            }
        }

        private static GraphicsPath CreateRoundPath(Rectangle rect, int radius)
        {
            int d = radius * 2;
            if (rect.Width < d) d = Math.Max(2, rect.Width);
            if (rect.Height < d) d = Math.Max(2, rect.Height);
            GraphicsPath p = new GraphicsPath();
            p.AddArc(rect.X, rect.Y, d, d, 180, 90);
            p.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            p.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            p.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private void SetFilterMode(FilterMode mode)
        {
            bool changedModeType = (_filterMode == FilterMode.Recall) != (mode == FilterMode.Recall);
            _filterMode = mode;
            UpdateFilterButtonStyles();
            if (changedModeType)
            {
                ConfigureGridColumnsForMode();
            }
            UpdateFooterButtonsForMode();
            PopulateGrid();
        }

        private void UpdateFilterButtonStyles()
        {
            StyleFilterBtn(_btnFilterAll, _filterMode == FilterMode.All, AccentBlue);
            StyleFilterBtn(_btnFilterClean, _filterMode == FilterMode.ToClean, Color.FromArgb(234, 88, 12));
            StyleFilterBtn(_btnFilterKept, _filterMode == FilterMode.Kept, AccentGreen);
            StyleFilterBtn(_btnFilterHeavy, _filterMode == FilterMode.Heavy, Color.FromArgb(124, 58, 237));
            StyleFilterBtn(_btnFilterRecall, _filterMode == FilterMode.Recall, AccentGreen);

            int recallCount = _recallQueue.Items.Count;
            _btnFilterRecall.Text = string.Format("待召回 ({0})", recallCount);
            if (recallCount > 0 && _filterMode != FilterMode.Recall)
            {
                _btnFilterRecall.ForeColor = AccentGreenText;
                _btnFilterRecall.FlatAppearance.BorderColor = Color.FromArgb(22, 101, 52);
            }
        }

        private void StyleFilterBtn(Button btn, bool active, Color activeColor)
        {
            if (active)
            {
                btn.BackColor = activeColor;
                btn.ForeColor = Color.White;
                btn.FlatAppearance.BorderColor = activeColor;
            }
            else
            {
                btn.BackColor = BgCard;
                btn.ForeColor = TextMuted;
                btn.FlatAppearance.BorderColor = BorderColor;
            }
        }

        private void UpdateFooterButtonsForMode()
        {
            if (_filterMode == FilterMode.Recall)
            {
                _btnFooterPrimary.Text = "全部勾选";
                _btnFooterSecondary.Text = "清空召回列表";
                _btnFooterSecondary.Width = 106;
            }
            else
            {
                _btnFooterPrimary.Text = "全部保留";
                _btnFooterSecondary.Text = "恢复默认建议";
                _btnFooterSecondary.Width = 106;
            }
        }

        private void ConfigureGridColumnsForMode()
        {
            _grid.Columns.Clear();

            if (_filterMode == FilterMode.Recall)
            {
                DataGridViewCheckBoxColumn colCheck = new DataGridViewCheckBoxColumn();
                colCheck.Name = "RecallCheck";
                colCheck.HeaderText = "召回";
                colCheck.Width = 54;
                colCheck.Resizable = DataGridViewTriState.False;
                _grid.Columns.Add(colCheck);

                DataGridViewImageColumn colIcon = new DataGridViewImageColumn();
                colIcon.Name = "Icon";
                colIcon.HeaderText = "";
                colIcon.Width = 34;
                colIcon.ImageLayout = DataGridViewImageCellLayout.Zoom;
                colIcon.Resizable = DataGridViewTriState.False;
                _grid.Columns.Add(colIcon);

                DataGridViewTextBoxColumn colName = new DataGridViewTextBoxColumn();
                colName.Name = "DisplayName";
                colName.HeaderText = "软件名称";
                colName.Width = 210;
                colName.ReadOnly = true;
                _grid.Columns.Add(colName);

                DataGridViewTextBoxColumn colState = new DataGridViewTextBoxColumn();
                colState.Name = "State";
                colState.HeaderText = "状态";
                colState.Width = 84;
                colState.ReadOnly = true;
                _grid.Columns.Add(colState);

                DataGridViewTextBoxColumn colMem = new DataGridViewTextBoxColumn();
                colMem.Name = "FreedMem";
                colMem.HeaderText = "关闭前占用";
                colMem.Width = 100;
                colMem.ReadOnly = true;
                colMem.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                _grid.Columns.Add(colMem);

                DataGridViewTextBoxColumn colTime = new DataGridViewTextBoxColumn();
                colTime.Name = "ClosedTime";
                colTime.HeaderText = "关闭时间";
                colTime.Width = 86;
                colTime.ReadOnly = true;
                colTime.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                _grid.Columns.Add(colTime);

                DataGridViewTextBoxColumn colPath = new DataGridViewTextBoxColumn();
                colPath.Name = "ExePath";
                colPath.HeaderText = "启动路径";
                colPath.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                colPath.ReadOnly = true;
                _grid.Columns.Add(colPath);
            }
            else
            {
                DataGridViewCheckBoxColumn colKeep = new DataGridViewCheckBoxColumn();
                colKeep.Name = "KeepCheck";
                colKeep.HeaderText = "保留";
                colKeep.Width = 54;
                colKeep.Resizable = DataGridViewTriState.False;
                _grid.Columns.Add(colKeep);

                DataGridViewImageColumn colIcon = new DataGridViewImageColumn();
                colIcon.Name = "Icon";
                colIcon.HeaderText = "";
                colIcon.Width = 34;
                colIcon.ImageLayout = DataGridViewImageCellLayout.Zoom;
                colIcon.Resizable = DataGridViewTriState.False;
                _grid.Columns.Add(colIcon);

                DataGridViewTextBoxColumn colName = new DataGridViewTextBoxColumn();
                colName.Name = "DisplayName";
                colName.HeaderText = "软件名称";
                colName.Width = 225;
                colName.ReadOnly = true;
                _grid.Columns.Add(colName);

                DataGridViewTextBoxColumn colAction = new DataGridViewTextBoxColumn();
                colAction.Name = "Action";
                colAction.HeaderText = "清理动作";
                colAction.Width = 84;
                colAction.ReadOnly = true;
                _grid.Columns.Add(colAction);

                DataGridViewTextBoxColumn colMem = new DataGridViewTextBoxColumn();
                colMem.Name = "Memory";
                colMem.HeaderText = "内存占用";
                colMem.Width = 104;
                colMem.ReadOnly = true;
                colMem.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                _grid.Columns.Add(colMem);

                DataGridViewTextBoxColumn colCat = new DataGridViewTextBoxColumn();
                colCat.Name = "Category";
                colCat.HeaderText = "分类";
                colCat.Width = 112;
                colCat.ReadOnly = true;
                _grid.Columns.Add(colCat);

                DataGridViewTextBoxColumn colProcs = new DataGridViewTextBoxColumn();
                colProcs.Name = "Processes";
                colProcs.HeaderText = "包含进程";
                colProcs.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                colProcs.ReadOnly = true;
                _grid.Columns.Add(colProcs);
            }
        }

        public void RefreshData()
        {
            if (this.IsDisposed || _isBusy) return;
            _allGroups = ProcessScanner.Scan(_config);
            UpdateHeaderMetrics();
            PopulateGrid();
            if (_onStateChanged != null) _onStateChanged();
        }

        private void UpdateHeaderMetrics()
        {
            SystemMemoryInfo mem = NativeMethods.GetSystemMemoryInfo();
            _currentRamPct = mem.MemoryLoadPercent;
            double totalGb = mem.TotalBytes / (1024.0 * 1024.0 * 1024.0);
            double usedGb = mem.UsedBytes / (1024.0 * 1024.0 * 1024.0);
            double availGb = mem.AvailableBytes / (1024.0 * 1024.0 * 1024.0);

            _lblRamStats.Text = string.Format(
                "系统内存: {0:0.0} / {1:0.0} GB ({2}%)  ·  当前可用: {3:0.0} GB{4}",
                usedGb, totalGb, mem.MemoryLoadPercent, availGb,
                NativeMethods.IsRunAsAdmin() ? "  ·  [管理员]" : "");
            _ramBarPanel.Invalidate();

            int keptCount = 0;
            int cleanCount = 0;
            long cleanBytes = 0;
            for (int i = 0; i < _allGroups.Count; i++)
            {
                if (_allGroups[i].IsKept)
                {
                    keptCount++;
                }
                else
                {
                    cleanCount++;
                    cleanBytes += _allGroups[i].WorkingSetBytes;
                }
            }

            int recallTotal = _recallQueue.Items.Count;
            int recallSelected = _recallQueue.SelectedCount;

            _lblSummary.Text = string.Format(
                "已保留: {0} 个  ·  待清理: {1} 个 (预计释放 {2})  ·  待召回: {3} 个",
                keptCount, cleanCount, NativeMethods.FormatBytes(cleanBytes), recallTotal);

            _btnClean.Text = cleanCount > 0 ? string.Format("一键清理 ({0})", cleanCount) : "一键清理后台";
            _btnClean.Enabled = !_isBusy && cleanCount > 0;
            _btnClean.BackColor = (_btnClean.Enabled) ? AccentBlue : Color.FromArgb(56, 62, 74);

            _btnRecall.Text = string.Format("一键召回 ({0})", recallSelected);
            _btnRecall.Enabled = !_isBusy && recallSelected > 0;
            _btnRecall.BackColor = (_btnRecall.Enabled) ? AccentGreen : Color.FromArgb(52, 58, 56);

            UpdateFilterButtonStyles();
        }

        private void PopulateGrid()
        {
            _suppressCheckEvent = true;
            try
            {
                _grid.SuspendLayout();
                _grid.Rows.Clear();
                string search = _txtSearch.Text.Trim().ToLowerInvariant();

                if (_filterMode == FilterMode.Recall)
                {
                    int shown = 0;
                    for (int i = 0; i < _recallQueue.Items.Count; i++)
                    {
                        RecallAppEntry entry = _recallQueue.Items[i];
                        if (!string.IsNullOrEmpty(search))
                        {
                            bool hit = (entry.DisplayName != null && entry.DisplayName.ToLowerInvariant().Contains(search)) ||
                                       (entry.ExePath != null && entry.ExePath.ToLowerInvariant().Contains(search));
                            if (!hit) continue;
                        }

                        Bitmap iconBmp = GetAppIconBitmap(entry.ExePath);
                        int rowIndex = _grid.Rows.Add(
                            entry.SelectedForRecall,
                            iconBmp,
                            entry.DisplayName,
                            "待召回",
                            NativeMethods.FormatBytes(entry.FreedBytes),
                            entry.ClosedAtText,
                            entry.ExePath);

                        DataGridViewRow row = _grid.Rows[rowIndex];
                        row.Tag = entry;
                        row.Cells["State"].Style.ForeColor = AccentGreenText;
                        row.Cells["ClosedTime"].Style.ForeColor = TextMuted;
                        row.Cells["ExePath"].Style.ForeColor = TextMuted;
                        row.Cells["FreedMem"].Style.ForeColor = TextPrimary;
                        shown++;
                    }
                    _lblEmptyHint.Text = "暂无待召回的软件 — 执行一键清理后，关闭的软件会自动记录在这里";
                    _lblEmptyHint.Visible = (shown == 0);
                }
                else
                {
                    int shown = 0;
                    for (int i = 0; i < _allGroups.Count; i++)
                    {
                        AppGroupInfo g = _allGroups[i];
                        if (_filterMode == FilterMode.ToClean && g.IsKept) continue;
                        if (_filterMode == FilterMode.Kept && !g.IsKept) continue;
                        if (_filterMode == FilterMode.Heavy && g.WorkingSetBytes < 100L * 1024L * 1024L) continue;

                        if (!string.IsNullOrEmpty(search))
                        {
                            bool hit = g.DisplayName.ToLowerInvariant().Contains(search) ||
                                       g.AppKey.ToLowerInvariant().Contains(search) ||
                                       string.Join(" ", g.ProcessNames.ToArray()).ToLowerInvariant().Contains(search);
                            if (!hit) continue;
                        }

                        string nameText = g.ProcessIds.Count > 1
                            ? string.Format("{0} ({1})", g.DisplayName, g.ProcessIds.Count)
                            : g.DisplayName;
                        string actionText = g.IsKept ? "保留" : "将清理";
                        string catText = g.IsElevated ? (g.Category + " [提权]") : g.Category;
                        string procText = string.Join(", ", g.ProcessNames.ToArray());

                        Bitmap iconBmp = GetAppIconBitmap(g.MainExePath);
                        int rowIndex = _grid.Rows.Add(
                            g.IsKept,
                            iconBmp,
                            nameText,
                            actionText,
                            NativeMethods.FormatBytes(g.WorkingSetBytes),
                            catText,
                            procText);

                        DataGridViewRow row = _grid.Rows[rowIndex];
                        row.Tag = g;
                        ApplyRowActionStyle(row, g.IsKept);
                        row.Cells["Category"].Style.ForeColor = g.IsElevated ? Color.FromArgb(253, 224, 71) : TextMuted;
                        row.Cells["Processes"].Style.ForeColor = TextMuted;
                        if (g.WorkingSetBytes >= 500L * 1024L * 1024L)
                        {
                            row.Cells["Memory"].Style.ForeColor = Color.FromArgb(252, 165, 165);
                            row.Cells["Memory"].Style.Font = new Font(this.Font, FontStyle.Bold);
                        }
                        shown++;
                    }
                    _lblEmptyHint.Text = "当前筛选下没有软件";
                    _lblEmptyHint.Visible = (shown == 0);
                }
            }
            finally
            {
                _grid.ResumeLayout();
                _suppressCheckEvent = false;
            }
        }

        private void ApplyRowActionStyle(DataGridViewRow row, bool isKept)
        {
            if (isKept)
            {
                row.Cells["Action"].Value = "保留";
                row.Cells["Action"].Style.ForeColor = AccentGreenText;
                row.Cells["Action"].Style.Font = new Font(this.Font, FontStyle.Regular);
            }
            else
            {
                row.Cells["Action"].Value = "将清理";
                row.Cells["Action"].Style.ForeColor = AccentOrangeText;
                row.Cells["Action"].Style.Font = new Font(this.Font, FontStyle.Bold);
            }
        }

        private Bitmap GetAppIconBitmap(string exePath)
        {
            if (string.IsNullOrEmpty(exePath))
            {
                return _defaultAppIcon;
            }
            Bitmap cached;
            if (_iconCache.TryGetValue(exePath, out cached))
            {
                return cached;
            }
            try
            {
                if (File.Exists(exePath))
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(exePath))
                    {
                        if (ico != null)
                        {
                            Bitmap bmp = new Bitmap(ico.ToBitmap(), new Size(20, 20));
                            _iconCache[exePath] = bmp;
                            return bmp;
                        }
                    }
                }
            }
            catch
            {
            }
            _iconCache[exePath] = _defaultAppIcon;
            return _defaultAppIcon;
        }

        private Bitmap CreateDefaultAppBitmap()
        {
            Bitmap bmp = new Bitmap(20, 20);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (GraphicsPath p = CreateRoundPath(new Rectangle(2, 2, 15, 15), 4))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(68, 72, 86)))
                {
                    g.FillPath(b, p);
                }
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(148, 163, 184)))
                {
                    g.FillEllipse(dot, 7, 7, 5, 5);
                }
            }
            return bmp;
        }

        private void Grid_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (_grid.IsCurrentCellDirty)
            {
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        }

        private void Grid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_suppressCheckEvent || e.RowIndex < 0) return;
            DataGridViewRow row = _grid.Rows[e.RowIndex];

            if (_filterMode == FilterMode.Recall && e.ColumnIndex == 0)
            {
                RecallAppEntry entry = row.Tag as RecallAppEntry;
                if (entry != null)
                {
                    object val = row.Cells[0].Value;
                    entry.SelectedForRecall = (val is bool) && (bool)val;
                    _recallQueue.Save();
                    UpdateHeaderMetrics();
                    if (_onStateChanged != null) _onStateChanged();
                }
            }
            else if (_filterMode != FilterMode.Recall && e.ColumnIndex == 0)
            {
                AppGroupInfo g = row.Tag as AppGroupInfo;
                if (g != null)
                {
                    object val = row.Cells[0].Value;
                    bool keep = (val is bool) && (bool)val;
                    g.IsKept = keep;
                    _config.SetUserKeep(g.AppKey, keep);
                    ApplyRowActionStyle(row, keep);
                    UpdateHeaderMetrics();
                    SetStatusText(string.Format("已将【{0}】设为{1}（已自动保存）", g.DisplayName, keep ? "保留不关闭" : "一键清理对象"));
                    if (_onStateChanged != null) _onStateChanged();
                }
            }
        }

        private void Grid_CellMouseDown(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
            _grid.ClearSelection();
            _grid.Rows[e.RowIndex].Selected = true;
            DataGridViewRow row = _grid.Rows[e.RowIndex];

            _gridMenu.Items.Clear();
            if (_filterMode == FilterMode.Recall)
            {
                RecallAppEntry entry = row.Tag as RecallAppEntry;
                if (entry == null) return;

                ToolStripMenuItem itemRecallOne = new ToolStripMenuItem("立即召回此软件");
                itemRecallOne.Click += delegate
                {
                    TriggerRecallList(new List<RecallAppEntry>() { entry });
                };
                ToolStripMenuItem itemRemove = new ToolStripMenuItem("从待召回列表移除");
                itemRemove.Click += delegate
                {
                    _recallQueue.RemoveKeys(new string[] { entry.AppKey });
                    UpdateHeaderMetrics();
                    PopulateGrid();
                    if (_onStateChanged != null) _onStateChanged();
                };
                ToolStripMenuItem itemOpenDir = new ToolStripMenuItem("打开所在文件夹");
                itemOpenDir.Enabled = !string.IsNullOrEmpty(entry.ExePath) && File.Exists(entry.ExePath);
                itemOpenDir.Click += delegate { OpenFolderSelect(entry.ExePath); };

                _gridMenu.Items.Add(itemRecallOne);
                _gridMenu.Items.Add(itemRemove);
                _gridMenu.Items.Add(new ToolStripSeparator());
                _gridMenu.Items.Add(itemOpenDir);
            }
            else
            {
                AppGroupInfo g = row.Tag as AppGroupInfo;
                if (g == null) return;

                ToolStripMenuItem itemToggle = new ToolStripMenuItem(g.IsKept ? "改为【一键清理】" : "改为【保留不关闭】");
                itemToggle.Click += delegate
                {
                    bool newKeep = !g.IsKept;
                    g.IsKept = newKeep;
                    _config.SetUserKeep(g.AppKey, newKeep);
                    _suppressCheckEvent = true;
                    row.Cells[0].Value = newKeep;
                    _suppressCheckEvent = false;
                    ApplyRowActionStyle(row, newKeep);
                    UpdateHeaderMetrics();
                    if (_onStateChanged != null) _onStateChanged();
                };

                ToolStripMenuItem itemKillOne = new ToolStripMenuItem("立即单独关闭此软件（加入待召回）");
                itemKillOne.Click += delegate
                {
                    ExecuteClean(new List<AppGroupInfo>() { g }, false);
                };

                ToolStripMenuItem itemOpenDir = new ToolStripMenuItem("打开所在文件夹");
                itemOpenDir.Enabled = !string.IsNullOrEmpty(g.MainExePath) && File.Exists(g.MainExePath);
                itemOpenDir.Click += delegate { OpenFolderSelect(g.MainExePath); };

                _gridMenu.Items.Add(itemToggle);
                _gridMenu.Items.Add(itemKillOne);
                _gridMenu.Items.Add(new ToolStripSeparator());
                _gridMenu.Items.Add(itemOpenDir);
            }
        }

        private void OpenFolderSelect(string filePath)
        {
            try
            {
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    Process.Start("explorer.exe", "/select,\"" + filePath + "\"");
                }
            }
            catch
            {
            }
        }

        private void BtnFooterPrimary_Click(object sender, EventArgs e)
        {
            if (_filterMode == FilterMode.Recall)
            {
                for (int i = 0; i < _recallQueue.Items.Count; i++)
                {
                    _recallQueue.Items[i].SelectedForRecall = true;
                }
                _recallQueue.Save();
                UpdateHeaderMetrics();
                PopulateGrid();
                if (_onStateChanged != null) _onStateChanged();
            }
            else
            {
                for (int i = 0; i < _allGroups.Count; i++)
                {
                    _allGroups[i].IsKept = true;
                    _config.SetUserKeep(_allGroups[i].AppKey, true);
                }
                UpdateHeaderMetrics();
                PopulateGrid();
                SetStatusText("已将当前所有软件设为保留");
                if (_onStateChanged != null) _onStateChanged();
            }
        }

        private void BtnFooterSecondary_Click(object sender, EventArgs e)
        {
            if (_filterMode == FilterMode.Recall)
            {
                if (_recallQueue.Items.Count == 0) return;
                DialogResult dr = MessageBox.Show(
                    this,
                    "确定要清空【待召回】列表吗？（不会影响已运行的软件）",
                    "清空确认",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (dr == DialogResult.Yes)
                {
                    _recallQueue.Clear();
                    UpdateHeaderMetrics();
                    PopulateGrid();
                    SetStatusText("已清空待召回列表");
                    if (_onStateChanged != null) _onStateChanged();
                }
            }
            else
            {
                DialogResult dr = MessageBox.Show(
                    this,
                    "确定恢复默认的保留/清理建议吗？您的自定义勾选将被重置。",
                    "恢复默认建议",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (dr == DialogResult.Yes)
                {
                    _config.ResetDefaults();
                    RefreshData();
                    SetStatusText("已恢复默认安全建议（系统、驱动、代理、输入法及 AI 工具默认保留）");
                }
            }
        }

        public void TriggerCleanAll()
        {
            if (_isBusy) return;
            _allGroups = ProcessScanner.Scan(_config);
            List<AppGroupInfo> targets = new List<AppGroupInfo>();
            for (int i = 0; i < _allGroups.Count; i++)
            {
                if (!_allGroups[i].IsKept)
                {
                    targets.Add(_allGroups[i]);
                }
            }
            if (targets.Count == 0)
            {
                SetStatusText("没有待清理的软件（全部已保留）");
                if (_onShowBalloon != null)
                {
                    _onShowBalloon("无需清理", "当前所有后台软件都已设为保留", ToolTipIcon.Info);
                }
                return;
            }
            ExecuteClean(targets, _config.ConfirmBeforeClean);
        }

        private void ExecuteClean(List<AppGroupInfo> targets, bool showConfirm)
        {
            if (_isBusy || targets.Count == 0) return;

            if (showConfirm)
            {
                bool dontAskAgain;
                if (!ShowCleanConfirmDialog(targets, out dontAskAgain))
                {
                    return;
                }
                if (dontAskAgain)
                {
                    _config.ConfirmBeforeClean = false;
                    _config.Save();
                    _chkConfirm.Checked = false;
                }
            }

            SetBusy(true, string.Format("正在清理 {0} 个后台软件...", targets.Count));

            Thread worker = new Thread(delegate()
            {
                CleanResult res = ProcessCleaner.CleanTargets(targets, _config, _recallQueue, true);
                this.BeginInvoke(new Action(delegate
                {
                    SetBusy(false, "");
                    long freed = res.ActualFreedBytes > 0 ? res.ActualFreedBytes : res.ReclaimedEstimateBytes;
                    string summary = string.Format(
                        "清理完成：关闭 {0} 个软件，释放约 {1}，已加入待召回列表 ({2} 个)",
                        res.ClosedAppCount, NativeMethods.FormatBytes(freed), _recallQueue.Items.Count);
                    if (res.FailedAppCount > 0)
                    {
                        summary += string.Format(" · {0} 个未关闭", res.FailedAppCount);
                    }
                    if (res.UserCancelledUac)
                    {
                        summary += "（已取消提权）";
                    }
                    SetStatusText(summary);
                    RefreshData();

                    if (_onShowBalloon != null)
                    {
                        _onShowBalloon("一键清理完成", summary, ToolTipIcon.Info);
                    }
                }));
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private bool ShowCleanConfirmDialog(List<AppGroupInfo> targets, out bool dontAskAgain)
        {
            dontAskAgain = false;
            long estBytes = 0;
            bool anyElevated = false;
            for (int i = 0; i < targets.Count; i++)
            {
                estBytes += targets[i].WorkingSetBytes;
                if (targets[i].IsElevated) anyElevated = true;
            }

            Form dlg = new Form();
            dlg.Text = "确认一键清理";
            dlg.Size = new Size(470, 400);
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.BackColor = BgRoot;
            dlg.ForeColor = TextPrimary;
            dlg.Font = new Font("Microsoft YaHei UI", 9.0f);
            dlg.HandleCreated += delegate { NativeMethods.EnableDarkTitleBar(dlg.Handle); };

            Label lblHead = new Label();
            lblHead.Text = string.Format("即将关闭以下 {0} 个后台软件（预计释放 {1}）：", targets.Count, NativeMethods.FormatBytes(estBytes));
            lblHead.Location = new Point(16, 14);
            lblHead.Size = new Size(424, 24);
            lblHead.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);

            ListBox lb = new ListBox();
            lb.Location = new Point(16, 44);
            lb.Size = new Size(422, 210);
            lb.BackColor = BgCard;
            lb.ForeColor = TextPrimary;
            lb.BorderStyle = BorderStyle.FixedSingle;
            for (int i = 0; i < targets.Count; i++)
            {
                AppGroupInfo g = targets[i];
                string line = string.Format("{0}   —   {1}{2}",
                    g.DisplayName,
                    NativeMethods.FormatBytes(g.WorkingSetBytes),
                    g.IsElevated ? "  [提权]" : "");
                lb.Items.Add(line);
            }

            Label lblNote = new Label();
            lblNote.Text = "提示：关闭的软件会自动加入【待召回】列表，用完 AI 后可一键重新打开。" +
                (anyElevated ? "\n含 [提权] 软件，点击确认后可能弹出一次 UAC 授权提示。" : "");
            lblNote.Location = new Point(16, 260);
            lblNote.Size = new Size(422, 36);
            lblNote.ForeColor = AccentGreenText;
            lblNote.Font = new Font("Microsoft YaHei UI", 8.2f);

            CheckBox chkDontAsk = new CheckBox();
            chkDontAsk.Text = "下次不再弹出确认（真正一键清理）";
            chkDontAsk.Location = new Point(16, 300);
            chkDontAsk.AutoSize = true;
            chkDontAsk.ForeColor = TextMuted;

            Button btnOk = CreateStyledButton("确认清理", AccentBlue, Color.White, 100, 32);
            btnOk.Location = new Point(230, 324);
            btnOk.DialogResult = DialogResult.OK;

            Button btnCancel = CreateStyledButton("取消", Color.FromArgb(52, 52, 60), TextPrimary, 90, 32);
            btnCancel.Location = new Point(348, 324);
            btnCancel.DialogResult = DialogResult.Cancel;

            dlg.Controls.Add(lblHead);
            dlg.Controls.Add(lb);
            dlg.Controls.Add(lblNote);
            dlg.Controls.Add(chkDontAsk);
            dlg.Controls.Add(btnOk);
            dlg.Controls.Add(btnCancel);
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;

            DialogResult result = dlg.ShowDialog(this);
            dontAskAgain = chkDontAsk.Checked;
            dlg.Dispose();
            return result == DialogResult.OK;
        }

        public void TriggerRecallSelected()
        {
            if (_isBusy) return;
            List<RecallAppEntry> selected = new List<RecallAppEntry>();
            for (int i = 0; i < _recallQueue.Items.Count; i++)
            {
                if (_recallQueue.Items[i].SelectedForRecall)
                {
                    selected.Add(_recallQueue.Items[i]);
                }
            }
            if (selected.Count == 0)
            {
                SetStatusText("当前没有待召回的软件");
                return;
            }
            TriggerRecallList(selected);
        }

        private void TriggerRecallList(List<RecallAppEntry> list)
        {
            if (_isBusy || list == null || list.Count == 0) return;

            SetBusy(true, string.Format("正在召回 {0} 个软件...", list.Count));

            Thread worker = new Thread(delegate()
            {
                RecallResult res = ProcessCleaner.RecallApps(list, _recallQueue, delegate(int idx, int total, string name)
                {
                    SetStatusText(string.Format("正在召回 ({0}/{1}): {2}...", idx, total, name));
                });

                this.BeginInvoke(new Action(delegate
                {
                    SetBusy(false, "");
                    string summary = string.Format(
                        "召回完成：已启动 {0} 个", res.LaunchedCount);
                    if (res.AlreadyRunningCount > 0)
                    {
                        summary += string.Format("，{0} 个已在运行", res.AlreadyRunningCount);
                    }
                    if (res.FailedCount > 0)
                    {
                        summary += string.Format("，{0} 个失败", res.FailedCount);
                    }
                    SetStatusText(summary);

                    if (_recallQueue.Items.Count == 0 && _filterMode == FilterMode.Recall)
                    {
                        SetFilterMode(FilterMode.All);
                    }
                    RefreshData();

                    if (_onShowBalloon != null)
                    {
                        _onShowBalloon("一键召回完成", summary, ToolTipIcon.Info);
                    }
                }));
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void SetBusy(bool busy, string status)
        {
            _isBusy = busy;
            _btnClean.Enabled = !busy;
            _btnRecall.Enabled = !busy;
            _btnRefresh.Enabled = !busy;
            if (!string.IsNullOrEmpty(status))
            {
                SetStatusText(status);
            }
        }

        private void HideToTray()
        {
            this.Hide();
            NativeMethods.TrimSelfWorkingSet();
            if (!_shownMinimizeTip && _onShowBalloon != null)
            {
                _shownMinimizeTip = true;
                _onShowBalloon(
                    "已最小化到系统托盘",
                    "左键图标打开管理面板，右键图标可【一键清理】或【一键召回】。",
                    ToolTipIcon.Info);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowRealClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_iconCache != null)
                {
                    HashSet<Bitmap> disposed = new HashSet<Bitmap>();
                    foreach (Bitmap bmp in _iconCache.Values)
                    {
                        if (bmp != null && bmp != _defaultAppIcon && disposed.Add(bmp))
                        {
                            bmp.Dispose();
                        }
                    }
                    _iconCache.Clear();
                }
                if (_defaultAppIcon != null)
                {
                    _defaultAppIcon.Dispose();
                    _defaultAppIcon = null;
                }
            }
            base.Dispose(disposing);
        }

        private class DarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public DarkMenuRenderer() : base(new DarkColorTable())
            {
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? Color.FromArgb(244, 244, 245) : Color.FromArgb(120, 120, 130);
                base.OnRenderItemText(e);
            }
        }

        private class DarkColorTable : ProfessionalColorTable
        {
            public override Color MenuBorder { get { return Color.FromArgb(62, 62, 70); } }
            public override Color MenuItemBorder { get { return Color.FromArgb(72, 72, 82); } }
            public override Color MenuItemSelected { get { return Color.FromArgb(50, 56, 70); } }
            public override Color ToolStripDropDownBackground { get { return Color.FromArgb(32, 32, 36); } }
            public override Color ImageMarginGradientBegin { get { return Color.FromArgb(32, 32, 36); } }
            public override Color ImageMarginGradientMiddle { get { return Color.FromArgb(32, 32, 36); } }
            public override Color ImageMarginGradientEnd { get { return Color.FromArgb(32, 32, 36); } }
            public override Color SeparatorDark { get { return Color.FromArgb(54, 54, 62); } }
            public override Color SeparatorLight { get { return Color.FromArgb(32, 32, 36); } }
        }
    }
}
