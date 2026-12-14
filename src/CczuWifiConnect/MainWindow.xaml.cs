using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using CczuWifiConnect.Core;

namespace CczuWifiConnect;

public partial class MainWindow : Window
{
    private readonly Connector _connector = new();
    private readonly AppConfig _config;
    private readonly Storyboard _spinner;
    // 状态主色：切换阶段时整套高亮一起渐变
    private readonly SolidColorBrush _tone = new(Hex("#38BDF8"));
    private static readonly bool Motion = SystemParameters.ClientAreaAnimation;
    private ConnectionPhase? _phase;
    private int _holdTicket, _copyTicket;
    private bool _holding;
    private readonly DispatcherTimer _closeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private CancellationTokenSource? _cts;
    private bool _connecting, _showPwd, _hoverPaused, _closeCancelled;
    private int _closeRemain;

    public MainWindow() : this(AppConfig.LoadOrCreate(), null, null, null) { }

    public MainWindow(AppConfig config, Task<ConnectionSnapshot>? earlyTask, CancellationTokenSource? earlyCts,
        Func<Action<ConnectionSnapshot>, List<ConnectionSnapshot>>? attachEarly)
    {
        InitializeComponent();
        _config = config;
        LoadSettings();
        UpdateBranding();

        var anim = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(950)) { RepeatBehavior = RepeatBehavior.Forever };
        Storyboard.SetTarget(anim, SpinnerRing);
        Storyboard.SetTargetProperty(anim, new("(UIElement.RenderTransform).(RotateTransform.Angle)"));
        _spinner = new Storyboard { Children = { anim } };

        OrbOuter.Fill = OrbMid.Fill = SpinnerArc.Stroke = IconCheck.Stroke = IconAlert.Stroke = TrackFill.Background =
            Wave2.Stroke = Wave1.Stroke = Wave0.Fill = InfoNetStatus.Foreground = _tone;
        WireHoldToLogout();
        foreach (var n in new[] { 1, 2, 3 }) ApplyStep(n, 0, false, false);
        if (Motion) { Breathe(OrbOuter, 0.78, 0); Breathe(OrbMid, 0.86, 350); }

        _closeTimer.Tick += (_, _) =>
        {
            if (_closeCancelled || _hoverPaused || SettingsPanel.Visibility == Visibility.Visible) return;
            if (--_closeRemain <= 0) { _closeTimer.Stop(); Close(); return; }
            UpdateCloseText();
        };

