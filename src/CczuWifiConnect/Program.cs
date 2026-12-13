using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using CczuWifiConnect.Core;

namespace CczuWifiConnect;

public static class Program
{
    private const string MutexName = "Local\\CCZU_CMCC_OneClick_SingleInstance", WakeName = "Local\\CCZU_CMCC_OneClick_WakeEvent";

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--diag", StringComparison.OrdinalIgnoreCase))) { RunDiagnostics(args); return 0; }

        var startup = args.Any(a => a.Equals(AutoStart.Argument, StringComparison.OrdinalIgnoreCase));
        using var mutex = new Mutex(true, MutexName, out var isFirst);
        if (!isFirst) { if (!startup) try { using var ev = EventWaitHandle.OpenExisting(WakeName); ev.Set(); } catch { } return 0; }
        RunGui(mutex, startup);
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunGui(Mutex mutex, bool startup)
    {
        var config = AppConfig.LoadOrCreate();
        var earlyCts = new CancellationTokenSource();
        var earlySnaps = new List<ConnectionSnapshot>();
        var earlyLock = new object();
        Action<ConnectionSnapshot>? uiSink = null;

        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeName);
        Task<ConnectionSnapshot> Connect() => Task.Run(() => new Connector().ConnectAsync(config, snap =>
        {
            Action<ConnectionSnapshot>? sink;
            lock (earlyLock) { earlySnaps.Add(snap); sink = uiSink; }
            sink?.Invoke(snap);
        }, earlyCts.Token));

        Task<ConnectionSnapshot> earlyTask;
        if (!startup) earlyTask = Connect();
        else
        {
            // 开机静默启动：不显示窗口。期间用户双击了程序，或结果需要处理时才弹出
            var nearby = WlanNative.WaitForNetworkAsync(config.Ssid.Length > 0 ? config.Ssid : config.LastSsid, earlyCts.Token);
            var woken = WaitHandle.WaitAny([wake, ((IAsyncResult)nearby).AsyncWaitHandle]) == 0;
            if (!woken && !nearby.GetAwaiter().GetResult())
            {
                AppLogger.Info($"开机启动：附近没有 {config.Ssid}，直接退出"); AppLogger.Flush(); return;
            }
            earlyTask = Connect();
            if (!woken && WaitHandle.WaitAny([wake, ((IAsyncResult)earlyTask).AsyncWaitHandle]) != 0
                && !AutoStart.NeedsWindow(earlyTask.GetAwaiter().GetResult()))
            {
                AppLogger.Flush(); return;
            }
        }

        using var wakeCts = new CancellationTokenSource();
        var app = new App();
        app.InitializeComponent();
        var win = new MainWindow(config, earlyTask, earlyCts, sink => { lock (earlyLock) { uiSink = sink; return [.. earlySnaps]; } });

        _ = Task.Run(() => { WaitHandle[] h = [wake, wakeCts.Token.WaitHandle]; while (!wakeCts.IsCancellationRequested && WaitHandle.WaitAny(h) == 0) win.Dispatcher.Invoke(win.BringToFrontAndReconnect); });
        app.Run(win);
        wakeCts.Cancel(); earlyCts.Cancel(); AppLogger.Flush();
        try { mutex.ReleaseMutex(); } catch { }
    }

    private static void RunDiagnostics(string[] args)
    {
        var cfg = AppConfig.LoadOrCreate();
        var wlan = WlanNative.GetCurrentStatus();
        var profiles = wlan.HasAdapter ? WlanNative.GetSavedProfiles(wlan.InterfaceGuid) : [];
        var net = NetworkNative.InspectNetwork(wlan.InterfaceGuid);
        var fastIp = NetworkNative.GetFastWlanIp(wlan.InterfaceGuid);
        var text = $"""
            === 校园网一键联网 诊断报告 ===
            ConfigPath: {AppConfig.ConfigPath}
            TargetSSID: {cfg.Ssid}
            Portal: http://{cfg.PortalHost}:{cfg.PortalPagePort} (API :{cfg.PortalApiPort}, AC={cfg.DefaultAcName})
            WlanAdapter: {wlan.HasAdapter} | {wlan.Description} | Guid={wlan.InterfaceGuid}
            WlanConnected: {wlan.IsConnected} | CurrentSSID={wlan.CurrentSsid} | Signal={wlan.SignalQuality}% | BSSID={wlan.Bssid}
            TargetVisible: {(wlan.HasAdapter ? WlanNative.IsNetworkVisible(wlan.InterfaceGuid, cfg.Ssid)?.ToString() ?? "Unknown" : "Unknown")}
            AutoStart: {AutoStart.IsEnabled()}
            TargetProfileExists: {profiles.Any(p => p.Equals(cfg.Ssid, StringComparison.OrdinalIgnoreCase))} (Total={profiles.Count})
            FastWlanIp(MIB): {fastIp} | FullInspectIp: {net.IpAddress} (Adapter={net.AdapterName}, MAC={net.MacAddress})
            VirtualAdapters: {(net.VirtualAdapters.Count > 0 ? string.Join(", ", net.VirtualAdapters) : "None")}
            CodePageCheck: {Encoding.GetEncoding("gb18030").WebName}
            """;
        var idx = Array.FindIndex(args, a => a.Equals("--out", StringComparison.OrdinalIgnoreCase));
        if (idx >= 0 && idx + 1 < args.Length) File.WriteAllText(args[idx + 1], text, Encoding.UTF8);
        else Console.WriteLine(text);
    }
}

public partial class App : Application { }
