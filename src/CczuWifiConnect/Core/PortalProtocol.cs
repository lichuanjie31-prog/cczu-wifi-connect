using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web.Script.Serialization;

namespace CczuWifiConnect.Core;

public enum PortalOutcome { Success, AlreadyOnline, CredentialError, Failure }
public sealed record PortalParams(string Host, string UserIp, string UserMac, string AcIp, string AcName, string Referer);
public sealed record AuthResult(PortalOutcome Outcome, string Title, string Detail, string PortalHost, string UsedIp, int? LatencyMs = null)
{
    public bool Success => Outcome is PortalOutcome.Success or PortalOutcome.AlreadyOnline;
    public bool IsCredentialError => Outcome == PortalOutcome.CredentialError;
}

internal readonly record struct RawHttpResponse(int StatusCode, string? Location, string? Charset, byte[] Body);

public static class PortalProtocol
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly string[] ProbeDomains = ["miui.com", "msftconnecttest.com", "msn.com", "microsoft.com"];
    private static readonly string[] OnlineTokens = ["already online", "already logged", "已经在线", "已在线"];
    private static readonly string[] CredTokens = ["密码", "口令", "账号", "用户不存在", "验证码", "ldap auth error"];

    public static PortalParams DefaultParams(AppConfig cfg, string ip)
        => new(cfg.PortalHost, ip, "000000000000", Campuses.FindById(cfg.Campus)?.AcIp ?? "", cfg.DefaultAcName,
               cfg.IsDrcom
                   ? $"http://{cfg.PortalHost}{(cfg.PortalPagePort == 80 ? "" : ":" + cfg.PortalPagePort)}/"
                   : $"http://{cfg.PortalHost}:{cfg.PortalPagePort}/a79.htm?wlanacname={Uri.EscapeDataString(cfg.DefaultAcName)}&ssid={Uri.EscapeDataString(cfg.Ssid)}");

    public static async Task<AuthResult> LoginDirectAsync(AppConfig cfg, PortalParams p, List<string> fallbacks, CancellationToken ct)
    {
        if (cfg.IsDrcom) return await LoginDrcomAsync(cfg, p, fallbacks, ct);
        var (user, pass) = (cfg.Username.Trim(), cfg.Password.Trim());
        if (user.Length == 0 || pass.Length == 0)
            return new(PortalOutcome.CredentialError, "未填写账号或密码", "请点击下方「设置」填写校园网账号和密码", p.Host, p.UserIp);

        var ips = fallbacks.Prepend(p.UserIp).Where(x => x.Length > 0).Distinct().ToList();
        if (ips.Count == 0) return new(PortalOutcome.Failure, "未获取到本机 IP", "无法获取校园网分配的 IPv4 地址", p.Host, "");

        var lastErr = "校园网认证失败";
        foreach (var ip in ips)
        {
            foreach (var acc in new[] { $",b,{user}", $",a,{user}", user })
            {
                ct.ThrowIfCancellationRequested();
                var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var path = "/eportal/?" + BuildQuery(("c", "Portal"), ("a", "login"), ("callback", $"dr{now + Compat.NextRandom(500, 10500)}"),
                    ("login_method", "1"), ("user_account", acc), ("user_password", pass), ("wlan_user_ip", ip), ("wlan_user_ipv6", ""),
                    ("wlan_user_mac", SanitizeMac(p.UserMac)), ("wlan_ac_ip", p.AcIp), ("wlan_ac_name", p.AcName),
                    ("jsVersion", "3.0"), ("v", now.ToString()), ("_", now.ToString()));

                AppLogger.Info($"发送认证请求: http://{p.Host}:{cfg.PortalApiPort}/eportal/?c=Portal&a=login&user_account={acc}&wlan_user_ip={ip}&wlan_ac_name={p.AcName}");
                RawHttpResponse resp;
                try { resp = await SendRawHttpGetAsync(ip, p.Host, cfg.PortalApiPort, path, p.Referer, 1800, ct); }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    lastErr = $"认证网关 {p.Host}:{cfg.PortalApiPort} 暂不可达：{ex.Message}";
                    AppLogger.Warn(lastErr);
                    return new(PortalOutcome.Failure, "认证网关不可达", lastErr, p.Host, ip);
                }

                var text = DecodePortalBytes(resp.Body, resp.Charset);
                AppLogger.Info($"认证接口返回 (HTTP {resp.StatusCode}): {TrimLine(text, 200)}");
                if (ParsePortalJsonp(text) is not var (res, code, msg)) { lastErr = $"网关返回格式无法识别（HTTP {resp.StatusCode}）"; continue; }

                var outcome = ClassifyPortalResponse(res, code, msg);
                if (outcome == PortalOutcome.Success) return new(outcome, "校园网已连接", msg.Length > 0 ? msg : "Portal 协议认证成功", p.Host, ip);
                if (outcome == PortalOutcome.AlreadyOnline) return new(outcome, "校园网已在线", msg.Length > 0 ? msg : "当前设备已通过认证", p.Host, ip);
                if (outcome == PortalOutcome.CredentialError) return new(outcome, "账号或密码错误", $"{(msg.Length > 0 ? msg : $"认证失败({code})")}（可在下方「设置」中修改）", p.Host, ip);
                lastErr = msg.Length > 0 ? msg : $"认证失败（错误码 {code}）";
            }
        }
        return new(PortalOutcome.Failure, "校园网认证失败", lastErr, p.Host, ips[0]);
    }

    public static async Task<(bool Ok, string Message)> LogoutAsync(AppConfig cfg, string localIp, CancellationToken ct)
    {
        if (cfg.IsDrcom) return await LogoutDrcomAsync(cfg, localIp, ct);
        var acc = cfg.Username.Trim() is { Length: > 0 } u ? $",b,{u}" : "drcom";
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var path = "/eportal/?" + BuildQuery(("c", "Portal"), ("a", "logout"), ("callback", $"dr{now + Compat.NextRandom(500, 9999)}"),
            ("login_method", "1"), ("user_account", acc), ("user_password", "123"), ("ac_logout", "0"),
            ("wlan_user_ip", localIp), ("wlan_user_ipv6", ""), ("wlan_vlan_id", "0"), ("wlan_user_mac", "000000000000"),
            ("wlan_ac_ip", ""), ("wlan_ac_name", cfg.DefaultAcName), ("jsVersion", "3.0"), ("v", now.ToString()), ("_", now.ToString()));
        try
        {
            var resp = await SendRawHttpGetAsync(localIp, cfg.PortalHost, cfg.PortalApiPort, path, "", 2500, ct);
            var text = DecodePortalBytes(resp.Body, resp.Charset);
            AppLogger.Info($"注销返回: {TrimLine(text, 180)}");
            if (ParsePortalJsonp(text) is var (res, _, msg))
                return ClassifyPortalResponse(res, "", msg) == PortalOutcome.Success
                    ? (true, msg.Length > 0 ? msg : "已注销校园网会话") : (false, msg.Length > 0 ? msg : "注销未成功");
            return (true, "已发送注销请求");
        }
        catch (Exception ex) { return (false, $"无法连接注销接口（{cfg.PortalHost}:{cfg.PortalApiPort}）：{ex.Message}"); }
    }

    // ===== Dr.COM 本地认证（常工）：GET http://网关/drcom/login，返回 dr1003({"result":1,...}) =====

    internal static string BuildDrcomLoginPath(string account, string password, long now)
        => "/drcom/login?" + BuildQuery(("callback", $"dr{now % 100000}"), ("DDDDD", account), ("upass", password), ("0MKKey", "123456"),
            ("R1", "0"), ("R2", ""), ("R3", "0"), ("R6", "0"), ("para", "00"), ("v6ip", ""), ("terminal_type", "1"),
            ("lang", "zh-cn"), ("jsVersion", "4.X"), ("v", Compat.NextRandom(500, 10500).ToString()), ("lang", "zh"));

    /// <summary>解析 Dr.COM 本地认证返回里的 result / msg / msga。</summary>
    internal static (string Result, string Msg, string Msga)? ParseDrcomJsonp(string text)
    {
        var s = (text ?? "").Trim();
        var (start, end) = (s.IndexOf('{'), s.LastIndexOf('}'));
        if (start < 0 || end <= start) return null;
        var obj = s.Substring(start, end - start + 1);
        if (obj.IndexOf('\\') < 0)
        {
            var (res, msg, msga) = (ScanFlatJsonProp(obj, "result"), ScanFlatJsonProp(obj, "msg"), ScanFlatJsonProp(obj, "msga"));
            if (res.Length > 0 || msg.Length > 0 || msga.Length > 0) return (res, msg, msga);
        }
        try
        {
            if (new JavaScriptSerializer().DeserializeObject(obj) is not IDictionary<string, object> r) return null;
            return (ReadProp(r, "result"), ReadProp(r, "msg"), ReadProp(r, "msga"));
        }
        catch { return null; }
    }

    internal static (PortalOutcome Outcome, string Message) ClassifyDrcomResponse(string result, string msg, string msga)
    {
        if (result.Equals("1", StringComparison.OrdinalIgnoreCase) || result.Equals("ok", StringComparison.OrdinalIgnoreCase)) return (PortalOutcome.Success, "");
        msga = msga.Trim();
        int.TryParse(msg.Trim(), out var code);
        switch (code)
        {
            case 0 or 1:
                if (msga.Length == 0) return (PortalOutcome.CredentialError, "账号或密码不对，请重新输入");
                if (msga == "error0") return (PortalOutcome.Failure, "本 IP 不允许 Web 方式登录");
                if (msga == "error1") return (PortalOutcome.Failure, "本账号不允许 Web 方式登录");
                if (msga.Contains("userid error", StringComparison.OrdinalIgnoreCase) || CredTokens.Any(t => msga.Contains(t, StringComparison.OrdinalIgnoreCase)))
                    return (PortalOutcome.CredentialError, msga);
                return (PortalOutcome.Failure, FriendlyGatewayMessage(msga));
            case 2: return (PortalOutcome.Failure, "该账号正在使用中（可能在别的设备上登录），请先下线或联系网管");
            case 3: return (PortalOutcome.Failure, "本账号只能在指定地址使用");
            case 4: return (PortalOutcome.Failure, "本账号费用超支或时长流量超过限制");
            case 5: return (PortalOutcome.Failure, "本账号暂停使用");
            case 6: return (PortalOutcome.Failure, "认证系统缓存已满，请稍后再试");
            default: return (PortalOutcome.Failure, msga.Length > 0 ? msga : $"认证失败（错误码 {msg}）");
        }
    }

    private static async Task<AuthResult> LoginDrcomAsync(AppConfig cfg, PortalParams p, List<string> fallbacks, CancellationToken ct)
    {
        var (user, pass) = (cfg.Username.Trim(), cfg.Password.Trim());
        if (user.Length == 0 || pass.Length == 0)
            return new(PortalOutcome.CredentialError, "未填写账号或密码", "请点击下方「设置」填写校园网账号和密码", p.Host, p.UserIp);

        var ips = fallbacks.Prepend(p.UserIp).Where(x => x.Length > 0).Distinct().ToList();
        if (ips.Count == 0) return new(PortalOutcome.Failure, "未获取到本机 IP", "无法获取校园网分配的 IPv4 地址", p.Host, "");

        var account = user + cfg.Carrier;
        var lastErr = "校园网认证失败";
        var gwSaysOnline = false;
        foreach (var ip in ips)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                // 网关说“在线”不等于真的能上网（可能是残留会话），所以以外网探测为准
                if (await QuickPingLatencyAsync(ip, ct) is int ms)
                    return new(PortalOutcome.AlreadyOnline, "校园网已在线", $"外网已畅通（{ms} ms），无需重复认证", p.Host, ip);
                var st = await SendRawHttpGetAsync(ip, p.Host, cfg.PortalPagePort, "/drcom/chkstatus?callback=dr1002&jsVersion=4.X", p.Referer, 2500, ct);
                var stText = DecodePortalBytes(st.Body, st.Charset);
                AppLogger.Info($"在线状态接口返回 (HTTP {st.StatusCode}): {TrimLine(stText, 200)}");
                gwSaysOnline = ParseDrcomJsonp(stText) is var (sres, _, _) && sres == "1";
                if (gwSaysOnline) AppLogger.Warn("网关记录本机在线，但外网探测不通，继续提交认证");

                var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                // 网页端 loadConfig 的 login_method=1 走门户 API（:801/eportal/portal/login）；只有它能真正放行外网，
                // 本地 /drcom/login 仅登记会话。所以优先用门户 API，不可用/无法识别时再退回本地接口。
                PortalOutcome outcome; string detail;
                var portalTry = await TryEportalPortalLoginAsync(cfg, p, ip, PortalAccount(cfg, account), pass, now, ct);
                if (portalTry is { } pt)
                {
                    (outcome, detail) = pt;
                }
                else
                {
                    AppLogger.Info($"发送认证请求: http://{p.Host}:{cfg.PortalPagePort}/drcom/login?DDDDD={account}&wlan_user_ip={ip}");
                    var resp = await SendRawHttpGetAsync(ip, p.Host, cfg.PortalPagePort, BuildDrcomLoginPath(account, pass, now), p.Referer, 3000, ct);
                    var text = DecodePortalBytes(resp.Body, resp.Charset);
                    AppLogger.Info($"认证接口返回 (HTTP {resp.StatusCode}): {TrimLine(text, 200)}");
                    if (ParseDrcomJsonp(text) is not var (res, msg, msga)) { lastErr = $"网关返回格式无法识别（HTTP {resp.StatusCode}）"; continue; }
                    (outcome, detail) = ClassifyDrcomResponse(res, msg, msga);
                }
                if (outcome == PortalOutcome.Success)
                {
                    // 登录返回成功后再确认一次外网是否真的通了，没通就如实告诉用户
                    await Task.Delay(300, ct);
                    var ms2 = await QuickPingLatencyAsync(ip, ct);
                    return ms2 is null
                        ? new(outcome, "认证已通过", "网关返回认证成功，但暂时还探测不到外网；若仍无法上网，请在浏览器打开 http://" + p.Host + " 点「注销」后重试", p.Host, ip)
                        : new(outcome, "校园网已连接", "Dr.COM 认证成功", p.Host, ip);
                }
                if (outcome == PortalOutcome.CredentialError) return new(outcome, "账号或密码错误", $"{detail}（可在下方「设置」中修改；运营商是否选对也会影响）", p.Host, ip);
                lastErr = gwSaysOnline ? detail + "（网关显示本机已在线却上不了网，请在浏览器打开 http://" + p.Host + " 点「注销」后重试）" : detail;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                lastErr = $"认证网关 {p.Host}:{cfg.PortalPagePort} 暂不可达：{ex.Message}";
                AppLogger.Warn(lastErr);
                return new(PortalOutcome.Failure, "认证网关不可达", lastErr, p.Host, ip);
            }
        }
        return new(PortalOutcome.Failure, "校园网认证失败", lastErr, p.Host, ips[0]);
    }

    /// <summary>门户 API 用的账号：个别学校（徐工程）要求 ",0," 前缀；本地 /drcom/login 仍用原账号。</summary>
    internal static string PortalAccount(AppConfig cfg, string account)
        => (Campuses.FindById(cfg.Campus)?.AccountPrefix ?? "") + account;

    internal static string BuildEportalPortalLoginPath(string account, string password, string ip, string mac, string acIp, string acName, long now)
        => "/eportal/portal/login?" + BuildQuery(("callback", $"dr{now % 100000}"), ("login_method", "1"), ("user_account", account),
            ("user_password", password), ("wlan_user_ip", ip), ("wlan_user_ipv6", ""), ("wlan_user_mac", SanitizeMac(mac)),
            ("wlan_ac_ip", acIp), ("wlan_ac_name", acName), ("jsVersion", "4.2.1"), ("terminal_type", "1"), ("lang", "zh-cn"),
            ("v", Compat.NextRandom(500, 10500).ToString()), ("lang", "zh"));

    /// <summary>Dr.COM 4.x 门户 API 登录。返回 null 表示该接口不可用（让调用方退回本地 /drcom/login）。</summary>
    private static async Task<(PortalOutcome Outcome, string Detail)?> TryEportalPortalLoginAsync(
        AppConfig cfg, PortalParams p, string ip, string account, string pass, long now, CancellationToken ct)
    {
        try
        {
            var path = BuildEportalPortalLoginPath(account, pass, ip, p.UserMac, p.AcIp, p.AcName, now);
            AppLogger.Info($"发送认证请求(门户API): http://{p.Host}:{cfg.PortalApiPort}/eportal/portal/login?user_account={account}&wlan_user_ip={ip}");
            var resp = await SendRawHttpGetAsync(ip, p.Host, cfg.PortalApiPort, path, p.Referer, 3000, ct);
            var text = DecodePortalBytes(resp.Body, resp.Charset);
            AppLogger.Info($"门户API返回 (HTTP {resp.StatusCode}): {TrimLine(text, 200)}");
            if (ParsePortalJsonp(text) is not var (res, code, msg)) return null;
            var o = ClassifyPortalResponse(res, code, msg);
            return o switch
            {
                PortalOutcome.Success or PortalOutcome.AlreadyOnline => (PortalOutcome.Success, msg),
                PortalOutcome.CredentialError => (o, msg.Length > 0 ? msg : $"认证失败({code})"),
                _ => (o, msg.Length > 0 ? FriendlyGatewayMessage(msg) : $"认证失败（错误码 {code}）"),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            AppLogger.Warn($"门户API不可用，改用本地认证接口：{ex.Message}");
            return null;
        }
    }

    private static async Task<(bool Ok, string Message)> LogoutDrcomAsync(AppConfig cfg, string localIp, CancellationToken ct)
    {
        try
        {
            try
            {
                var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var lp = "/eportal/portal/logout?" + BuildQuery(("callback", $"dr{now % 100000}"), ("login_method", "1"), ("user_account", "drcom"),
                    ("user_password", "123"), ("ac_logout", "1"), ("register_mode", "1"), ("wlan_user_ip", localIp), ("wlan_user_ipv6", ""),
                    ("wlan_vlan_id", "1"), ("wlan_user_mac", "000000000000"), ("wlan_ac_ip", ""), ("wlan_ac_name", ""), ("jsVersion", "4.2.1"),
                    ("v", Compat.NextRandom(500, 10500).ToString()), ("lang", "zh"));
                var r0 = await SendRawHttpGetAsync(localIp, cfg.PortalHost, cfg.PortalApiPort, lp, "", 2500, ct);
                AppLogger.Info($"门户API注销返回: {TrimLine(DecodePortalBytes(r0.Body, r0.Charset), 180)}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { AppLogger.Warn($"门户API注销失败：{ex.Message}"); }
            var resp = await SendRawHttpGetAsync(localIp, cfg.PortalHost, cfg.PortalPagePort, "/drcom/logout?callback=dr1004&jsVersion=4.X", "", 2500, ct);
            var text = DecodePortalBytes(resp.Body, resp.Charset);
            AppLogger.Info($"注销返回: {TrimLine(text, 180)}");
            if (ParseDrcomJsonp(text) is var (res, _, _))
                return res == "1" ? (true, "已注销校园网会话") : (false, "注销未成功，可能当前不在线");
            return (true, "已发送注销请求");
        }
        catch (Exception ex) { return (false, $"无法连接注销接口（{cfg.PortalHost}:{cfg.PortalPagePort}）：{ex.Message}"); }
    }

    public static async Task<(bool AlreadyOnline, int? LatencyMs, PortalParams Params)> DiscoverPortalAsync(AppConfig cfg, string localIp, CancellationToken ct)
    {
        var baseP = DefaultParams(cfg, localIp);
        if (await IsFakeIpDnsAsync("connect.rom.miui.com", ct)) { AppLogger.Info("检测到 Clash Fake-IP，跳过域名探测"); return (false, null, baseP); }

        foreach (var (host, path) in new[] { ("connect.rom.miui.com", "/generate_204"), ("www.msftconnecttest.com", "/redirect") })
        {
            try
            {
                var sw = Stopwatch.StartNew();
                var resp = await SendRawHttpGetAsync(localIp, host, 80, path, "", 650, ct);
                sw.Stop();
                if (host == "connect.rom.miui.com" && resp.StatusCode == 204) return (true, (int)sw.ElapsedMilliseconds, baseP);
                var updated = ApplyRedirectParams(baseP, ExtractRedirectUrl(resp));
                if (updated != baseP) { AppLogger.Info($"捕获门户跳转: host={updated.Host} ip={updated.UserIp} ac={updated.AcName}"); return (false, null, updated); }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { }
        }
        return (false, null, baseP);
    }

    public static async Task<int?> QuickPingLatencyAsync(string localIp, CancellationToken ct)
    {
        try
        {
            if (await IsFakeIpDnsAsync("connect.rom.miui.com", ct)) return null;
            var sw = Stopwatch.StartNew();
            var resp = await SendRawHttpGetAsync(localIp, "connect.rom.miui.com", 80, "/generate_204", "", 900, ct);
            sw.Stop();
            return resp.StatusCode == 204 ? (int)sw.ElapsedMilliseconds : null;
        }
        catch { return null; }
    }

    internal static async Task<RawHttpResponse> SendRawHttpGetAsync(
        string sourceIp, string host, int port, string path, string referer, int timeoutMs, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);

        var targetIp = IPAddress.TryParse(host, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork
            ? parsed : (await ResolveAsync(host, cts.Token)).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)
                       ?? throw new SocketException((int)SocketError.HostNotFound);

        using var sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        if (IPAddress.TryParse(sourceIp, out var local) && local.AddressFamily == AddressFamily.InterNetwork)
            sock.Bind(new IPEndPoint(local, 0));
        using var abort = cts.Token.Register(sock.Close);
        using var ms = new MemoryStream(1024);
        try
        {
        await Task.Factory.FromAsync(sock.BeginConnect, sock.EndConnect, (EndPoint)new IPEndPoint(targetIp, port), null);

        var hostHdr = port == 80 ? host : $"{host}:{port}";
        var refHdr = string.IsNullOrEmpty(referer) ? "" : $"Referer: {referer}\r\n";
        var request = Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: {hostHdr}\r\n{refHdr}User-Agent: Mozilla/5.0\r\nAccept: */*\r\nConnection: close\r\n\r\n");
        await Task.Factory.FromAsync(sock.BeginSend(request, 0, request.Length, SocketFlags.None, null, null), sock.EndSend);

        var buf = new byte[8192];
        while (ms.Length <= 262_144)
        {
            var n = await Task.Factory.FromAsync(sock.BeginReceive(buf, 0, buf.Length, SocketFlags.None, null, null), sock.EndReceive);
            if (n == 0) break;
            ms.Write(buf, 0, n);
            // 有些网关（如 DrcomServer）无视 Connection: close，发完数据也不关连接；按 Content-Length 判断读完就收工
            if (IsResponseComplete(ms.GetBuffer(), (int)ms.Length)) break;
        }
        }
        catch (Exception) when (cts.IsCancellationRequested)
        {
            // 超时了，但如果已经收到完整响应，就别丢掉
            if (ms.Length > 0 && IsResponseComplete(ms.GetBuffer(), (int)ms.Length)) return ParseHttpResponse(ms.ToArray());
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException($"连接超时（{timeoutMs} 毫秒）");
        }
        cts.Token.ThrowIfCancellationRequested();
        return ParseHttpResponse(ms.ToArray());
    }

    private static async Task<IPAddress[]> ResolveAsync(string host, CancellationToken ct)
    {
        var lookup = Dns.GetHostAddressesAsync(host);
        if (await Task.WhenAny(lookup, Task.Delay(Timeout.Infinite, ct)) != lookup) throw new OperationCanceledException(ct);
        return await lookup;
    }

    /// <summary>响应头收齐，且正文已达到 Content-Length（或分块编码已到结尾）。</summary>
    internal static bool IsResponseComplete(byte[] data, int length)
    {
        var headEnd = -1;
        for (var i = 0; i + 3 < length; i++)
            if (data[i] == '\r' && data[i + 1] == '\n' && data[i + 2] == '\r' && data[i + 3] == '\n') { headEnd = i; break; }
        if (headEnd < 0) return false;
        var head = Encoding.ASCII.GetString(data, 0, headEnd);
        var bodyLen = length - (headEnd + 4);
        foreach (var line in head.Split(new[] { "\r\n" }, StringSplitOptions.None))
        {
            var c = line.IndexOf(':');
            if (c <= 0) continue;
            var (k, v) = (line.Substring(0, c).Trim(), line.Substring(c + 1).Trim());
            if (k.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out var len)) return bodyLen >= len;
            if (k.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) && v.Contains("chunked", StringComparison.OrdinalIgnoreCase))
                return length >= 5 && data[length - 5] == '0' && data[length - 4] == '\r' && data[length - 3] == '\n' && data[length - 2] == '\r' && data[length - 1] == '\n';
        }
        return false;
    }

    private static int IndexOfCrlf(byte[] data, int start)
    {
        for (var i = start; i + 1 < data.Length; i++)
            if (data[i] == '\r' && data[i + 1] == '\n') return i;
        return -1;
    }

    private static byte[] Slice(byte[] data, int start, int length)
    {
        var part = new byte[length];
        Array.Copy(data, start, part, 0, length);
        return part;
    }

    internal static RawHttpResponse ParseHttpResponse(byte[] raw)
    {
        var sep = IndexOfCrlf(raw, 0);
        while (sep >= 0 && IndexOfCrlf(raw, sep + 2) != sep + 2) sep = IndexOfCrlf(raw, sep + 2);
        if (sep < 0) return new(0, null, null, raw);
        var lines = Encoding.ASCII.GetString(raw, 0, sep).Split(new[] { "\r\n" }, StringSplitOptions.None);
        var first = lines[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var status = first.Length >= 2 && int.TryParse(first[1], out var st) ? st : 0;
        string? loc = null, cs = null;
        var chunked = false;
        var contentLen = -1;

        for (var i = 1; i < lines.Length; i++)
        {
            var c = lines[i].IndexOf(':');
            if (c <= 0) continue;
            var k = lines[i].Substring(0, c).Trim();
            var v = lines[i].Substring(c + 1).Trim();
            if (k.Equals("Location", StringComparison.OrdinalIgnoreCase)) loc = v;
            else if (k.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) && v.Contains("chunked", StringComparison.OrdinalIgnoreCase)) chunked = true;
            else if (k.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) int.TryParse(v, out contentLen);
            else if (k.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) && v.IndexOf("charset=", StringComparison.OrdinalIgnoreCase) is >= 0 and var ci)
            {
                var sub = v.Substring(ci + 8);
                var si = sub.IndexOf(';');
                cs = (si >= 0 ? sub.Substring(0, si) : sub).Trim().Trim('"');
            }
        }

        var bodyStart = sep + 4;
        var available = raw.Length - bodyStart;
        var body = chunked ? DecodeChunked(Slice(raw, bodyStart, available))
            : Slice(raw, bodyStart, contentLen >= 0 && contentLen <= available ? contentLen : available);
        return new(status, loc, cs, body);
    }

    internal static byte[] DecodeChunked(byte[] src)
    {
        using var ms = new MemoryStream(src.Length);
        var pos = 0;
        while (pos < src.Length && IndexOfCrlf(src, pos) is >= 0 and var crlf)
        {
            var szLine = Encoding.ASCII.GetString(src, pos, crlf - pos).Split(';')[0].Trim();
            if (!int.TryParse(szLine, NumberStyles.HexNumber, null, out var len) || len <= 0) break;
            pos = crlf + 2;
            var take = Math.Min(len, src.Length - pos);
            ms.Write(src, pos, take);
            pos += take + (pos + take + 2 <= src.Length && src[pos + take] == '\r' && src[pos + take + 1] == '\n' ? 2 : 0);
        }
        return ms.ToArray();
    }

    internal static string DecodePortalBytes(byte[] bytes, string? charset)
    {
        if (bytes.Length == 0) return "";
        if (!string.IsNullOrWhiteSpace(charset))
            try { return Encoding.GetEncoding(charset.Trim().Trim('"')).GetString(bytes); } catch { }
        try
        {
            var utf8 = StrictUtf8.GetString(bytes);
            // Any 2-byte UTF-8 sequence maps to U+0080..U+07FF (e.g. GBK "证校" = D6 A4 D0 A3 -> "֤У", "没全" -> "ûȫ").
            if (!utf8.Any(IsCjk) && utf8.Any(c => c is >= '\u0080' and <= '\u07FF'))
            {
                var gbk = Encoding.GetEncoding("gb18030").GetString(bytes);
                if (gbk.Any(IsCjk) && gbk.All(IsValidErrorChar)) return gbk;
            }
            return utf8;
        }
        catch (DecoderFallbackException)
        {
            try { return Encoding.GetEncoding("gb18030").GetString(bytes); } catch { return Encoding.UTF8.GetString(bytes); }
        }
    }

    internal static (string Result, string RetCode, string Message)? ParsePortalJsonp(string text)
    {
        var s = (text ?? "").Trim();
        var (start, end) = (s.IndexOf('{'), s.LastIndexOf('}'));
        if (start < 0 || end <= start) return null;
        var obj = s.Substring(start, end - start + 1);
        // Fast-path scan for flat Dr.COM JSON objects (falls back to a full parser only if escaped quotes/unicode).
        if (obj.IndexOf('\\') < 0)
        {
            var res = ScanFlatJsonProp(obj, "result");
            var code = ScanFlatJsonProp(obj, "ret_code");
            var msg = ScanFlatJsonProp(obj, "msg");
            if (msg.Length == 0) msg = ScanFlatJsonProp(obj, "ret_msg");
            if (msg.Length == 0) msg = ScanFlatJsonProp(obj, "message");
            if (res.Length > 0 || code.Length > 0 || msg.Length > 0)
                return (res, code, TryDecodeBase64Error(msg));
        }
        try
        {
            if (new JavaScriptSerializer().DeserializeObject(obj) is not IDictionary<string, object> r) return null;
            var msg = ReadProp(r, "msg");
            if (msg.Length == 0) msg = ReadProp(r, "ret_msg");
            if (msg.Length == 0) msg = ReadProp(r, "message");
            return (ReadProp(r, "result"), ReadProp(r, "ret_code"), TryDecodeBase64Error(msg));
        }
        catch { return null; }
    }

    private static string ScanFlatJsonProp(string json, string key)
    {
        for (var pos = 0; pos < json.Length;)
        {
            var q1 = json.IndexOf('"', pos);
            if (q1 < 0) return "";
            pos = q1 + 1;
            var q2 = json.IndexOf('"', pos);
            if (q2 < 0) return "";
            var name = json.Substring(pos, q2 - pos);
            pos = q2 + 1;
            while (pos < json.Length && json[pos] <= ' ') pos++;
            if (pos >= json.Length || json[pos++] != ':') continue;
            while (pos < json.Length && json[pos] <= ' ') pos++;
            if (pos >= json.Length) return "";

            string val;
            if (json[pos] == '"')
            {
                var ve = json.IndexOf('"', ++pos);
                if (ve < 0) return "";
                val = json.Substring(pos, ve - pos); pos = ve + 1;
            }
            else
            {
                var vs = pos;
                while (pos < json.Length && json[pos] is not (',' or '}' or ' ' or '\r' or '\n' or '\t')) pos++;
                val = json.Substring(vs, pos - vs);
                if (val == "null") val = "";
            }
            if (name == key) return val;
        }
        return "";
    }

    internal static string TryDecodeBase64Error(string msg)
    {
        if (string.IsNullOrWhiteSpace(msg) || msg.Length < 8 || msg.Length % 4 != 0 || msg.Any(c => !Compat.IsAsciiLetterOrDigit(c) && c is not ('+' or '/' or '=')))
            return msg;
        try
        {
            var decoded = DecodePortalBytes(Convert.FromBase64String(msg), null);
            if (decoded.Length > 0 && decoded.All(IsValidErrorChar) && (decoded.Contains(' ') || decoded.Any(IsCjk)))
                return decoded.Trim();
        }
        catch { }
        return msg;
    }

    /// <summary>把网关返回的 chuserid/userid errorN 之类的内部提示翻译成用户能看懂的话（保留原始码便于反馈）。</summary>
    internal static string FriendlyGatewayMessage(string msg)
    {
        var m = System.Text.RegularExpressions.Regex.Match(msg ?? "", @"chuserid\s*error\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success
            ? $"网关拒绝了该账号的登录（{msg.Trim()}）。请到校园网自助服务页检查：账号是否欠费/停用、已登录设备数是否超限、账号是否绑定了其他设备；并确认账号、运营商和密码无误"
            : msg;
    }

    internal static PortalOutcome ClassifyPortalResponse(string result, string retCode, string msg)
    {
        if (result.Equals("1", StringComparison.OrdinalIgnoreCase) || result.Equals("ok", StringComparison.OrdinalIgnoreCase) || result.Equals("true", StringComparison.OrdinalIgnoreCase))
            return PortalOutcome.Success;
        if (retCode == "2" || OnlineTokens.Any(t => msg.Contains(t, StringComparison.OrdinalIgnoreCase)))
            return PortalOutcome.AlreadyOnline;
        if (retCode is "3" or "4" || CredTokens.Any(t => msg.Contains(t, StringComparison.OrdinalIgnoreCase)))
            return PortalOutcome.CredentialError;
        return PortalOutcome.Failure;
    }

    internal static string ExtractRedirectUrl(RawHttpResponse resp)
    {
        if (resp.StatusCode is >= 300 and < 400 && !string.IsNullOrWhiteSpace(resp.Location)) return resp.Location.Trim();
        var body = DecodePortalBytes(resp.Body, resp.Charset);
        foreach (var marker in new[] { "<NextURL>", "location.href", "window.location", "url=" })
        {
            var i = body.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (i < 0) continue;
            var h = body.IndexOf("http://", i, StringComparison.OrdinalIgnoreCase);
            if (h < 0) h = body.IndexOf("https://", i, StringComparison.OrdinalIgnoreCase);
            if (h < 0 || h - i > 64) continue;
            var end = h;
            while (end < body.Length && body[end] is not ('\'' or '"' or '<' or '>' or ' ' or '\r' or '\n')) end++;
            return WebUtility.HtmlDecode(body[h..end]);
        }
        return "";
    }

    internal static PortalParams ApplyRedirectParams(PortalParams cur, string redirectUrl)
    {
        var decoded = redirectUrl.Contains('&') && redirectUrl.Contains("&amp;", StringComparison.OrdinalIgnoreCase)
            ? WebUtility.HtmlDecode(redirectUrl).Trim() : redirectUrl.Trim();
        if (!Uri.TryCreate(decoded, UriKind.Absolute, out var uri)
            || string.IsNullOrWhiteSpace(uri.Host) || ProbeDomains.Any(d => uri.Host.Contains(d, StringComparison.OrdinalIgnoreCase)))
            return cur;

        string ip = cur.UserIp, mac = cur.UserMac, acIp = cur.AcIp, acName = cur.AcName;
        var q = uri.Query.TrimStart('?');
        while (q.Length > 0)
        {
            var amp = q.IndexOf('&');
            var seg = amp >= 0 ? q[..amp] : q;
            q = amp >= 0 ? q[(amp + 1)..] : "";
            var eq = seg.IndexOf('=');
            if (eq <= 0) continue;
            var k = seg[..eq];
            var rawVal = seg[(eq + 1)..].Trim();
            if (rawVal.Length == 0) continue;
            var v = rawVal.IndexOf('%') >= 0 ? Uri.UnescapeDataString(rawVal) : rawVal;

            if (k.Equals("wlanuserip", StringComparison.OrdinalIgnoreCase) || k.Equals("userip", StringComparison.OrdinalIgnoreCase) || k.Equals("ip", StringComparison.OrdinalIgnoreCase) || k.Equals("user-ip", StringComparison.OrdinalIgnoreCase))
            {
                if (IPAddress.TryParse(v, out var pip) && NetworkNative.IsUsableCampusIpv4(pip)) ip = pip.ToString();
            }
            else if (k.Equals("wlanusermac", StringComparison.OrdinalIgnoreCase) || k.Equals("usermac", StringComparison.OrdinalIgnoreCase) || k.Equals("mac", StringComparison.OrdinalIgnoreCase))
                mac = SanitizeMac(v);
            else if (k.Equals("wlanacip", StringComparison.OrdinalIgnoreCase) || k.Equals("acip", StringComparison.OrdinalIgnoreCase))
                acIp = v;
            else if (k.Equals("wlanacname", StringComparison.OrdinalIgnoreCase) || k.Equals("sysname", StringComparison.OrdinalIgnoreCase))
                acName = v;
        }
        return new(uri.Host, ip, mac, acIp, acName, uri.ToString());
    }

    internal static string SanitizeMac(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "000000000000";
        var hex = new char[12];
        var idx = 0;
        foreach (var c in raw)
        {
            if (c is ':' or '-' or ' ') continue;
            if (!Compat.IsAsciiHexDigit(c) || idx >= 12) return "000000000000";
            hex[idx++] = char.ToLowerInvariant(c);
        }
        return idx == 12 ? new string(hex) : "000000000000";
    }

    internal static string BuildQuery(params (string K, string V)[] pairs)
        => string.Join("&", pairs.Select(p => $"{Uri.EscapeDataString(p.K)}={Uri.EscapeDataString(p.V ?? "")}"));

    private static async Task<bool> IsFakeIpDnsAsync(string host, CancellationToken ct)
    {
        try { using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct); cts.CancelAfter(300); return (await ResolveAsync(host, cts.Token)).Any(NetworkNative.IsFakeIp); }
        catch { return false; }
    }

    private static string ReadProp(IDictionary<string, object> o, string k) => !o.TryGetValue(k, out var p) ? ""
        : p switch
        {
            string text => text,
            bool flag => flag ? "true" : "false",
            int or long or decimal or double => Convert.ToString(p, CultureInfo.InvariantCulture) ?? "",
            _ => ""
        };

    private static bool IsCjk(char c) => c is >= '\u4E00' and <= '\u9FFF';
    private static bool IsValidErrorChar(char c) => IsCjk(c) || Compat.IsAsciiLetterOrDigit(c) || c is ' ' or '.' or '_' or '-' or ':' or '!' or ',' or '(' or ')' or '，' or '。' or '！' or '：' or '（' or '）';
    private static string TrimLine(string s, int max) { var t = s.Replace('\r', ' ').Replace('\n', ' ').Trim(); return t.Length <= max ? t : t[..max] + "..."; }
}