        if (earlyTask is not null && earlyCts is not null && attachEarly is not null)
        {
            _cts = earlyCts; SetBusyState(!earlyTask.IsCompleted);
            var replay = attachEarly(snap => Dispatcher.BeginInvoke(() => ApplySnapshot(snap)));
            if (replay.Count > 0) ApplySnapshot(replay[^1]);
            Loaded += (_, _) => _ = ObserveAsync(earlyTask);
        }
        else Loaded += (_, _) => _ = StartConnectAsync();
    }

    public void BringToFrontAndReconnect()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate(); Topmost = true; Topmost = false; Focus();
        if (!_connecting) _ = StartConnectAsync();
    }

    private Task StartConnectAsync()
    {
        StopAutoClose(); ToastHost.Visibility = Visibility.Collapsed;
        _cts?.Cancel(); _cts?.Dispose(); _cts = new();
        return ObserveAsync(_connector.ConnectAsync(_config, s => Dispatcher.BeginInvoke(() => ApplySnapshot(s)), _cts.Token));
    }

    private async Task ObserveAsync(Task<ConnectionSnapshot> task)
    {
        SetBusyState(true);
        try
        {
            var r = await task;
            ApplySnapshot(r);
            if (r.Phase == ConnectionPhase.Connected) StartAutoClose();
            else if (r.IsCredentialError) SetSettingsVisible(true);
        }
        finally { SetBusyState(false); }
    }

    private void SetBusyState(bool busy) { _connecting = busy; ReconnectBtn.Content = busy ? "取消连接" : "重新连接"; LogoutBtn.IsEnabled = !busy; }

    private void ApplySnapshot(ConnectionSnapshot s)
    {
        HeadlineText.Text = s.Headline; SubtextText.Text = s.Subtext;
        InfoSsid.Text = s.SignalQuality is int q ? $"{s.Ssid} · {q}%" : s.Ssid;
        InfoIp.Text = s.LocalIp; InfoPortal.Text = s.PortalHost; InfoNetStatus.Text = s.NetStatus;

        var (color, spin, step, failed, done) = s.Phase switch
        {
            ConnectionPhase.Connected => ("#34D399", false, 4, false, true),
            ConnectionPhase.Failed => ("#FB7185", false, s.ActiveStep, true, false),
            ConnectionPhase.Idle => ("#94A3B8", false, 0, false, false),
            _ => ("#38BDF8", true, s.ActiveStep, false, false)
        };
        var changed = _phase != s.Phase; _phase = s.Phase;
        var tone = Hex(color);
        _tone.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(tone, Ms(420)));
        AuroraTone.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(0x66, tone.R, tone.G, tone.B), Ms(700)));

        for (var n = 1; n <= 3; n++) ApplyStep(n, step, failed, done);
        Animate(TrackScale, ScaleTransform.ScaleXProperty, done ? 1 : Compat.Clamp((step - 1) / 2.0, 0, 1), 520);

        if (!changed) return;
        SpinnerRing.Visibility = spin ? Visibility.Visible : Visibility.Collapsed;
        if (spin && Motion) _spinner.Begin(this, true); else _spinner.Stop(this);
        IconCheck.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
        IconAlert.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        IconWifi.Visibility = done || failed ? Visibility.Collapsed : Visibility.Visible;
        SignalWaves(spin && Motion);
        if (done && Motion) IconCheck.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(8, 0, Ms(460)) { BeginTime = Ms(80), FillBehavior = FillBehavior.Stop });
        if (failed && Motion) Shake();
    }

    private void ApplyStep(int idx, int active, bool failed, bool done)
    {
        var (node, glyph, label) = idx switch { 1 => (Step1Node, Step1Glyph, Step1Label), 2 => (Step2Node, Step2Glyph, Step2Label), _ => (Step3Node, Step3Glyph, Step3Label) };
        var passed = done || idx < active;
        var current = !passed && idx == active;
        var (bg, bd, fg, text) = passed ? ("#123A30", "#34D399", "#B6F5D8", "#A7F3D0")
            : current ? (failed ? ("#3D1826", "#FB7185", "#FFD5DC", "#FECDD3") : ("#13355C", "#38BDF8", "#E0F2FE", "#E0F2FE"))
            : ("#151D2F", "#33415A", "#8391A8", "#8391A8");
        node.Background = Brush(bg); node.BorderBrush = Brush(bd);
        glyph.Foreground = Brush(fg); label.Foreground = Brush(text);
        glyph.Text = passed ? "✓" : current && failed ? "!" : idx.ToString();
        label.FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal;
    }

    // ---- 动效：参考 ui-moments 的 Breath Orb / Signal Return / Code Shake ----
    private static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    private static void Animate(Animatable target, DependencyProperty property, double to, int ms)
        => target.BeginAnimation(property, new DoubleAnimation(to, Ms(Motion ? ms : 0)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

    private static void Breathe(UIElement ring, double from, int delayMs)
    {
        var a = new DoubleAnimation(from, 1, Ms(2200)) { BeginTime = Ms(delayMs), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        Timeline.SetDesiredFrameRate(a, 30);
        ring.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        ring.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    private void SignalWaves(bool on)
    {
        UIElement[] waves = [Wave0, Wave1, Wave2];
        for (var i = 0; i < waves.Length; i++)
            waves[i].BeginAnimation(OpacityProperty, on
                ? new DoubleAnimation(1, 0.22, Ms(520)) { BeginTime = Ms(i * 170), AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever }
                : null);
    }

    private void Shake()
    {
        var a = new DoubleAnimationUsingKeyFrames { Duration = Ms(420) };
        double[] xs = [-7, 6, -4, 3, -1, 0];
        for (var i = 0; i < xs.Length; i++) a.KeyFrames.Add(new LinearDoubleKeyFrame(xs[i], KeyTime.FromTimeSpan(Ms(70 * (i + 1)))));
        HeroShake.BeginAnimation(TranslateTransform.XProperty, a);
    }

    private static void Reveal(FrameworkElement el)
    {
        if (!Motion) return;
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(220)));
        el.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-9, 0, Ms(320)) { EasingFunction = new BackEase { Amplitude = 0.5 } });
    }

    // ---- 按住注销（ui-moments: Hold to Confirm，1.1 秒） ----
    private void WireHoldToLogout()
    {
        LogoutBtn.PreviewMouseLeftButtonDown += (_, _) => BeginHold();
        LogoutBtn.PreviewMouseLeftButtonUp += (_, _) => EndHold();
        LogoutBtn.MouseLeave += (_, _) => EndHold();
        LogoutBtn.LostKeyboardFocus += (_, _) => EndHold();
        LogoutBtn.PreviewKeyDown += (_, e) => { if (e.Key is Key.Space or Key.Enter) { e.Handled = true; if (!e.IsRepeat) BeginHold(); } };
        LogoutBtn.PreviewKeyUp += (_, e) => { if (e.Key is Key.Space or Key.Enter) { e.Handled = true; EndHold(); } };
    }

    private void BeginHold()
    {
        if (_holding || !LogoutBtn.IsEnabled) return;
        _holding = true;
        var ticket = ++_holdTicket;
        var fill = new DoubleAnimation(0, 1, Ms(1100));
        fill.Completed += (_, _) =>
        {
            if (ticket != _holdTicket || !_holding) return;
            _holding = false; FillHold(0, 260); Logout();
        };
        HoldEdge.BeginAnimation(GradientStop.OffsetProperty, fill);
        HoldRest.BeginAnimation(GradientStop.OffsetProperty, fill);
    }

    private void EndHold()
    {
        if (!_holding) return;
        _holding = false; _holdTicket++;
        if (HoldEdge.Offset < 0.25) Toast("按住「按住注销」约 1 秒即可下线", "#C3CEE0");
        FillHold(0, 220);
    }

    private void FillHold(double to, int ms)
    {
        var a = new DoubleAnimation(to, Ms(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        HoldEdge.BeginAnimation(GradientStop.OffsetProperty, a);
        HoldRest.BeginAnimation(GradientStop.OffsetProperty, a);
    }

    private async void CopyIp_Click(object s, RoutedEventArgs e)
    {
        if (!System.Net.IPAddress.TryParse(InfoIp.Text, out _)) return;
        try { Clipboard.SetText(InfoIp.Text); } catch { Toast("复制失败，剪贴板被占用", "#FB7185"); return; }
        var ticket = ++_copyTicket;
        IpLabel.Text = "✓ 已复制"; IpLabel.Foreground = Brush("#34D399");
        await Task.Delay(1400);
        if (ticket == _copyTicket) { IpLabel.Text = "本机 IP"; IpLabel.Foreground = Brush("#8B99B0"); }
    }

    private void StartAutoClose()
    {
        if (_config.AutoCloseSeconds <= 0 || SettingsPanel.Visibility == Visibility.Visible) return;
        _closeCancelled = false; _closeRemain = _config.AutoCloseSeconds; _hoverPaused = IsMouseOver;
        TideScale.BeginAnimation(ScaleTransform.ScaleXProperty, null); TideScale.ScaleX = 1;
        UpdateCloseText(); AutoCloseBar.Visibility = Visibility.Visible; _closeTimer.Start();
    }
    private void StopAutoClose() { _closeTimer.Stop(); AutoCloseBar.Visibility = Visibility.Collapsed; }
    private void UpdateCloseText()
    {
        AutoCloseText.Text = _hoverPaused ? $"已暂停自动关闭（剩余 {_closeRemain} 秒，移开鼠标继续）" : $"{_closeRemain} 秒后自动关闭（移入鼠标暂停）";
        var total = Math.Max(1, _config.AutoCloseSeconds);
        var target = (_hoverPaused ? _closeRemain : _closeRemain - 1) / (double)total;
        TideScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(target, Ms(_hoverPaused ? 180 : 1000)));
    }

    private void Window_MouseEnter(object s, MouseEventArgs e) { if (_closeTimer.IsEnabled) { _hoverPaused = true; UpdateCloseText(); } }
    private void Window_MouseLeave(object s, MouseEventArgs e) { if (_closeTimer.IsEnabled && !_closeCancelled) { _hoverPaused = false; UpdateCloseText(); } }
    private void KeepOpen_Click(object s, RoutedEventArgs e) { _closeCancelled = true; StopAutoClose(); }
    private void Close_Click(object s, RoutedEventArgs e) { _cts?.Cancel(); Close(); }
    private void Reconnect_Click(object s, RoutedEventArgs e) { if (_connecting) _cts?.Cancel(); else _ = StartConnectAsync(); }
    private void ToggleSettings_Click(object s, RoutedEventArgs e) => SetSettingsVisible(SettingsPanel.Visibility != Visibility.Visible);

    private void Card_MouseLeftButtonDown(object s, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        for (var c = e.OriginalSource as DependencyObject; c is not null; c = VisualTreeHelper.GetParent(c))
            if (c is TextBoxBase or PasswordBox or ButtonBase) return;
        try { DragMove(); } catch { }
    }

    private async void Logout()
    {
        StopAutoClose(); LogoutBtn.IsEnabled = ReconnectBtn.IsEnabled = false; Toast("正在向校园网发送注销请求...", "#38BDF8");
        try
        {
            using var cts = new CancellationTokenSource(4000);
            var (ok, msg) = await _connector.LogoutAsync(_config, cts.Token);
            Toast(ok ? $"已注销：{msg}" : msg, ok ? "#FBBF24" : "#FB7185");
            if (ok) ApplySnapshot(new(ConnectionPhase.Idle, 0, "校园网已注销", $"{msg}，点击「重新连接」即可再次认证", _config.Ssid, null, InfoIp.Text, _config.PortalHost, "已下线", 0));
        }
        finally { LogoutBtn.IsEnabled = ReconnectBtn.IsEnabled = true; }
    }

    private void SetSettingsVisible(bool v)
    {
        var opening = v && SettingsPanel.Visibility != Visibility.Visible;
        SettingsPanel.Visibility = v ? Visibility.Visible : Visibility.Collapsed; SettingsLabel.Text = v ? "收起" : "设置";
        Animate(ChevronTurn, RotateTransform.AngleProperty, v ? 180 : 0, 260);
        if (opening) Reveal(SettingsPanel);
        if (v) { _closeCancelled = true; StopAutoClose(); LoadSettings(); }
    }
    private void UpdateBranding()
    {
        var ssid = _config.Ssid;
        var name = Campuses.DisplayName(_config);
        CampusBadge.Text = name;
        TitleText.Text = $"{(ssid.Length > 0 ? ssid : name)} 一键校园网";
        InfoSsid.Text = ssid.Length > 0 ? ssid : _config.LastSsid.Length > 0 ? _config.LastSsid : "当前 Wi-Fi";
    }

    // 设置里选了校区但还没点「保存」时的临时选择
    private CampusPreset? _pendingCampus;
    private string _pendingCarrier = "";

    private CampusPreset? ActiveCampus()
        => _pendingCampus ?? Campuses.FindById(_config.Campus) ?? Campuses.FindBySsid(SsidInput.Text);

    private void UpdateCampusUi()
    {
        var active = ActiveCampus();
        foreach (var b in new[] { CampusCczuBtn, CampusJlgBtn, CampusCzitBtn, CampusXzitBtn })
            b.Opacity = active is not null && active.Id == (string)b.Tag ? 1 : 0.5;
        var hasCarriers = active is { Carriers.Count: > 0 };
        CarrierRow.Visibility = hasCarriers ? Visibility.Visible : Visibility.Collapsed;
        foreach (var b in new[] { CarrierBtn0, CarrierBtn1, CarrierBtn2, CarrierBtn3 })
        {
            b.Visibility = active is null || active.Carriers.Any(x => x.Suffix == (string)b.Tag) ? Visibility.Visible : Visibility.Collapsed;
            b.Opacity = (string)b.Tag == _pendingCarrier ? 1 : 0.5;
        }
    }

    private void Campus_Click(object s, RoutedEventArgs e)
    {
        if (Campuses.FindById((string)((Button)s).Tag) is not { } c) return;
        _pendingCampus = c;
        SsidInput.Text = c.Ssid;
        HostInput.Text = c.Host;
        if (c.Carriers.Count == 0) _pendingCarrier = "";
        else if (c.Carriers.All(x => x.Suffix != _pendingCarrier)) _pendingCarrier = c.Carriers[0].Suffix;
        UpdateCampusUi();
    }

    private void Carrier_Click(object s, RoutedEventArgs e) { _pendingCarrier = (string)((Button)s).Tag; UpdateCampusUi(); }

    private void LoadSettings() { SsidInput.Text = _config.Ssid; UserInput.Text = _config.Username; PwdInput.Password = PwdPlainInput.Text = _config.Password; HostInput.Text = _config.PortalHost; AutoCloseInput.Text = _config.AutoCloseSeconds.ToString(); AutoStartToggle.IsChecked = AutoStart.IsEnabled(); _pendingCampus = null; _pendingCarrier = _config.Carrier; UpdateCampusUi(); }

    private void TogglePwd_Click(object s, RoutedEventArgs e)
    {
        _showPwd = !_showPwd;
        if (_showPwd) { PwdPlainInput.Text = PwdInput.Password; PwdInput.Visibility = Visibility.Collapsed; PwdPlainInput.Visibility = Visibility.Visible; TogglePwdBtn.Content = "隐藏"; }
        else { PwdInput.Password = PwdPlainInput.Text; PwdPlainInput.Visibility = Visibility.Collapsed; PwdInput.Visibility = Visibility.Visible; TogglePwdBtn.Content = "显示"; }
    }

    private void Save_Click(object s, RoutedEventArgs e)
    {
        _config.Ssid = SsidInput.Text; _config.Username = UserInput.Text; _config.Password = _showPwd ? PwdPlainInput.Text : PwdInput.Password;
        if (_pendingCampus is { } c)
        {
            _config.Campus = c.Id; _config.Protocol = c.Protocol; _config.PortalPagePort = c.PagePort; _config.PortalApiPort = c.ApiPort;
            if (c.AcName.Length > 0) _config.DefaultAcName = c.AcName;
        }
        _config.Carrier = ActiveCampus() is { Carriers.Count: > 0 } ? _pendingCarrier : "";
        _config.PortalHost = HostInput.Text; _config.AutoCloseSeconds = int.TryParse(AutoCloseInput.Text.Trim(), out var sec) ? sec : 3;
        _config.Normalize(); UpdateBranding();
        Toast(_config.TrySave() ? "配置已保存，正在重新连接..." : "配置写入失败，已临时生效", "#34D399");
        SetSettingsVisible(false); _ = StartConnectAsync();
    }

    // 开关即时生效，不需要点「保存」
    private void AutoStart_Click(object s, RoutedEventArgs e)
    {
        var on = AutoStartToggle.IsChecked == true;
        if (AutoStart.TrySet(on, out var err)) Toast(on ? "已开启开机自启动：开机后在后台联网，连上即退出" : "已关闭开机自启动", "#34D399");
        else { AutoStartToggle.IsChecked = AutoStart.IsEnabled(); Toast($"设置开机自启动失败：{err}", "#FB7185"); }
    }

    private void Shortcut_Click(object s, RoutedEventArgs e)
        => Toast(NetworkNative.TryCreateDesktopShortcut(out var p, out var err) ? $"已创建桌面快捷方式：{System.IO.Path.GetFileName(p)}" : $"创建快捷方式失败：{err}", err.Length == 0 ? "#34D399" : "#FB7185");

    private void OpenLog_Click(object s, RoutedEventArgs e)
    {
        if (!File.Exists(AppConfig.LogPath)) { Toast("暂时还没有日志文件", "#94A3B8"); return; }
        try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{AppConfig.LogPath}\"") { UseShellExecute = true }); }
        catch (Exception ex) { Toast($"打开日志失败：{ex.Message}", "#FB7185"); }
    }

    private void Toast(string msg, string hex) { ToastText.Text = msg; ToastText.Foreground = Brush(hex); ToastHost.Visibility = Visibility.Visible; Reveal(ToastHost); }
    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static SolidColorBrush Brush(string hex) { var b = new SolidColorBrush(Hex(hex)); b.Freeze(); return b; }
    protected override void OnClosed(EventArgs e) { _closeTimer.Stop(); _cts?.Cancel(); _cts?.Dispose(); base.OnClosed(e); }
}
