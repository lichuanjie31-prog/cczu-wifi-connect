using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace XzitWifiConnect
{
    internal sealed class LoginForm : Form
    {
        private const string PortalUrl = "http://172.16.49.2/a79.htm";
        private readonly CueTextBox _studentId = new CueTextBox();
        private readonly CueTextBox _password = new CueTextBox();
        private readonly CarrierPicker _carrier = new CarrierPicker();
        private readonly ModernButton _connect = new ModernButton();
        private readonly ModernButton _clearSaved = new ModernButton();
        private readonly ModernButton _logout = new ModernButton();
        private readonly ModernButton _settings = new ModernButton();
        private readonly ModernButton _wifiSettings = new ModernButton();
        private readonly LinkLabel _openPortal = new LinkLabel();
        private readonly Label _status = new Label();
        private readonly Label _headline = new Label();
        private readonly Label _wifiValue = new Label();
        private readonly Label _ipValue = new Label();
        private readonly Label _gatewayValue = new Label();
        private readonly Label _networkValue = new Label();
        private readonly Label _statusMeta = new Label();
        private readonly Label _elapsed = new Label();
        private readonly StatusDot _statusDot = new StatusDot();
        private readonly SurfacePanel _statusCard = new SurfacePanel();
        private readonly Panel _contentPanel = new Panel();
        private readonly SurfacePanel _settingsCard = new SurfacePanel();
        private readonly SurfacePanel _logCard = new SurfacePanel();
        private readonly ModernButton _saveCredentials = new ModernButton();
        private readonly ModernButton _toggleLogs = new ModernButton();
        private readonly ModernButton _closeButton = new ModernButton();
        private bool _settingsExpanded;
        private int _compactClientHeight;
        private int _expandedClientHeight;
        private bool _logsExpanded;
        private readonly bool _uiPreview;
        private readonly ProgressBar _progress = new ProgressBar();
        private readonly TextBox _progressLog = new TextBox();
        private readonly ProgressSteps _steps = new ProgressSteps();
        private readonly WebBrowser _browser = new WebBrowser();
        private readonly System.Windows.Forms.Timer _formWaitTimer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer _elapsedTimer = new System.Windows.Forms.Timer();
        private bool _submitWhenReady;
        private bool _submitted;
        private bool _logoutPending;
        private volatile bool _connectionInProgress;
        private DateTime _formWaitDeadline;
        private DateTime _connectionStartedUtc;
        private bool _elapsedFrozen;
        private string _lastDiagnosticUrl = "";
        private WifiNetworkInfo _connectedNetworkInfo;
        private int _authAttemptId;
        private int _initialNetworkCheckId;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

        private const int WmNcLButtonDown = 0x00A1;
        private static readonly IntPtr HtCaption = new IntPtr(2);

        public LoginForm(bool uiPreview)
        {
            _uiPreview = uiPreview;
            Text = "徐工院校园网连接";
            AutoScaleMode = AutoScaleMode.None;
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int clientWidth = Math.Min(820, Math.Max(700, workArea.Width - 48));
            int clientHeight = uiPreview ? 680 : Math.Min(680, Math.Max(640, workArea.Height - 24));
            _compactClientHeight = clientHeight;
            _expandedClientHeight = Math.Min(936, Math.Max(clientHeight, workArea.Height - 24));
            ClientSize = new Size(clientWidth, clientHeight);
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            StartPosition = uiPreview ? FormStartPosition.Manual : FormStartPosition.CenterScreen;
            if (uiPreview) Location = new Point((Screen.PrimaryScreen.Bounds.Width - clientWidth) / 2, 30);
            BackColor = UiColors.Page;
            ForeColor = UiColors.Ink;
            Font = new Font("Microsoft YaHei UI", 9f);
            MinimumSize = new Size(700, 600);
            UpdateWindowRegion();
            Resize += delegate { UpdateWindowRegion(); };

            _contentPanel.Dock = DockStyle.Fill;
            _contentPanel.AutoScroll = true;
            _contentPanel.BackColor = Color.Transparent;
            Controls.Add(_contentPanel);

            int left = 22;
            int width = clientWidth - 44;
            LogoBadge logo = new LogoBadge { Bounds = new Rectangle(left, 22, 42, 42) };
            Label title = new Label { Text = "徐工院校园网连接", Bounds = new Rectangle(left + 52, 26, 154, 34), ForeColor = UiColors.Ink, Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
            SurfacePanel badge = new SurfacePanel { Bounds = new Rectangle(left + 208, 30, 96, 26), FillColor = Color.FromArgb(18, 30, 47), BorderColor = UiColors.CardLine, CornerRadius = 13 };
            Label badgeText = new Label { Text = "XZIT · 校园网络", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = UiColors.Muted, Font = new Font("Microsoft YaHei UI", 7.5f) };
            badge.Controls.Add(badgeText);
            _closeButton.Text = "×"; _closeButton.SetBounds(clientWidth - 62, 24, 40, 40);
            _closeButton.Primary = false; _closeButton.BackColor = UiColors.SurfaceAlt; _closeButton.ForeColor = UiColors.Ink; _closeButton.Font = new Font("Segoe UI", 14f, FontStyle.Regular); _closeButton.CornerRadius = 20;
            _closeButton.Click += delegate { Close(); };
            MouseEventHandler dragWindow = delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, WmNcLButtonDown, HtCaption, IntPtr.Zero); } };
            logo.MouseDown += dragWindow; title.MouseDown += dragWindow; badge.MouseDown += dragWindow; badgeText.MouseDown += dragWindow;

            _statusCard.Bounds = new Rectangle(left, 81, width, 137);
            _statusCard.FillColor = UiColors.StatusSurface;
            _statusCard.GradientEndColor = Color.FromArgb(37, 36, 62);
            _statusCard.BorderColor = UiColors.CardLine;
            _statusCard.CornerRadius = 24;
            _statusDot.SetBounds(14, 18, 94, 94);
            _statusDot.DotColor = UiColors.Cyan;
            _headline.Text = "正在检测当前网络";
            _headline.Font = new Font("Microsoft YaHei UI", 17f, FontStyle.Bold);
            _headline.ForeColor = UiColors.Ink;
            _headline.SetBounds(123, 24, width - 145, 32);
            _status.Text = "正在只读检查当前 Wi-Fi、IPv4 和互联网可达性；不会自动提交认证";
            _status.ForeColor = UiColors.Muted;
            _status.SetBounds(123, 61, width - 145, 25);
            _statusMeta.Text = "●  网络检测中";
            _statusMeta.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
            _statusMeta.ForeColor = UiColors.Cyan;
            _statusMeta.SetBounds(0, 0, 96, 25);
            SurfacePanel statusMetaChip = new SurfacePanel { Bounds = new Rectangle(123, 91, 96, 25), FillColor = Color.FromArgb(24, 34, 52), BorderColor = UiColors.CardLine, CornerRadius = 13 };
            statusMetaChip.Controls.Add(_statusMeta);
            _elapsed.Text = "连接用时 00:00";
            _elapsed.Font = new Font("Consolas", 8f, FontStyle.Regular);
            _elapsed.ForeColor = UiColors.Muted;
            _elapsed.SetBounds(230, 91, 130, 25);
            _statusCard.Controls.AddRange(new Control[] { _statusDot, _headline, _status, statusMetaChip, _elapsed });

            _steps.SetBounds(67, 234, clientWidth - 134, 70);
            _steps.SetProgress(0, -1, -1);
            SurfacePanel networkCard = new SurfacePanel { Bounds = new Rectangle(left, 324, width, 143), FillColor = UiColors.SurfaceAlt, BorderColor = UiColors.CardLine, CornerRadius = 23 };
            AddInfoField(networkCard, "目标 Wi-Fi", _wifiValue, 22, 17);
            AddInfoField(networkCard, "本机 IP", _ipValue, width / 2 + 12, 17);
            AddInfoField(networkCard, "认证网关", _gatewayValue, 22, 78);
            AddInfoField(networkCard, "网络状态", _networkValue, width / 2 + 12, 78);
            _wifiValue.Text = "读取中…";
            _ipValue.Text = "读取中…";
            _gatewayValue.Text = "172.16.49.2";
            _networkValue.Text = "正在检测…";
            _networkValue.ForeColor = UiColors.Cyan;
            _ipValue.Font = _gatewayValue.Font = new Font("Consolas", 10.5f, FontStyle.Bold);

            _connect.Text = "重新连接 / 开始认证";
            StyleButton(_connect, true);
            _connect.Enabled = false;
            int primary = 479, logoutWidth = 91, wifiWidth = 104, settingsWidth = 70;
            _connect.SetBounds(left, 484, primary, 47);
            _connect.Click += ConnectClicked;
            _logout.Text = "注销下线";
            StyleButton(_logout, false);
            _logout.SetBounds(left + primary + 10, 484, logoutWidth, 47);
            _logout.Click += LogoutClicked;
            _wifiSettings.Text = "Wi-Fi 设置";
            StyleButton(_wifiSettings, false);
            _wifiSettings.SetBounds(left + primary + 10 + logoutWidth + 11, 484, wifiWidth, 47);
            _wifiSettings.Click += WifiSettingsClicked;
            _settings.Text = _settingsExpanded ? "收起  ⌃" : "设置  ⌄";
            StyleButton(_settings, false);
            _settings.SetBounds(left + primary + 10 + logoutWidth + 11 + wifiWidth + 11, 484, settingsWidth, 47);
            _settings.Click += SettingsClicked;

            _settingsCard.Bounds = new Rectangle(left, 547, width, 292);
            _settingsCard.FillColor = UiColors.SurfaceAlt;
            _settingsCard.BorderColor = UiColors.CardLine;
            _settingsCard.CornerRadius = 22;
            Label settingsTitle = new Label { Text = "账号与运营商", Left = 18, Top = 16, AutoSize = true, ForeColor = UiColors.Ink, Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold) };
            Label settingsHint = new Label { Text = "加密保存在当前 Windows 用户中", Left = 122, Top = 18, AutoSize = true, ForeColor = UiColors.Muted, Font = new Font("Microsoft YaHei UI", 8f) };
            Label idLabel = new Label { Text = "学号", Left = 18, Top = 51, AutoSize = true, ForeColor = UiColors.Muted };
            StyleCredentialField(_studentId); _studentId.Cue = "请输入学号";
            SurfacePanel studentField = new SurfacePanel { Bounds = new Rectangle(156, 39, width - 174, 42), FillColor = UiColors.Field, BorderColor = UiColors.Line, CornerRadius = 12 };
            _studentId.SetBounds(9, 1, studentField.Width - 18, 40); studentField.Controls.Add(_studentId);
            Label passwordLabel = new Label { Text = "校园网密码", Left = 18, Top = 106, AutoSize = true, ForeColor = UiColors.Muted };
            StyleCredentialField(_password); _password.UseSystemPasswordChar = true; _password.Cue = "请输入密码";
            SurfacePanel passwordField = new SurfacePanel { Bounds = new Rectangle(156, 90, width - 222, 42), FillColor = UiColors.Field, BorderColor = UiColors.Line, CornerRadius = 12 };
            _password.SetBounds(9, 1, passwordField.Width - 18, 40); passwordField.Controls.Add(_password);
            ModernButton showPassword = new ModernButton { Text = "显示" }; StyleButton(showPassword, false); showPassword.SetBounds(width - 58, 90, 40, 42); showPassword.Font = new Font("Microsoft YaHei UI", 9f);
            showPassword.Click += delegate { _password.UseSystemPasswordChar = !_password.UseSystemPasswordChar; showPassword.Text = _password.UseSystemPasswordChar ? "显示" : "隐藏"; };
            Label carrierLabel = new Label { Text = "运营商", Left = 18, Top = 162, AutoSize = true, ForeColor = UiColors.Muted };
            _carrier.SetBounds(156, 146, width - 174, 42); _carrier.BackColor = UiColors.Field; _carrier.ForeColor = UiColors.Ink; _carrier.Font = new Font("Microsoft YaHei UI", 10f);
            _carrier.Items.AddRange(new object[] { "请选择运营商", "中国移动", "中国联通", "中国电信" }); _carrier.SelectedIndex = 0;
            _saveCredentials.Text = "保存账号设置"; StyleButton(_saveCredentials, true); _saveCredentials.SetBounds(156, 201, 441, 46); _saveCredentials.Click += SaveCredentialsClicked;
            _clearSaved.Text = "清除本机保存信息"; StyleButton(_clearSaved, false); _clearSaved.ForeColor = UiColors.Red; _clearSaved.SetBounds(607, 201, 150, 46); _clearSaved.Click += ClearSavedClicked;
            Label credentialNote = new Label { Text = "保存后由当前 Windows 用户加密保护。", Left = 156, Top = 258, AutoSize = true, ForeColor = UiColors.Muted, Font = new Font("Microsoft YaHei UI", 7.5f) };
            _settingsCard.Controls.AddRange(new Control[] { settingsTitle, settingsHint, idLabel, studentField, passwordLabel, passwordField, showPassword, carrierLabel, _carrier, _saveCredentials, _clearSaved, credentialNote });
            string savedId, savedPassword; Carrier savedCarrier;
            if (!_uiPreview && CredentialStore.TryLoad(out savedId, out savedPassword, out savedCarrier))
            {
                _studentId.Text = savedId; _password.Text = savedPassword;
                if ((int)savedCarrier >= 0 && (int)savedCarrier < 3) _carrier.SelectedIndex = (int)savedCarrier + 1;
            }
            _settingsCard.Visible = false;

            _logCard.FillColor = UiColors.SurfaceAlt; _logCard.BorderColor = UiColors.CardLine; _logCard.CornerRadius = 20;
            Label diagnosticLabel = new Label { Text = "连接诊断信息", Left = 18, Top = 13, AutoSize = true, ForeColor = UiColors.Ink, Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold) };
            Label diagnosticHint = new Label { Text = "诊断信息不包含账号密码", Left = 120, Top = 14, AutoSize = true, ForeColor = UiColors.Muted };
            _toggleLogs.Text = "展开日志"; StyleButton(_toggleLogs, false); _toggleLogs.BackColor = UiColors.SurfaceAlt; _toggleLogs.ForeColor = UiColors.Cyan; _toggleLogs.TextOnly = true; _toggleLogs.SetBounds(width - 118, 8, 100, 34); _toggleLogs.Click += ToggleLogsClicked;
            _progressLog.SetBounds(12, 46, width - 24, 126); _progressLog.Multiline = true; _progressLog.ReadOnly = true; _progressLog.ScrollBars = ScrollBars.Vertical;
            _progressLog.BackColor = UiColors.Field; _progressLog.ForeColor = UiColors.LogInk; _progressLog.BorderStyle = BorderStyle.FixedSingle; _progressLog.Font = new Font("Consolas", 8.5f); _progressLog.Visible = false;
            _logCard.Controls.AddRange(new Control[] { diagnosticLabel, diagnosticHint, _toggleLogs, _progressLog });
            _logCard.SetBounds(left, 855, width, 59);

            _openPortal.Text = "认证页未识别？手动打开认证门户"; _openPortal.LinkColor = UiColors.Cyan; _openPortal.ActiveLinkColor = UiColors.Blue; _openPortal.AutoSize = true; _openPortal.Left = left + 4; _openPortal.Visible = false; _openPortal.Click += OpenPortalClicked;
            _openPortal.VisibleChanged += delegate { LayoutExpandablePanels(); };
            _browser.Visible = false; _browser.ScriptErrorsSuppressed = true; _browser.DocumentCompleted += BrowserDocumentCompleted; _browser.NewWindow += BrowserNewWindow;
            _formWaitTimer.Interval = 200; _formWaitTimer.Tick += FormWaitTimerTick;
            _elapsedTimer.Interval = 1000; _elapsedTimer.Tick += ElapsedTimerTick;
            FormClosed += delegate { _formWaitTimer.Stop(); _formWaitTimer.Dispose(); _elapsedTimer.Stop(); _elapsedTimer.Dispose(); };
            _contentPanel.Controls.AddRange(new Control[] { logo, title, badge, _closeButton, _statusCard, _steps, networkCard, _connect, _logout, _wifiSettings, _settings, _settingsCard, _logCard, _openPortal, _browser });
            LayoutExpandablePanels();
            Shown += delegate(object sender, EventArgs e)
            {
                if (_uiPreview)
                {
                    _wifiValue.Text = "—"; _ipValue.Text = "—"; _networkValue.Text = "预览模式 · 未检测";
                    _headline.Text = "网络状态预览";
                    _status.Text = "此预览不会读取设备网络，也不会自动提交认证。";
                    _statusMeta.Text = "●  未执行检测";
                    _statusMeta.ForeColor = UiColors.Muted;
                    _connect.Enabled = true;
                    BeginInvoke((MethodInvoker)delegate { ClientSize = new Size(clientWidth, _compactClientHeight); Location = new Point((Screen.PrimaryScreen.Bounds.Width - clientWidth) / 2, 30); });
                }
                else LoadNetworkDetails(sender, e);
            };
        }

        private static void StyleCredentialField(TextBox field)
        {
            field.BorderStyle = BorderStyle.None; field.BackColor = UiColors.Field; field.ForeColor = UiColors.Ink;
            field.Font = new Font("Microsoft YaHei UI", 10.5f); field.MaxLength = 64;
        }

        private void LayoutExpandablePanels()
        {
            int top = 547;
            if (_settingsExpanded) { _settingsCard.Visible = true; _settingsCard.Top = top; top += _settingsCard.Height + 16; }
            else _settingsCard.Visible = false;
            _logCard.Top = top;
            _logCard.Height = _logsExpanded ? 190 : 59;
            _progressLog.Visible = _logsExpanded;
            _toggleLogs.Text = _logsExpanded ? "收起日志" : "展开日志";
            _openPortal.Top = top + _logCard.Height + 12;
            int scrollHeight = _openPortal.Visible ? _openPortal.Bottom + 22 : _logCard.Bottom + 20;
            if (_uiPreview) scrollHeight = Math.Min(scrollHeight, ClientSize.Height - 1);
            _contentPanel.AutoScrollMinSize = new Size(0, scrollHeight);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            Rectangle bounds = ClientRectangle;
            if (bounds.Width <= 0 || bounds.Height <= 0) return;

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (LinearGradientBrush background = new LinearGradientBrush(bounds,
                Color.FromArgb(12, 27, 43), Color.FromArgb(10, 13, 27), 35f))
                e.Graphics.FillRectangle(background, bounds);
            using (SolidBrush tealGlow = new SolidBrush(Color.FromArgb(35, 24, 117, 143)))
                e.Graphics.FillEllipse(tealGlow, -120, -90, 390, 300);
            using (SolidBrush blueGlow = new SolidBrush(Color.FromArgb(28, 81, 63, 142)))
                e.Graphics.FillEllipse(blueGlow, Width - 320, Height - 300, 420, 350);
        }

        private void UpdateWindowRegion()
        {
            if (Width < 2 || Height < 2) return;
            using (GraphicsPath path = UiDrawing.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), 30))
                Region = new Region(path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath borderPath = UiDrawing.RoundedRectangle(new Rectangle(1, 1, Width - 3, Height - 3), 29))
            using (Pen border = new Pen(Color.FromArgb(54, 75, 99), 1f))
                e.Graphics.DrawPath(border, borderPath);
        }

        private static void AddInfoField(Control parent, string caption, Label value, int x, int y)
        {
            Label label = new Label { Text = caption, Left = x, Top = y, AutoSize = true, ForeColor = UiColors.Muted };
            value.SetBounds(x, y + 25, 235, 28);
            value.ForeColor = UiColors.Ink;
            value.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            parent.Controls.Add(label);
            parent.Controls.Add(value);
        }

        private static void StyleButton(ModernButton button, bool primary)
        {
            button.Primary = primary;
            button.BackColor = UiColors.Page;
            button.ForeColor = primary ? Color.White : UiColors.Ink;
            button.Font = new Font("Microsoft YaHei UI", primary ? 11f : 9f, FontStyle.Bold);
        }

        private void LoadNetworkDetails(object sender, EventArgs e)
        {
            int checkId = ++_initialNetworkCheckId;
            ThreadPool.QueueUserWorkItem(delegate
            {
                WifiNetworkInfo info;
                try { info = WifiConnector.ReadCurrentNetworkInfo(); }
                catch { info = new WifiNetworkInfo(); }
                InternetProbeResult probe = InternetProbeResult.Unreachable;
                if (info != null && String.Equals(info.Ssid, "xzit-student", StringComparison.OrdinalIgnoreCase) &&
                    NetworkStatus.HasUsableIpv4(info.IPv4))
                    probe = InternetConnectivityProbe.Check();
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || _connectionInProgress || checkId != _initialNetworkCheckId) return;
                        ShowInitialNetworkStatus(info, probe);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        private void ShowInitialNetworkStatus(WifiNetworkInfo info, InternetProbeResult probe)
        {
            ShowNetworkInfo(info);
            InitialNetworkState state = NetworkStatus.Classify(info, probe);
            _connect.Enabled = true;
            _connect.Text = "重新连接 / 开始认证";
            switch (state)
            {
                case InitialNetworkState.NotTargetWifi:
                    SetVisualState(Color.FromArgb(197, 133, 42), Color.FromArgb(251, 245, 231), "尚未接入目标 Wi-Fi");
                    _headline.Text = "尚未连接校园 Wi-Fi";
                    _status.Text = "当前网络不是 xzit-student。点击“重新连接 / 开始认证”可连接校园 Wi-Fi。";
                    _networkValue.Text = "未接入目标校园 Wi-Fi";
                    _steps.SetThirdCaption("检测联网");
                    _steps.SetProgress(0, -1, -1);
                    break;
                case InitialNetworkState.NoIpv4:
                    SetVisualState(Color.FromArgb(197, 133, 42), Color.FromArgb(251, 245, 231), "校园网络尚未就绪");
                    _headline.Text = "校园 Wi-Fi 尚未就绪";
                    _status.Text = "已发现 xzit-student，但尚未获取可用 IPv4 地址。可以稍后重试连接。";
                    _networkValue.Text = "尚未获取可用 IPv4";
                    _steps.SetThirdCaption("检测联网");
                    _steps.SetProgress(1, 1, -1);
                    break;
                case InitialNetworkState.InternetAvailable:
                    SetVisualState(UiColors.Green, Color.FromArgb(232, 247, 240), "互联网可访问");
                    _headline.Text = "当前互联网连接正常";
                    _status.Text = "已连接 xzit-student，且互联网连通性检测通过。";
                    _networkValue.Text = "互联网可访问";
                    _steps.SetThirdCaption("检测联网");
                    _steps.SetProgress(3, -1, -1);
                    break;
                case InitialNetworkState.PortalMayIntercept:
                    SetVisualState(Color.FromArgb(197, 133, 42), Color.FromArgb(251, 245, 231), "可能需要校园网认证");
                    _headline.Text = "可能需要校园网认证";
                    _status.Text = "已连接 xzit-student 并获取 IP，但检测响应疑似被门户拦截；这不等于认证已失败。";
                    _networkValue.Text = "检测到门户响应，可能需认证";
                    _steps.SetThirdCaption("校园网认证");
                    _steps.SetProgress(2, 2, -1);
                    break;
                default:
                    SetVisualState(Color.FromArgb(197, 133, 42), Color.FromArgb(251, 245, 231), "联网状态未确认");
                    _headline.Text = "暂无法确认互联网状态";
                    _status.Text = "Wi-Fi 和 IP 已读取，但连通性检测未能确认结果；可能是网络暂时不可达。";
                    _networkValue.Text = "互联网状态未确认";
                    _steps.SetThirdCaption("检测联网");
                    _steps.SetProgress(2, 2, -1);
                    break;
            }
        }

        private void SettingsClicked(object sender, EventArgs e)
        {
            _settingsExpanded = !_settingsExpanded;
            _settings.Text = _settingsExpanded ? "收起  ⌃" : "设置  ⌄";
            ApplySettingsWindowSize(_settingsExpanded);
            LayoutExpandablePanels();
            if (_settingsExpanded) _studentId.Focus();
            else _contentPanel.AutoScrollPosition = Point.Empty;
        }

        private void ApplySettingsWindowSize(bool expanded)
        {
            Rectangle workArea = Screen.FromControl(this).WorkingArea;
            int targetHeight = expanded ? _expandedClientHeight : _compactClientHeight;
            ClientSize = new Size(ClientSize.Width, targetHeight);
            int top = _uiPreview ? 30 : workArea.Top + Math.Max(0, (workArea.Height - Height) / 2);
            Location = new Point(workArea.Left + Math.Max(0, (workArea.Width - Width) / 2), top);
        }

        private void ToggleLogsClicked(object sender, EventArgs e)
        {
            _logsExpanded = !_logsExpanded;
            LayoutExpandablePanels();
            if (_logsExpanded) _contentPanel.ScrollControlIntoView(_logCard);
        }

        private void SaveCredentialsClicked(object sender, EventArgs e)
        {
            if (String.IsNullOrWhiteSpace(_studentId.Text)) { _status.Text = "请填写学号。"; _studentId.Focus(); return; }
            if (String.IsNullOrEmpty(_password.Text)) { _status.Text = "请填写校园网密码。"; _password.Focus(); return; }
            if (_carrier.SelectedIndex <= 0) { _status.Text = "请选择运营商。"; _carrier.Focus(); return; }
            if (!CredentialStore.TrySave(_studentId.Text.Trim(), _password.Text, (Carrier)(_carrier.SelectedIndex - 1)))
            { _status.Text = "保存失败，请检查当前 Windows 账户权限。"; return; }
            _status.Text = "账号设置已加密保存。";
            _statusMeta.Text = "●  账号设置已保存";
            _statusMeta.ForeColor = UiColors.Green;
        }

        private void WifiSettingsClicked(object sender, EventArgs e)
        {
            try { Process.Start("ms-settings:network-wifi"); }
            catch (Exception ex) { _status.Text = "无法打开 Windows Wi-Fi 设置：「" + ex.Message + "」。"; }
        }

        private void OpenPortalClicked(object sender, EventArgs e)
        {
            try { Process.Start(PortalUrl); }
            catch (Exception ex) { _status.Text = "无法打开认证门户：「" + ex.Message + "」。"; }
        }

        private void BrowserNewWindow(object sender, CancelEventArgs e)
        {
            e.Cancel = true;
            _progressLog.AppendText("门户尝试打开新窗口；已阻止跳出程序。" + Environment.NewLine);
        }

        private void ConnectClicked(object sender, EventArgs e)
        {
            ++_initialNetworkCheckId;
            string savedId, savedPassword;
            Carrier savedCarrier;
            if (!CredentialStore.TryLoad(out savedId, out savedPassword, out savedCarrier))
            {
                _settingsExpanded = true;
                _settings.Text = "收起  ⌃";
                ApplySettingsWindowSize(true);
                LayoutExpandablePanels();
                _headline.Text = "请先完成账号设置";
                _status.Text = "填写学号、密码和运营商后，点击“保存账号设置”。";
                _studentId.Focus();
                return;
            }
            _studentId.Text = savedId;
            _password.Text = savedPassword;
            int carrierIndex = (int)savedCarrier;
            if (carrierIndex < 0 || carrierIndex >= _carrier.Items.Count)
            {
                _headline.Text = "运营商设置无效";
                _status.Text = "请打开“设置”，重新选择并保存运营商。";
                return;
            }
            _carrier.SelectedIndex = carrierIndex + 1;

            _connect.Enabled = false;
            _connect.Text = "正在连接…";
            _settings.Enabled = false;
            _connectionInProgress = true;
            _steps.SetThirdCaption("校园网认证");
            BeginElapsedClock();
            _logout.Enabled = _clearSaved.Enabled = false;
            _studentId.Enabled = _password.Enabled = _carrier.Enabled = false;
            _progress.Value = 0;
            _progressLog.Clear();
            _openPortal.Visible = false;
            SetVisualState(UiColors.Teal, Color.FromArgb(231, 245, 244), "连接流程进行中");
            _headline.Text = "正在连接校园 Wi-Fi";
            _status.Text = "正在连接校园 Wi-Fi…";
            AddProgress(1, "开始连接 xzit-student");

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string error;
                WifiNetworkInfo info;
                bool connected = WifiConnector.Connect("xzit-student", ReportConnectionProgress, out info, out error);
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed) return;
                    _connectionInProgress = false;
                    ShowNetworkInfo(info);
                    if (!connected)
                    {
                        EndElapsedClock();
                        SetVisualState(UiColors.Red, Color.FromArgb(252, 239, 239), "连接未完成 · 请查看日志");
                        _status.Text = error;
                        _networkValue.Text = info.IPv4 == "未获取" && info.Ssid != "未连接" ? "Wi-Fi 已连接，但未获取 IP" : "网络连接未完成";
                        if (info.Ssid == "未连接")
                        {
                            _headline.Text = "未连上校园 Wi-Fi";
                            _steps.SetProgress(0, -1, 0);
                        }
                        else
                        {
                            _headline.Text = "未能获取 IP 地址";
                            _steps.SetProgress(1, -1, 1);
                        }
                        _connect.Enabled = _logout.Enabled = _clearSaved.Enabled = true;
                        _connect.Text = "重新连接 / 开始认证";
                        _settings.Enabled = true;
                        _studentId.Enabled = _password.Enabled = _carrier.Enabled = true;
                        return;
                    }

                    _headline.Text = "Wi-Fi 已连接";
                    _status.Text = "Wi-Fi 已连接，正在打开认证页…";
                    AddProgress(4, "正在打开认证网关");
                    _connectedNetworkInfo = info;
                    _networkValue.Text = "已获取 IPv4，正在认证";
                    _submitWhenReady = true;
                    _submitted = false;
                    _formWaitDeadline = DateTime.UtcNow.AddSeconds(45);
                    _formWaitTimer.Stop();
                    _formWaitTimer.Start();
                    _browser.Navigate(PortalUrl);
                });
            });
        }

        private void BrowserDocumentCompleted(object sender, WebBrowserDocumentCompletedEventArgs e)
        {
            if (_browser.Url == null || e.Url != _browser.Url) return;
            if (_logoutPending)
            {
                string body = _browser.Document == null || _browser.Document.Body == null ? "" : _browser.Document.Body.InnerText;
                if (PortalRules.HasLogoutResult(body)) FinishLogout(PortalRules.ClassifyLogoutPage(body));
                return;
            }
            if (IsPortalAlreadyAuthenticated(_browser.Document))
            {
                MarkAuthenticated("门户页面显示当前设备已登录");
                return;
            }
            if (_submitWhenReady && !_submitted)
            {
                _formWaitDeadline = DateTime.UtcNow.AddSeconds(30);
                _headline.Text = "认证页已加载";
                _status.Text = "正在查找门户登录表单…";
                RecordLoadedPortal(e.Url);
                return;
            }

        }

        private void ClearSavedClicked(object sender, EventArgs e)
        {
            if (!CredentialStore.TryClear())
            {
                _status.Text = "清除本机保存信息失败，请检查文件权限。";
                return;
            }
            _studentId.Clear();
            _password.Clear();
            _carrier.SelectedIndex = 0;
            _status.Text = "本机保存的账号、密码和运营商信息已清除。";
            _statusMeta.Text = "●  本机保存信息已清除";
            _statusMeta.ForeColor = UiColors.Muted;
        }

        private void LogoutClicked(object sender, EventArgs e)
        {
            HtmlDocument doc = _browser.Document;
            HtmlElement control = FindLogoutControl(doc);
            if (control == null)
            {
                _status.Text = "当前门户页面没有可用的注销控件；请先完成校园网认证后再试。";
                return;
            }

            _connect.Enabled = _logout.Enabled = _clearSaved.Enabled = false;
            _studentId.Enabled = _password.Enabled = _carrier.Enabled = false;
            _logoutPending = true;
            _formWaitDeadline = DateTime.UtcNow.AddSeconds(15);
            _formWaitTimer.Stop();
            _formWaitTimer.Start();
            _status.Text = "正在通过校园网门户注销当前会话…";
            try { control.InvokeMember("click"); }
            catch (Exception ex)
            {
                _logoutPending = false;
                _formWaitTimer.Stop();
                _connect.Enabled = _logout.Enabled = _clearSaved.Enabled = true;
                _connect.Text = "重新连接 / 开始认证";
                _studentId.Enabled = _password.Enabled = _carrier.Enabled = true;
                _status.Text = "无法触发门户注销操作：" + ex.Message;
            }
        }

        private static HtmlElement FindLogoutControl(HtmlDocument doc)
        {
            if (doc == null) return null;
            string[] tags = { "a", "input", "button" };
            string[] words = { "注销", "下线", "退出", "logout", "logoff" };
            foreach (string tag in tags)
            {
                HtmlElementCollection elements = doc.GetElementsByTagName(tag);
                foreach (HtmlElement element in elements)
                {
                    string text = ((element.InnerText ?? "") + " " + element.GetAttribute("value") + " " +
                        element.GetAttribute("name") + " " + element.GetAttribute("id") + " " + element.GetAttribute("href")).ToLowerInvariant();
                    foreach (string word in words)
                        if (text.Contains(word.ToLowerInvariant())) return element;
                }
            }
            return null;
        }

        private static bool IsPortalAlreadyAuthenticated(HtmlDocument doc)
        {
            if (doc == null) return false;
            string body = doc.Body == null ? "" : doc.Body.InnerText ?? "";
            return PortalRules.IsAuthenticatedPortalState(doc.Title, body, FindLogoutControl(doc) != null);
        }

        private void MarkAuthenticated(string reason)
        {
            EndElapsedClock();
            _authAttemptId++;
            _formWaitTimer.Stop();
            _submitWhenReady = false;
            _submitted = false;
            SetVisualState(UiColors.Green, Color.FromArgb(232, 247, 240), "校园网已认证");
            _headline.Text = "校园网已连接";
            _networkValue.Text = "已认证，可访问校园网";
            AddProgress(5, "校园网已连接");
            _status.Text = reason + "，账号信息已加密保存。";
            if (!CredentialStore.TrySave(_studentId.Text, _password.Text, (Carrier)(_carrier.SelectedIndex - 1)))
                _status.Text = reason + "，但本机凭据保存失败。";
            _connect.Enabled = _logout.Enabled = _clearSaved.Enabled = true;
            _connect.Text = "重新连接 / 开始认证";
            _settings.Enabled = true;
            _studentId.Enabled = _password.Enabled = _carrier.Enabled = true;
        }

        private void FormWaitTimerTick(object sender, EventArgs e)
        {
            if (_logoutPending)
            {
                HtmlDocument logoutDoc = _browser.Document;
                string body = logoutDoc == null || logoutDoc.Body == null ? "" : logoutDoc.Body.InnerText;
                if (PortalRules.HasLogoutResult(body))
                {
                    FinishLogout(PortalRules.ClassifyLogoutPage(body));
                    return;
                }
                if (DateTime.UtcNow >= _formWaitDeadline)
                    FinishLogout("门户没有确认注销结果，请检查校园网是否已下线。" );
                return;
            }

            if (_submitted)
            {
                if (DateTime.UtcNow >= _formWaitDeadline)
                {
                    _formWaitTimer.Stop();
                    _submitted = false;
                    EndElapsedClock();
                    CapturePortalDiagnostics();
                    FailSubmission("门户没有在程序内返回认证结果。账号、密码和运营商仍保存在设置中；请把诊断信息发回。" );
                }
                return;
            }

            if (!_submitWhenReady)
            {
                _formWaitTimer.Stop();
                return;
            }

            if (DateTime.UtcNow >= _formWaitDeadline)
            {
                _formWaitTimer.Stop();
                _submitWhenReady = false;
                EndElapsedClock();
                SetVisualState(Color.FromArgb(197, 133, 42), Color.FromArgb(251, 245, 231), "门户响应较慢 · 可手动打开门户");
                _connect.Enabled = _logout.Enabled = _clearSaved.Enabled = true;
                _connect.Text = "重新连接 / 开始认证";
                _studentId.Enabled = _password.Enabled = _carrier.Enabled = true;
                _headline.Text = "Wi-Fi 已连接，认证待处理";
                _networkValue.Text = "Wi-Fi 和 IP 正常，认证未完成";
                _status.Text = _browser.Document == null
                    ? "认证门户没有在预期时间内加载。可手动打开门户，或稍后重试。"
                    : "认证页已加载，但未识别到登录表单。可手动打开门户，或稍后重试。";
                CapturePortalDiagnostics();
                _steps.SetProgress(2, -1, 2);
                _openPortal.Visible = true;
                _settings.Enabled = true;
                return;
            }

            HtmlDocument doc = _browser.Document;
            if (doc == null) return;
            RecordLoadedPortal(_browser.Url);
            StartPortalRequest();
        }

        private void StartPortalRequest()
        {
            if (!_submitWhenReady || _submitted) return;
            if (_connectedNetworkInfo == null)
            {
                _formWaitTimer.Stop();
                FailSubmission("缺少本机网络信息，无法构造认证请求。请重试。");
                return;
            }

            _submitWhenReady = false;
            _submitted = true;
            _formWaitDeadline = DateTime.UtcNow.AddSeconds(30);
            _formWaitTimer.Start();
            _status.Text = "正在按校园网协议提交认证请求…";
            AddProgress(4, "已构造门户认证请求，等待认证结果");

            string studentId = _studentId.Text;
            string password = _password.Text;
            Carrier carrier = (Carrier)(_carrier.SelectedIndex - 1);
            WifiNetworkInfo networkInfo = _connectedNetworkInfo;
            int attemptId = ++_authAttemptId;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string responseMessage;
                bool authenticated = PortalClient.Authenticate(studentId, password, carrier, networkInfo, out responseMessage);
                if (IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed) return;
                    if (attemptId != _authAttemptId) return;
                    bool pageAuthenticated = IsPortalAlreadyAuthenticated(_browser.Document);
                    if (authenticated || pageAuthenticated)
                    {
                        MarkAuthenticated(pageAuthenticated ? "门户页面显示当前设备已登录" : "门户确认认证成功");
                        return;
                    }
                    _formWaitTimer.Stop();
                    _submitted = false;
                    EndElapsedClock();

                    _headline.Text = "校园网认证未完成";
                    _status.Text = "门户返回：" + responseMessage;
                    _networkValue.Text = "已获取 IP，认证未完成";
                    _steps.SetProgress(2, -1, 2);
                    AddProgress(5, "认证未完成：" + responseMessage);
                    _connect.Enabled = _logout.Enabled = _clearSaved.Enabled = true;
                    _connect.Text = "重新连接 / 开始认证";
                    _settings.Enabled = true;
                    _studentId.Enabled = _password.Enabled = _carrier.Enabled = true;
                });
            });
        }

        private static void SetDomProperty(HtmlElement element, string propertyName, object value)
        {
            object domElement = element.DomElement;
            domElement.GetType().InvokeMember(propertyName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.SetProperty,
                null, domElement, new object[] { value });
        }

        private static HtmlElement FindContainingForm(HtmlElement element)
        {
            HtmlElement current = element;
            while (current != null)
            {
                if (String.Equals(current.TagName, "FORM", StringComparison.OrdinalIgnoreCase)) return current;
                current = current.Parent;
            }
            return null;
        }

        private static bool SelectCarrierOption(HtmlElement select, Carrier carrier)
        {
            if (select == null) return false;
            string expectedValue = PortalRules.CarrierSuffix(carrier);
            string keyword = carrier == Carrier.ChinaMobile ? "移动" :
                carrier == Carrier.ChinaUnicom ? "联通" : "电信";
            HtmlElementCollection options = select.GetElementsByTagName("option");
            int selectedIndex = -1;
            int index = 0;
            foreach (HtmlElement option in options)
            {
                string value = option.GetAttribute("value");
                if (String.Equals(value, expectedValue, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIndex = index;
                    break;
                }
                index++;
            }
            if (selectedIndex < 0)
            {
                index = 0;
                foreach (HtmlElement option in options)
                {
                    string text = (option.InnerText ?? "") + " " + option.GetAttribute("value");
                    if (text.Contains(keyword)) { selectedIndex = index; break; }
                    index++;
                }
            }
            if (selectedIndex < 0) return false;
            SetDomProperty(select, "selectedIndex", selectedIndex);
            return true;
        }

        private void FailSubmission(string message)
        {
            EndElapsedClock();
            _submitWhenReady = false;
            _submitted = false;
            _formWaitTimer.Stop();
            SetVisualState(UiColors.Red, Color.FromArgb(252, 239, 239), "认证未完成 · 请查看日志");
            _headline.Text = "校园网认证未完成";
            _networkValue.Text = "已获取 IP，认证未完成";
            _status.Text = message;
            _progressLog.AppendText(message + Environment.NewLine);
            _steps.SetProgress(2, -1, 2);
            _connect.Enabled = _logout.Enabled = _clearSaved.Enabled = true;
            _connect.Text = "重新连接 / 开始认证";
            _settings.Enabled = true;
            _studentId.Enabled = _password.Enabled = _carrier.Enabled = true;
        }

        private static HtmlElement FindNamedElement(HtmlDocument doc, string tagName, string fieldName)
        {
            if (doc == null) return null;
            HtmlElementCollection elements = doc.GetElementsByTagName(tagName);
            foreach (HtmlElement element in elements)
            {
                string name = element.GetAttribute("name");
                string id = element.GetAttribute("id");
                if (String.Equals(name, fieldName, StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(id, fieldName, StringComparison.OrdinalIgnoreCase)) return element;
            }
            return null;
        }

        private void RecordLoadedPortal(Uri url)
        {
            if (url == null) return;
            string safeUrl = SafePortalUrl(url);
            if (String.Equals(safeUrl, _lastDiagnosticUrl, StringComparison.OrdinalIgnoreCase)) return;
            _lastDiagnosticUrl = safeUrl;
            _progressLog.AppendText("门户页面地址：" + safeUrl + Environment.NewLine);
            if (_browser.Document != null && !String.IsNullOrEmpty(_browser.Document.Title))
                _progressLog.AppendText("页面标题：" + _browser.Document.Title + Environment.NewLine);
        }

        private void CapturePortalDiagnostics()
        {
            HtmlDocument doc = _browser.Document;
            Uri currentUrl = _browser.Url;
            if (currentUrl != null)
            {
                string safeUrl = SafePortalUrl(currentUrl);
                if (!String.Equals(safeUrl, _lastDiagnosticUrl, StringComparison.OrdinalIgnoreCase))
                    _progressLog.AppendText("最终页面地址：" + safeUrl + Environment.NewLine);
            }

            if (doc == null)
            {
                _progressLog.AppendText("页面诊断：内嵌浏览器没有可读取的文档。" + Environment.NewLine);
                return;
            }

            _progressLog.AppendText("页面标题：" + (String.IsNullOrEmpty(doc.Title) ? "（空）" : doc.Title) + Environment.NewLine);
            string[] tags = { "input", "select", "button" };
            int shown = 0;
            foreach (string tag in tags)
            {
                HtmlElementCollection elements = doc.GetElementsByTagName(tag);
                foreach (HtmlElement element in elements)
                {
                    if (shown >= 30) break;
                    string type = element.GetAttribute("type");
                    string name = element.GetAttribute("name");
                    string id = element.GetAttribute("id");
                    _progressLog.AppendText("控件：<" + tag + "> type=" + SafeDiagnosticText(type) +
                        " name=" + SafeDiagnosticText(name) + " id=" + SafeDiagnosticText(id) + Environment.NewLine);
                    shown++;
                }
            }
            HtmlElementCollection selects = doc.GetElementsByTagName("select");
            foreach (HtmlElement select in selects)
            {
                HtmlElementCollection options = select.GetElementsByTagName("option");
                int optionCount = 0;
                foreach (HtmlElement option in options)
                {
                    if (optionCount >= 12) break;
                    _progressLog.AppendText("下拉选项：value=" + SafeDiagnosticText(option.GetAttribute("value")) +
                        " text=" + SafeDiagnosticText(option.InnerText) + Environment.NewLine);
                    optionCount++;
                }
            }
            if (shown == 0)
                _progressLog.AppendText("控件：未找到 input、select 或 button。" + Environment.NewLine);
            else if (shown >= 30)
                _progressLog.AppendText("控件：条目较多，已截取前 30 项。" + Environment.NewLine);
        }

        private static string SafeDiagnosticText(string value)
        {
            if (String.IsNullOrEmpty(value)) return "（空）";
            return value.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
        }

        private static string SafePortalUrl(Uri url)
        {
            string[] parts = url.Query.TrimStart('?').Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> safeParts = new List<string>();
            foreach (string part in parts)
            {
                int equals = part.IndexOf('=');
                string key = equals < 0 ? part : part.Substring(0, equals);
                string decodedKey;
                try { decodedKey = Uri.UnescapeDataString(key).ToLowerInvariant(); }
                catch { decodedKey = key.ToLowerInvariant(); }
                if (decodedKey.Contains("pass") || decodedKey.Contains("pwd") || decodedKey.Contains("token") ||
                    decodedKey.Contains("auth") || decodedKey.Contains("session") || decodedKey.Contains("user"))
                    safeParts.Add(key + "=（已隐藏）");
                else
                    safeParts.Add(part);
            }
            return url.GetLeftPart(UriPartial.Path) + (safeParts.Count == 0 ? "" : "?" + String.Join("&", safeParts.ToArray()));
        }

        private void FinishLogout(string result)
        {
            _formWaitTimer.Stop();
            _logoutPending = false;
            _submitted = false;
            _submitWhenReady = false;
            SetVisualState(result == "校园网已下线" ? UiColors.Green : Color.FromArgb(197, 133, 42),
                result == "校园网已下线" ? Color.FromArgb(237, 247, 241) : Color.FromArgb(251, 245, 231),
                result == "校园网已下线" ? "校园网会话已注销" : "注销结果待确认");
            _status.Text = result;
            _networkValue.Text = result == "校园网已下线" ? "已连接 Wi-Fi，校园网已下线" : result;
            _headline.Text = result == "校园网已下线" ? "已注销校园网" : "注销结果待确认";
            _connect.Enabled = _logout.Enabled = _clearSaved.Enabled = true;
            _connect.Text = "重新连接 / 开始认证";
            _settings.Enabled = true;
            _studentId.Enabled = _password.Enabled = _carrier.Enabled = true;
        }

        private void ReportConnectionProgress(string message)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    _status.Text = message;
                    if (message.Contains("正在连接 Wi-Fi")) AddProgress(1, message);
                    else if (message.Contains("Wi-Fi 已连接")) AddProgress(2, message);
                    else if (message.Contains("IP 地址"))
                    {
                        AddProgress(3, message);
                        _networkValue.Text = "已获取 IPv4，等待校园网认证";
                    }
                });
            }
            catch (InvalidOperationException) { }
        }

        private void ShowNetworkInfo(WifiNetworkInfo info)
        {
            if (info == null) return;
            _wifiValue.Text = info.Ssid;
            _ipValue.Text = info.IPv4;
            _gatewayValue.Text = "172.16.49.2";
            if (!String.Equals(info.Ssid, "xzit-student", StringComparison.OrdinalIgnoreCase))
                _networkValue.Text = info.Ssid == "未连接" ? "未连接 Wi-Fi" : "当前不是目标校园 Wi-Fi";
            else if (!NetworkStatus.HasUsableIpv4(info.IPv4))
                _networkValue.Text = "校园 Wi-Fi 已连接，尚无可用 IPv4";
            else
                _networkValue.Text = "已获取 IPv4，正在确认互联网状态";
        }

        private void AddProgress(int value, string message)
        {
            if (value == 1 || value == 2 || value == 3 || value == 4)
                SetVisualState(UiColors.Teal, Color.FromArgb(231, 245, 244), value == 1 ? "正在连接 Wi-Fi" : value == 2 ? "正在获取 IP" : value == 3 ? "IP 已获取" : "校园网认证中");
            else if (value == 5 && (message == "校园网已连接" || message == "门户确认认证成功"))
                SetVisualState(UiColors.Green, Color.FromArgb(232, 247, 240), "校园网已认证");
            else if (value == 5)
                SetVisualState(UiColors.Red, Color.FromArgb(252, 239, 239), "认证未完成 · 请查看日志");

            if (value == 1)
            {
                _connect.Text = "正在连接 Wi-Fi…";
                _headline.Text = "正在连接校园 Wi-Fi";
                _steps.SetProgress(0, 0, -1);
            }
            else if (value == 2)
            {
                _connect.Text = "正在获取 IP…";
                _headline.Text = "Wi-Fi 已连接";
                _steps.SetProgress(1, 1, -1);
            }
            else if (value == 3)
            {
                _connect.Text = "正在准备认证…";
                _headline.Text = "已获取本机 IP";
                _steps.SetProgress(2, 2, -1);
            }
            else if (value == 4)
            {
                _connect.Text = "校园网认证中…";
                _headline.Text = "正在进行校园网认证";
                _steps.SetProgress(2, 2, -1);
            }
            else if (value == 5 && (message == "校园网已连接" || message == "门户确认认证成功"))
            {
                _connect.Text = "重新连接 / 开始认证";
                _headline.Text = "校园网已连接";
                _steps.SetProgress(3, -1, -1);
            }
            else if (value == 5)
            {
                _connect.Text = "重新连接 / 开始认证";
                _headline.Text = "认证未完成";
                _steps.SetProgress(2, -1, 2);
            }
            _progressLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
        }

        private void BeginElapsedClock()
        {
            _connectionStartedUtc = DateTime.UtcNow;
            _elapsedFrozen = false;
            _elapsed.Text = "已用时 00:00";
            _elapsedTimer.Stop();
            _elapsedTimer.Start();
        }

        private void EndElapsedClock()
        {
            if (_elapsedTimer.Enabled)
            {
                _elapsedFrozen = true;
                UpdateElapsedLabel();
                _elapsedTimer.Stop();
            }
        }

        private void ElapsedTimerTick(object sender, EventArgs e)
        {
            if (!_connectionInProgress && !_submitWhenReady && !_submitted)
            {
                EndElapsedClock();
                return;
            }
            UpdateElapsedLabel();
        }

        private void UpdateElapsedLabel()
        {
            TimeSpan elapsed = DateTime.UtcNow - _connectionStartedUtc;
            int minutes = (int)elapsed.TotalMinutes;
            _elapsed.Text = (_elapsedFrozen ? "用时 " : "已用时 ") + minutes.ToString("00") + ":" + elapsed.Seconds.ToString("00");
        }

        private void SetVisualState(Color dotColor, Color cardColor, string detail)
        {
            _statusDot.DotColor = dotColor;
            _statusCard.FillColor = UiColors.StatusSurface;
            if (dotColor == UiColors.Red) _statusCard.GradientEndColor = Color.FromArgb(48, 31, 48);
            else if (dotColor == UiColors.Green) _statusCard.GradientEndColor = Color.FromArgb(24, 47, 51);
            else if (dotColor.R > 150 && dotColor.G > 100) _statusCard.GradientEndColor = Color.FromArgb(45, 39, 49);
            else _statusCard.GradientEndColor = Color.FromArgb(37, 36, 62);
            _statusMeta.Text = "●  " + detail;
            _statusMeta.ForeColor = dotColor;
            _statusCard.BorderColor = Color.FromArgb(
                Math.Min(255, dotColor.R + 105),
                Math.Min(255, dotColor.G + 105),
                Math.Min(255, dotColor.B + 105));
        }

    }
}
