using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml.Linq;
using CczuWifiConnect.Core;

namespace CczuWifiConnect.Tests;

public static class BugPropertyTests
{
    private static readonly Encoding Gbk = Encoding.GetEncoding("gb18030");
    // Ambiguous GBK chars whose 2-byte GBK encodings are ALSO valid 2-byte UTF-8 sequences!
    private static readonly char[] AmbiguousGbkChars = ['全', '权', '劝', '泉', '确', '缺', '群', '然', '染', '没', '每'];
    private static readonly char[] NormalChineseChars = ['认', '证', '成', '功', '密', '码', '错', '误', '账', '号', '已', '在', '线', '校', '园', '网', '注', '销'];

    public static async Task RunAllAsync()
    {
        // P1: Bug #1 (2026-12-04 real outage: 172.29.212.1/21 rejected by naive .0/.1/.255 filter)
        Prop.ForAll("P1.CIDR_RFC4632_ExactHostValidity", 2000, rng =>
        {
            byte[] b = [(byte)rng.Next(256), (byte)rng.Next(256), (byte)rng.Next(256), (byte)rng.Next(256)];
            // Inject high frequency of .0, .1, .255 octets inside /21, /20, /16, /24 subnets.
            if (rng.Next(3) == 0)
            {
                b[0] = 172; b[1] = 29; b[2] = (byte)rng.Next(208, 216);
                b[3] = (byte)(rng.Next(3) switch { 0 => 0, 1 => 1, _ => 255 });
            }
            var prefix = rng.Next(4) == 0 ? 21 : rng.Next(1, 33);
            return (Ip: new IPAddress(b), Prefix: prefix);
        }, x =>
        {
            var b = x.Ip.GetAddressBytes();
            var reserved = b[0] is 0 or 127 || b[0] >= 224 || (b[0] == 169 && b[1] == 254) || (b[0] == 198 && b[1] is 18 or 19);
            uint v = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
            var netOrBcast = x.Prefix is >= 1 and <= 30 && (
                (v & (~0u << (32 - x.Prefix))) == v ||
                ((v & (~0u << (32 - x.Prefix))) | ~(~0u << (32 - x.Prefix))) == v);
            var expected = !reserved && !netOrBcast;
            var actual = NetworkNative.IsUsableCampusIpv4(x.Ip, x.Prefix);
            return actual == expected ? (true, null) : (false, $"expected={expected} actual={actual} for {x.Ip}/{x.Prefix}");
        });

        // Concrete regression check for exact 2026-12-04 outage IP
        await Prop.CheckAsync("P1b.Regression_172_29_212_1_Slash21", () =>
        {
            var ok = NetworkNative.IsUsableCampusIpv4(IPAddress.Parse("172.29.212.1"), 21)
                && NetworkNative.IsUsableCampusIpv4(IPAddress.Parse("172.29.212.0"), 21)
                && NetworkNative.IsUsableCampusIpv4(IPAddress.Parse("172.29.212.255"), 21)
                && !NetworkNative.IsUsableCampusIpv4(IPAddress.Parse("172.29.208.0"), 21)
                && !NetworkNative.IsUsableCampusIpv4(IPAddress.Parse("172.29.215.255"), 21);
            return Task.FromResult((ok, ok ? null : "172.29.208.0/21 boundary failed"));
        });

        // P2: Bug #2 — Clash Fake-IP (198.18.0.0/15) exact characterization
        Prop.ForAll("P2.ClashFakeIp_ExactRange", 600, rng =>
        {
            var inRange = rng.Next(2) == 0;
            byte b0 = inRange ? (byte)198 : (byte)rng.Next(256);
            byte b1 = inRange ? (byte)rng.Next(18, 20) : (byte)rng.Next(256);
            return new IPAddress([b0, b1, (byte)rng.Next(256), (byte)rng.Next(256)]);
        }, ip =>
        {
            var b = ip.GetAddressBytes();
            var expectedFake = b[0] == 198 && b[1] is 18 or 19;
            var actualFake = NetworkNative.IsFakeIp(ip);
            var usable = NetworkNative.IsUsableCampusIpv4(ip, 24);
            return (actualFake == expectedFake && (!expectedFake || !usable))
                ? (true, null) : (false, $"fake={actualFake} usable={usable} for {ip}");
        });

        // P3: Bug #3 — Base64 error decoding (UTF-8 + GBK round-trip, never corrupt plain ASCII tokens)
        Prop.ForAll("P3.Base64Error_RoundTripAndNoFalsePositive", 400, rng =>
        {
            var mode = rng.Next(3);
            if (mode == 0) // Plain ASCII token (must NOT decode to mojibake)
            {
                const string alpha = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
                var len = new[] { 8, 12, 16 }[rng.Next(3)];
                return (Mode: 0, Input: new string(Enumerable.Range(0, len).Select(_ => alpha[rng.Next(alpha.Length)]).ToArray()), Expected: "");
            }
            if (mode == 1) // UTF-8 Base64 English/Chinese error
            {
                var plain = rng.Next(2) == 0
                    ? $"ldap auth error {rng.Next(100, 999)}"
                    : RandomFrom(rng, NormalChineseChars, rng.Next(2, 9));
                return (Mode: 1, Input: Convert.ToBase64String(Encoding.UTF8.GetBytes(plain)), Expected: plain);
            }
            // GBK Base64 Chinese error (counterexample fixed in v2!)
            var gbkPlain = RandomFrom(rng, NormalChineseChars, rng.Next(2, 9));
            return (Mode: 2, Input: Convert.ToBase64String(Gbk.GetBytes(gbkPlain)), Expected: gbkPlain);
        }, x =>
        {
            var actual = PortalProtocol.TryDecodeBase64Error(x.Input);
            if (x.Mode == 0)
            {
                var safe = actual == x.Input || actual.All(c => c >= 32 && c != '\uFFFD');
                return safe ? (true, null) : (false, $"corrupted ASCII token '{x.Input}' -> '{actual}'");
            }
            return actual == x.Expected ? (true, null) : (false, $"mode={x.Mode} expected='{x.Expected}' actual='{actual}'");
        });

        // P4: Bug #4 — UTF-8 vs GBK collision counterexample ("没全" = C3 BB C8 AB)
        Prop.ForAll("P4.Utf8_Gbk_CollisionDecoding", 400, rng =>
        {
            var useAmbiguous = rng.Next(2) == 0;
            var s = useAmbiguous
                ? RandomFrom(rng, AmbiguousGbkChars, rng.Next(2, 6))
                : RandomFrom(rng, NormalChineseChars, rng.Next(2, 10));
            return (Text: s, AsGbk: rng.Next(2) == 0);
        }, x =>
        {
            var bytes = x.AsGbk ? Gbk.GetBytes(x.Text) : Encoding.UTF8.GetBytes(x.Text);
            var decoded = PortalProtocol.DecodePortalBytes(bytes, null);
            return decoded == x.Text ? (true, null) : (false, $"asGbk={x.AsGbk} expected='{x.Text}' actual='{decoded}'");
        });

        // P5: Bug #5 — AppConfig.Normalize idempotence + URL/port injection counterexample
        Prop.ForAll("P5.ConfigNormalize_IdempotentAndSafeHost", 500, rng =>
        {
            string[] hostSamples =
            [
                "", "   ", "211.103.11.101", "http://211.103.11.101:1028/", "https://portal.cczu.edu.cn:8443/a79.htm?x=1",
                "211.103.11.101:801", "///:::", "bad host with spaces", "  10.0.0.1/login  "
            ];
            return new AppConfig
            {
                Ssid = rng.Next(4) == 0 ? "  " : $"CCZU-{rng.Next(99)}",
                Username = rng.Next(4) == 0 ? null! : $"  157{rng.Next(10000000, 99999999)}  ",
                Password = rng.Next(4) == 0 ? null! : $"  {rng.Next(100000, 999999)}  ",
                PortalHost = hostSamples[rng.Next(hostSamples.Length)],
                PortalPagePort = rng.Next(-100, 70000),
                PortalApiPort = rng.Next(-100, 70000),
                AutoCloseSeconds = rng.Next(-20, 200)
            };
        }, cfg =>
        {
            cfg.Normalize();
            var snap1 = cfg.ToJson();
            cfg.Normalize();
            var snap2 = cfg.ToJson();
            var validUri = Uri.TryCreate($"http://{cfg.PortalHost}:{cfg.PortalApiPort}/eportal/", UriKind.Absolute, out _);
            var ok = snap1 == snap2
                && validUri
                && !cfg.PortalHost.Contains("://")
                && !cfg.PortalHost.Contains('/')
                && !cfg.PortalHost.Contains(':')
                && cfg.PortalPagePort is >= 1 and <= 65535
                && cfg.PortalApiPort is >= 1 and <= 65535
                && cfg.AutoCloseSeconds is >= 0 and <= 60;
            return ok ? (true, null) : (false, $"host='{cfg.PortalHost}' snap1==snap2:{snap1 == snap2} validUri:{validUri}");
        });

        // P6: Bug #6 — AppLogger.Redact never leaks passwords (query & JSON, including parens/quotes!)
        Prop.ForAll("P6.LoggerRedact_NeverLeaksPassword", 500, rng =>
        {
            const string chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!@#$%^*()_-+=[]{};:,.?";
            var pwd = new string(Enumerable.Range(0, rng.Next(6, 20)).Select(_ => chars[rng.Next(chars.Length)]).ToArray());
            return pwd;
        }, pwd =>
        {
            var esc = Uri.EscapeDataString(pwd);
            var queryLine = $"GET http://211.103.11.101:801/eportal/?user_account=,b,157&user_password={esc}&v=1";
            var rawLine = $"failed upass={pwd} retry";
            var jsonLine = $"{{\"user\":\"157\",\"password\":\"{pwd.Replace("\"", "\\\"")}\"}}";
            var r1 = AppLogger.Redact(queryLine);
            var r2 = AppLogger.Redact(rawLine);
            var r3 = AppLogger.Redact(jsonLine);
            var ok = !r1.Contains(esc) && !r1.Contains(pwd) && !r2.Contains(pwd) && !r3.Contains(pwd);
            return ok ? (true, null) : (false, $"leaked pwd='{pwd}' in r1='{r1}' r2='{r2}' r3='{r3}'");
        });

        // P7: Bug #7 — JSONP parsing (with parens/comments/raw JSON) + Classification mutual exclusion
        Prop.ForAll("P7.JsonpParse_And_ClassifySoundness", 500, rng =>
        {
            string[] msgs = ["Portal协议认证成功！", "登录失败(密码错误)", "user already locked", "IP已在线", "already online", "账号错误; 请重试)"];
            var res = new[] { "1", "0", "ok", "true", "false" }[rng.Next(5)];
            var code = new[] { "0", "1", "2", "3", "4" }[rng.Next(5)];
            var msg = msgs[rng.Next(msgs.Length)];
            var wrapMode = rng.Next(3);
            var json = new JavaScriptSerializer().Serialize(new { result = res, ret_code = code, msg });
            var wire = wrapMode switch { 0 => $"dr{rng.Next(1000, 9999)}({json});", 1 => json, _ => $"cb({json}) /* trailing */" };
            return (Wire: wire, Res: res, Code: code, Msg: msg);
        }, x =>
        {
            var parsed = PortalProtocol.ParsePortalJsonp(x.Wire);
            if (parsed is null) return (false, $"failed to parse '{x.Wire}'");
            var (r, c, m) = parsed.Value;
            if (r != x.Res || c != x.Code || m != x.Msg)
                return (false, $"mismatch ({r},{c},{m}) != ({x.Res},{x.Code},{x.Msg})");
            // Counterexample invariant: "user already locked" with result=0, ret_code=1 MUST NOT be AlreadyOnline!
            var lockedOutcome = PortalProtocol.ClassifyPortalResponse("0", "1", "user already locked");
            if (lockedOutcome == PortalOutcome.AlreadyOnline)
                return (false, "false-positive AlreadyOnline on 'user already locked'");
            return (true, null);
        });

        // P8: Bug #8 — Redirect URL parameter sanitization (rejects invalid/APIPA/Fake-IP & malformed MAC)
        Prop.ForAll("P8.RedirectSanitization_PreservesValidIpAndMac", 400, rng =>
        {
            var badIps = new[] { "0.0.0.0", "127.0.0.1", "169.254.10.20", "198.18.0.5", "not-an-ip", "255.255.255.255" };
            var badMacs = new[] { "undefined", "zz:zz:zz:zz:zz:zz", "1234", "aa-bb-cc-dd-ee-ff-00" };
            var useBadIp = rng.Next(2) == 0;
            var qIp = useBadIp ? badIps[rng.Next(badIps.Length)] : $"172.29.{rng.Next(208, 216)}.{rng.Next(1, 255)}";
            var qMac = rng.Next(2) == 0 ? badMacs[rng.Next(badMacs.Length)] : "F8:3D:C6:C3:BE:7E";
            var url = $"http://211.103.11.101:1028/a79.htm?wlanuserip={qIp}&wlanusermac={qMac}&wlanacname=0011.0519.250.00";
            return (Url: url, UseBadIp: useBadIp, QIp: qIp);
        }, x =>
        {
            var initial = new PortalParams("211.103.11.101", "172.29.212.1", "000000000000", "", "0011.0519.250.00", "");
            var updated = PortalProtocol.ApplyRedirectParams(initial, x.Url);
            var ipValid = IPAddress.TryParse(updated.UserIp, out var ip) && NetworkNative.IsUsableCampusIpv4(ip);
            var ipKept = !x.UseBadIp ? updated.UserIp == x.QIp : updated.UserIp == initial.UserIp;
            var macValid = updated.UserMac.Length == 12 && updated.UserMac.All(Compat.IsAsciiHexDigit);
            return (ipValid && ipKept && macValid) ? (true, null) : (false, $"ip={updated.UserIp} mac={updated.UserMac}");
        });

        // P9: Bug #9 — Exact hardware WLAN GUID is NEVER misclassified as virtual
        Prop.ForAll("P9.HardwareWlanGuid_NeverMarkedVirtual", 200, rng =>
        {
            string[] trickyNames = ["Meta-WiFi", "ClashOffice", "Tap-WLAN", "TunnelRoom", "WLAN", "DockerLab"];
            return (Name: trickyNames[rng.Next(trickyNames.Length)], IfType: rng.Next(2) == 0 ? 71u : 131u);
        }, x =>
        {
            var skippedWhenExact = NetworkNative.ShouldSkipAsVirtual(isExactWlan: true, x.IfType, x.Name, "Realtek Wi-Fi");
            var skippedWhenTunnel = NetworkNative.ShouldSkipAsVirtual(isExactWlan: false, 131u, "Meta", "Wintun Userspace Tunnel");
            return (!skippedWhenExact && skippedWhenTunnel) ? (true, null) : (false, $"exact={skippedWhenExact} tunnel={skippedWhenTunnel}");
        });

        // P10: Bug #10 — Raw HTTP/1.1 framing (Content-Length, Chunked with random splits, EOF close)
        Prop.ForAll("P10.RawHttp11_FramingExactRoundTrip", 400, rng =>
        {
            var body = new byte[rng.Next(0, 1200)];
            rng.NextBytes(body);
            var mode = rng.Next(3); // 0=Content-Length, 1=Chunked, 2=EOF
            var status = new[] { 200, 204, 302, 404 }[rng.Next(4)];
            using var ms = new MemoryStream();
            var hdr = mode switch
            {
                0 => $"HTTP/1.1 {status} OK\r\nContent-Type: text/javascript; charset=gb18030\r\nContent-Length: {body.Length}\r\n\r\n",
                1 => $"HTTP/1.1 {status} OK\r\nTransfer-Encoding: chunked\r\nLocation: http://211.103.11.101:1028/a79.htm\r\n\r\n",
                _ => $"HTTP/1.1 {status} OK\r\nConnection: close\r\n\r\n"
            };
            Put(ms, Encoding.ASCII.GetBytes(hdr));
            if (mode == 1)
            {
                var pos = 0;
                while (pos < body.Length)
                {
                    var chunk = Math.Min(rng.Next(1, 97), body.Length - pos);
                    Put(ms, Encoding.ASCII.GetBytes($"{chunk:x};ext=1\r\n"));
                    ms.Write(body, pos, chunk);
                    Put(ms, Encoding.ASCII.GetBytes("\r\n"));
                    pos += chunk;
                }
                Put(ms, Encoding.ASCII.GetBytes("0\r\n\r\n"));
            }
            else
            {
                Put(ms, body);
            }
            return (Wire: ms.ToArray(), ExpectedBody: body, ExpectedStatus: status, Mode: mode);
        }, x =>
        {
            var resp = PortalProtocol.ParseHttpResponse(x.Wire);
            var ok = resp.StatusCode == x.ExpectedStatus && resp.Body.SequenceEqual(x.ExpectedBody);
            return ok ? (true, null) : (false, $"mode={x.Mode} status={resp.StatusCode}/{x.ExpectedStatus} len={resp.Body.Length}/{x.ExpectedBody.Length}");
        });

        // P11: Bug #11 — Open WLAN Profile XML well-formedness & exact round-trip
        Prop.ForAll("P11.WlanProfileXml_RoundTripAndLengthBound", 300, rng =>
        {
            string[] parts = ["CCZU", "CMCC", "&", "<", ">", "\"", "'", "宿舍", "餐厅", "-5G", "_"];
            var ssid = string.Concat(Enumerable.Range(0, rng.Next(1, 6)).Select(_ => parts[rng.Next(parts.Length)]));
            while (Encoding.UTF8.GetByteCount(ssid) > 32) ssid = ssid[..^1];
            return ssid;
        }, ssid =>
        {
            var xml = WlanNative.BuildOpenProfileXml(ssid);
            var doc = XDocument.Parse(xml);
            XNamespace ns = "http://www.microsoft.com/networking/WLAN/profile/v1";
            var name = doc.Root?.Element(ns + "name")?.Value;
            var hex = doc.Root?.Element(ns + "SSIDConfig")?.Element(ns + "SSID")?.Element(ns + "hex")?.Value ?? "";
            var decoded = Encoding.UTF8.GetString(Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray());
            return (name == ssid && decoded == ssid) ? (true, null) : (false, $"ssid='{ssid}' name='{name}' decoded='{decoded}'");
        });

        // P13: 校区预设——Wi-Fi 名称不区分大小写地映射到校区，自定义名称不误判
        await Prop.CheckAsync("P13.CampusPresets_LookupBySsid", () => Task.FromResult<(bool, string?)>(
            Campuses.FindBySsid("cmcc-jlg")?.Name == "江理工" && Campuses.FindBySsid(" CCZU-CMCC ")?.Name == "常州大学"
            && Campuses.FindBySsid("XZIT-Student")?.Id == "xzit" && Campuses.Xzit is { Host: "172.16.49.2", AcIp: "172.16.49.1", AcName: "BRAS" }
            && PortalProtocol.PortalAccount(new AppConfig { Campus = "xzit" }, "2021001@cmcc") == ",0,2021001@cmcc"
            && PortalProtocol.PortalAccount(new AppConfig { Campus = "czit" }, "2021001@cmcc") == "2021001@cmcc"
            && PortalProtocol.DefaultParams(new AppConfig { Campus = "xzit", Protocol = "drcom", PortalHost = "172.16.49.2" }, "10.0.0.2").AcIp == "172.16.49.1"
            && Campuses.FindBySsid("Other") is null && Campuses.DisplayName(new AppConfig { Campus = "", Ssid = "Other" }) == "校园网"
            && Campuses.All.Select(c => c.Ssid).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Campuses.All.Count
                ? (true, null) : (false, "campus lookup mismatch")));

        // P12: Full E2E Mock Dr.COM TCP Server (GBK response, proxy bypass, already online, wrong pwd, logout)
        await Prop.CheckAsync("P12.E2E_MockDrCom_DirectSocket_ProxyBypass", async () =>
        {
            using var listener = new HttpListener();
            const int port = 18891;
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();

            var scenario = "ok";
            string? lastQuery = null;
            var server = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    HttpListenerContext ctx;
                    try { ctx = await listener.GetContextAsync(); } catch { break; }
                    lastQuery = ctx.Request.Url?.Query;
                    var cb = ctx.Request.QueryString["callback"] ?? "dr1003";
                    var action = ctx.Request.QueryString["a"];
                    var payload = action == "logout" ? $"{cb}({{\"result\":\"1\",\"msg\":\"注销成功！\"}})"
                        : scenario == "ok" ? $"{cb}({{\"result\":\"1\",\"msg\":\"Portal协议认证成功！\"}})"
                        : scenario == "online" ? $"{cb}({{\"result\":0,\"ret_code\":2,\"msg\":\"IP已在线\"}})"
                        : $"{cb}({{\"result\":0,\"ret_code\":1,\"msg\":\"密码错误\"}})";
                    var bytes = Gbk.GetBytes(payload);
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentType = "text/javascript";
                    ctx.Response.ContentLength64 = bytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                    ctx.Response.Close();
                }
            });

            var cfg = new AppConfig { PortalHost = "127.0.0.1", PortalApiPort = port, Username = "13800000000", Password = "000000" };
            var p = PortalProtocol.DefaultParams(cfg, "127.0.0.1");

            var r1 = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
            if (!r1.Success || !r1.Detail.Contains("Portal协议认证成功") || lastQuery?.Contains("user_account=%2Cb%2C13800000000") != true)
                return (false, $"login ok failed: {r1}");

            scenario = "online";
            var r2 = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
            if (r2.Outcome != PortalOutcome.AlreadyOnline) return (false, $"already online failed: {r2}");

            scenario = "pwd";
            var r3 = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
            if (!r3.IsCredentialError) return (false, $"wrong pwd failed: {r3}");

            var (okOut, outMsg) = await PortalProtocol.LogoutAsync(cfg, "127.0.0.1", CancellationToken.None);
            listener.Stop();
            await server;
            return (okOut && outMsg.Contains("注销成功")) ? (true, null) : (false, $"logout failed: {outMsg}");
        });

        // P14: 常工 Dr.COM 本地认证（GET /drcom/login）：账号拼运营商后缀、密码特殊字符、错误分类、已在线、注销
        await Prop.CheckAsync("P14.E2E_MockDrcomLocal_CarrierSuffix_Outcomes", DrcomLocalScenarioAsync);

        // P16: 网关发完响应却不关连接（keep-alive，常工的 DrcomServer 就是这样）：按 Content-Length 收工，不能一直等到超时
        await Prop.CheckAsync("P16.RawHttp_KeepAliveServer_StopsAtContentLength", async () =>
        {
            var tcp = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 18893);
            tcp.Start();
            var held = new List<System.Net.Sockets.TcpClient>();
            var server = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var cl = await tcp.AcceptTcpClientAsync();
                        held.Add(cl);
                        var st = cl.GetStream();
                        var buf = new byte[4096];
                        _ = await st.ReadAsync(buf, 0, buf.Length);
                        var body = Gbk.GetBytes("dr1002({\"result\":1,\"msga\":\"在线\"})");
                        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/javascript; charset=gbk\r\nContent-Length: {body.Length}\r\nServer: DrcomServer1.2\r\n\r\n");
                        await st.WriteAsync(head, 0, head.Length);
                        await st.WriteAsync(body, 0, body.Length);   // 之后不关连接
                    }
                }
                catch { }
            });
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var resp = await PortalProtocol.SendRawHttpGetAsync("127.0.0.1", "127.0.0.1", 18893, "/drcom/chkstatus", "", 3000, CancellationToken.None);
                sw.Stop();
                var text = PortalProtocol.DecodePortalBytes(resp.Body, resp.Charset);
                return resp.StatusCode == 200 && text.Contains("在线") && sw.ElapsedMilliseconds < 1500
                    ? (true, null) : (false, $"status={resp.StatusCode} {sw.ElapsedMilliseconds}ms body='{text}'");
            }
            finally { tcp.Stop(); foreach (var c in held) c.Close(); try { await server; } catch { } }
        });

        // P15: 校区预设与配置迁移（老配置按 SSID 推断校区；drcom 协议允许空 SSID；后缀只允许安全字符）
        Prop.ForAll("P15.CampusConfig_MigrationAndSafety", 300, rng => rng.Next(6), n =>
        {
            var old = AppConfig.FromJson("{\"ssid\":\"CMCC-JLG\",\"username\":\"1\",\"password\":\"2\"}")!;
            old.Normalize();
            if (old.Campus != "jlg" || old.IsDrcom) return (false, $"old-config migration: campus={old.Campus}");
            string[] carriers = ["", "@cmcc", "@unicom", "bad suffix", "@a&b=c", "@" + new string('x', 64)];
            var c = new AppConfig { Protocol = n % 2 == 0 ? "DRCOM" : "weird", Ssid = "  ", Carrier = carriers[n] };
            c.Normalize(); var j1 = c.ToJson(); c.Normalize();
            var safe = c.Carrier.Length == 0 || c.Carrier.All(ch => char.IsLetterOrDigit(ch) || ch is '@' or '.' or '_' or '-');
            var ssidOk = c.IsDrcom ? c.Ssid == "" : c.Ssid == AppConfig.DefaultSsid;
            var back = AppConfig.FromJson(j1)!; back.Normalize();
            return safe && ssidOk && j1 == c.ToJson() && back.Carrier == c.Carrier && back.Protocol == c.Protocol && Campuses.FindById("czit")!.Kind == PortalKind.DrcomLocal
                ? (true, null) : (false, $"protocol={c.Protocol} ssid='{c.Ssid}' carrier='{c.Carrier}'");
        });
    }

    private static async Task<(bool, string?)> DrcomLocalScenarioAsync()
    {
        using var listener = new HttpListener();
        const int port = 18892;
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        var scenario = "ok";
        var online = false;
        string? lastLogin = null;
        var server = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync(); } catch { break; }
                var path = ctx.Request.Url?.AbsolutePath ?? "";
                var cb = ctx.Request.QueryString["callback"] ?? "dr1003";
                string payload;
                if (path == "/drcom/chkstatus") payload = $"  {cb}({{\"result\":{(online ? 1 : 0)},\"v46ip\":\"127.0.0.1\"}})  ";
                else if (path == "/drcom/logout") payload = $"{cb}({{\"result\":1,\"msga\":\"\"}})";
                else
                {
                    lastLogin = ctx.Request.Url?.Query;
                    payload = scenario == "ok" ? $"{cb}({{\"result\":1,\"msga\":\"\",\"uid\":\"x\"}})"
                        : scenario == "pwd" ? $"{cb}({{\"result\":0,\"msg\":\"01\",\"msga\":\"\"}})"
                        : scenario == "ldap" ? $"{cb}({{\"result\":0,\"msg\":1,\"msga\":\"ldap auth error\"}})"
                        : $"{cb}({{\"result\":0,\"msg\":\"02\",\"msga\":\"\"}})";
                }
                var bytes = Gbk.GetBytes(payload);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/javascript; charset=gbk";
                ctx.Response.ContentLength64 = bytes.Length;
                await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                ctx.Response.Close();
            }
        });

        var cfg = new AppConfig { Protocol = "drcom", Campus = "czit", Ssid = "", PortalHost = "127.0.0.1", PortalPagePort = port, Username = "24080000", Password = "p@ss&word", Carrier = "@cmcc" };
        cfg.Normalize();
        if (cfg.Ssid != "" || !cfg.IsDrcom) return (false, $"drcom config normalized wrongly: ssid='{cfg.Ssid}' protocol={cfg.Protocol}");
        var p = PortalProtocol.DefaultParams(cfg, "127.0.0.1");

        var r1 = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
        var q = System.Web.HttpUtility.ParseQueryString(lastLogin ?? "");
        if (!r1.Success || q["DDDDD"] != "24080000@cmcc" || q["upass"] != "p@ss&word" || q["0MKKey"] != "123456" || q["terminal_type"] != "1")
            return (false, $"drcom login ok failed: {r1} query={lastLogin}");

        scenario = "pwd";
        var r2 = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
        if (!r2.IsCredentialError) return (false, $"drcom wrong pwd failed: {r2}");
        scenario = "ldap";
        var r3 = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
        if (!r3.IsCredentialError) return (false, $"drcom ldap error failed: {r3}");
        scenario = "used";
        var r4 = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
        if (r4.Success || r4.IsCredentialError || !r4.Detail.Contains("正在使用")) return (false, $"drcom account-in-use failed: {r4}");

        online = true;
        var r5 = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
        // 网关说“在线”但外网探测不通：不能当成已在线，要继续登录，并提示用户去网页注销残留会话
        if (r5.Success || !r5.Detail.Contains("注销")) return (false, $"drcom gateway-online-but-no-internet failed: {r5}");
        scenario = "ok";
        var r6 = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
        if (!r6.Success) return (false, $"drcom login with stale gateway session failed: {r6}");

        var (okOut, outMsg) = await PortalProtocol.LogoutAsync(cfg, "127.0.0.1", CancellationToken.None);
        listener.Stop();
        await server;
        return okOut && outMsg.Contains("注销") ? (true, null) : (false, $"drcom logout failed: {outMsg}");
    }

    private static void Put(Stream s, byte[] data) => s.Write(data, 0, data.Length);

    private static string RandomFrom(Random rng, char[] pool, int len)
        => new(Enumerable.Range(0, len).Select(_ => pool[rng.Next(pool.Length)]).ToArray());
}
