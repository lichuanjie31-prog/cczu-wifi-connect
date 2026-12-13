using System.Diagnostics;

namespace CczuWifiConnect.Core;

public enum ConnectionPhase { Idle, ConnectingWifi, WaitingIp, Authenticating, Connected, Failed }
public sealed record ConnectionSnapshot(ConnectionPhase Phase, int ActiveStep, string Headline, string Subtext, string Ssid, int? SignalQuality, string LocalIp, string PortalHost, string NetStatus, double ElapsedSeconds, bool IsCredentialError = false);

public sealed class Connector
{
    public async Task<ConnectionSnapshot> ConnectAsync(AppConfig cfg, Action<ConnectionSnapshot> report, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        ConnectionSnapshot Emit(ConnectionPhase p, int step, string h, string sub, string? ssid = null, int? sig = null, string? ip = null, string? host = null, string? net = null, bool cred = false)
        {
            var snap = new ConnectionSnapshot(p, step, h, sub, ssid ?? (cfg.Ssid.Length > 0 ? cfg.Ssid : "当前 Wi-Fi"), sig, ip ?? "--", host ?? cfg.PortalHost, net ?? "检测中...", sw.Elapsed.TotalSeconds, cred);
            report(snap);
            return snap;
        }

        try
        {
            var init = WlanNative.GetCurrentStatus();
            // Ssid 为空：不切换 Wi-Fi，直接用当前已连上的校园 Wi-Fi（常工各宿舍楼的 Wi-Fi 名称不同）
            // 若当前没连任何 Wi-Fi，就重连上次认证成功的那个（系统里已保存其配置），不让用户每次手动连
            var wanted = cfg.Ssid.Length > 0 ? cfg.Ssid : init.IsConnected ? "" : cfg.LastSsid;
            var needSwitch = wanted.Length > 0 && (!init.IsConnected || !init.CurrentSsid.Equals(wanted, StringComparison.OrdinalIgnoreCase));
            var target = wanted.Length > 0 ? wanted : init.IsConnected && init.CurrentSsid.Length > 0 ? init.CurrentSsid : "未连接 Wi-Fi";
            // 只有正连着别的 Wi-Fi 时，网卡上的 IP 才可能是“别的网络的旧 IP”。
            // 断开后重连 CCZU-CMCC，学校常常分回同一个 IP，不能把它当旧 IP 空等。
            var prevIp = needSwitch && init.IsConnected && init.HasAdapter ? NetworkNative.GetFastWlanIp(init.InterfaceGuid) : "";

            Emit(ConnectionPhase.ConnectingWifi, 1, needSwitch ? $"正在连接 {target}..." : $"已连上 {target}",
                needSwitch ? "正在自动切换到校园网 Wi-Fi..." : "正在读取本机校园网 IP...",
                init.IsConnected ? init.CurrentSsid : target, init.IsConnected ? init.SignalQuality : null, "--", cfg.PortalHost, "等待 Wi-Fi 就绪");

            var (wifiOk, wlan, wifiMsg) = await WlanNative.EnsureConnectedAsync(wanted,
                m => Emit(ConnectionPhase.ConnectingWifi, 1, $"正在连接 {target}...", m, target, null, "--", cfg.PortalHost, "正在关联 Wi-Fi"), ct);
            if (!wifiOk)
                return Emit(ConnectionPhase.Failed, 1, "Wi-Fi 连接失败", wifiMsg, wlan.CurrentSsid.Length > 0 ? wlan.CurrentSsid : target, wlan.IsConnected ? wlan.SignalQuality : null, "--", cfg.PortalHost, "未连上 Wi-Fi");

            Emit(ConnectionPhase.WaitingIp, 2, "正在获取校园网 IP...", $"Wi-Fi 已连上（信号 {wlan.SignalQuality}%），正在确认本机地址", wlan.CurrentSsid, wlan.SignalQuality, "--", cfg.PortalHost, "等待 DHCP 分配");
            var ipInfo = await NetworkNative.WaitForWlanIpAsync(wlan.InterfaceGuid,
                m => Emit(ConnectionPhase.WaitingIp, 2, "正在获取校园网 IP...", m, wlan.CurrentSsid, wlan.SignalQuality, "--", cfg.PortalHost, "等待 DHCP 分配"), ct);

            if (needSwitch && prevIp.Length > 0 && ipInfo.IpAddress == prevIp)
            {
                // 最多等 1 秒；万一仍是旧 IP，认证会失败，后备流程会重新读取网卡 IP 再试
                var end = Compat.TickMs + 1000;
                while (Compat.TickMs < end)
                {
                    ct.ThrowIfCancellationRequested();
                    await Task.Delay(100, ct);
                    var nextIp = NetworkNative.GetFastWlanIp(wlan.InterfaceGuid);
                    if (nextIp.Length > 0 && nextIp != prevIp) { ipInfo = ipInfo with { IpAddress = nextIp, FallbackIps = [nextIp] }; break; }
                }
            }
            if (ipInfo.IpAddress.Length == 0)
                return Emit(ConnectionPhase.Failed, 2, "未获取到本机 IP", "已关联校园 Wi-Fi，但长时间未分配到 IPv4 地址，请点击「重新连接」或检查网卡 DHCP 设置", wlan.CurrentSsid, wlan.SignalQuality, "--", cfg.PortalHost, "DHCP 超时");

            void Remember()
            {
                if (cfg.Ssid.Length == 0 && wlan.CurrentSsid.Length > 0 && !wlan.CurrentSsid.Equals(cfg.LastSsid, StringComparison.Ordinal))
                { cfg.LastSsid = wlan.CurrentSsid; cfg.TrySave(); }
            }

            // Fast Path: 1-RTT direct auth to known portal IP (0 DNS, 0 captive detour).
            Emit(ConnectionPhase.Authenticating, 3, "正在认证校园网...", $"本机 IP {ipInfo.IpAddress}，直连 {cfg.PortalHost} 提交认证", wlan.CurrentSsid, wlan.SignalQuality, ipInfo.IpAddress, cfg.PortalHost, "认证中...");
            var auth = await PortalProtocol.LoginDirectAsync(cfg, PortalProtocol.DefaultParams(cfg, ipInfo.IpAddress), ipInfo.FallbackIps, ct);

            // Fallback Path: discover portal host/AC dynamically if direct auth failed with non-credential error.
            if (!auth.Success && !auth.IsCredentialError)
            {
                if (NetworkNative.InspectNetwork(wlan.InterfaceGuid) is { IpAddress.Length: > 0 } curIp) ipInfo = curIp;
                var (online, ms, discovered) = await PortalProtocol.DiscoverPortalAsync(cfg, ipInfo.IpAddress, ct);
                if (online)
                {
                    Remember();
                    return Emit(ConnectionPhase.Connected, 4, "校园网已在线", $"无需重复认证，当前已可正常访问外网（耗时 {sw.Elapsed.TotalSeconds:F2} 秒）", wlan.CurrentSsid, wlan.SignalQuality, ipInfo.IpAddress, discovered.Host, ms is int m ? $"外网畅通 · {m} ms" : "外网畅通");
                }
                auth = await PortalProtocol.LoginDirectAsync(cfg, discovered, ipInfo.FallbackIps, ct);
            }

            if (auth.Success)
            {
                Remember();
                var done = Emit(ConnectionPhase.Connected, 4, auth.Title, $"{auth.Detail}（耗时 {sw.Elapsed.TotalSeconds:F2} 秒）",
                    wlan.CurrentSsid, wlan.SignalQuality, auth.UsedIp, auth.PortalHost, ipInfo.VirtualAdapters.Count > 0 ? "认证成功（代理活跃）" : "认证已通过");
                _ = Task.Run(async () =>
                {
                    if (await PortalProtocol.QuickPingLatencyAsync(auth.UsedIp, ct) is int latency && !ct.IsCancellationRequested)
                        report(done with { NetStatus = $"外网畅通 · {latency} ms" });
                }, ct);
                return done;
            }

            var detail = !auth.IsCredentialError && ipInfo.VirtualAdapters.Count > 0 && !auth.Detail.Contains("代理")
                && (auth.Title.Contains("不可达") || auth.Detail.Contains("不可达") || auth.Detail.Contains("无法识别") || auth.Detail.Contains("超时"))
                ? $"{auth.Detail}（检测到虚拟网卡 {string.Join("/", ipInfo.VirtualAdapters)}，建议将 {auth.PortalHost} 设为直连）" : auth.Detail;
            return Emit(ConnectionPhase.Failed, 3, auth.Title, detail, wlan.CurrentSsid, wlan.SignalQuality, auth.UsedIp.Length > 0 ? auth.UsedIp : ipInfo.IpAddress, auth.PortalHost, "认证未通过", auth.IsCredentialError);
        }
        catch (OperationCanceledException) { return Emit(ConnectionPhase.Idle, 0, "已取消连接", "操作已被取消，可点击「重新连接」再次尝试", net: "已取消"); }
        catch (Exception ex) { AppLogger.Error($"连接流程异常: {ex}"); return Emit(ConnectionPhase.Failed, 3, "连接过程出错", ex.Message, net: "发生异常"); }
    }

    public Task<(bool Ok, string Message)> LogoutAsync(AppConfig cfg, CancellationToken ct)
    {
        var ip = NetworkNative.GetFastWlanIp(WlanNative.GetCurrentStatus().InterfaceGuid);
        return ip.Length == 0 ? Task.FromResult((false, "当前未获取到有效无线 IP，无法发送注销请求")) : PortalProtocol.LogoutAsync(cfg, ip, ct);
    }
}
