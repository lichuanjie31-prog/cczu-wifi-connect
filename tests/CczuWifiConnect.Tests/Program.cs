using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using CczuWifiConnect.Core;

namespace CczuWifiConnect.Tests;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Console.OutputEncoding = Encoding.UTF8;

        Console.WriteLine("=== 1. PROPERTY-BASED REGRESSION & INVARIANT TEST SUITE ===");
        await BugPropertyTests.RunAllAsync();
        Console.WriteLine($"Summary: {Prop.PassedSuites} suites passed, {Prop.FailedSuites} failed ({Prop.TotalCases} total test cases).\n");

        if (Prop.FailedSuites > 0) return 1;

        Console.WriteLine("=== 2. PERFORMANCE BENCHMARKS (v1 BASELINE vs v2 OPTIMIZED) ===");
        await RunBenchmarksAsync();
        return 0;
    }

    private static async Task RunBenchmarksAsync()
    {
        var wlanGuid = WlanNative.GetCurrentStatus().InterfaceGuid;

        // Benchmark A: NIC Lookup — Old managed NetworkInterface.GetAllNetworkInterfaces() vs New GetFastWlanIp (Win32 MIB table)
        _ = NetworkInterface.GetAllNetworkInterfaces();
        _ = NetworkNative.GetFastWlanIp(wlanGuid);

        const int nicIters = 100;
        var swOldNic = Stopwatch.StartNew();
        for (var i = 0; i < nicIters; i++)
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                foreach (var u in nic.GetIPProperties().UnicastAddresses) _ = u.Address;
            }
        }
        swOldNic.Stop();

        const int fastNicIters = 1000;
        var swNewNic = Stopwatch.StartNew();
        for (var i = 0; i < fastNicIters; i++) _ = NetworkNative.GetFastWlanIp(wlanGuid);
        swNewNic.Stop();

        var oldNicMs = swOldNic.Elapsed.TotalMilliseconds / nicIters;
        var newNicMs = swNewNic.Elapsed.TotalMilliseconds / fastNicIters;
        Console.WriteLine($"[BENCH-NIC]    Old managed API: {oldNicMs,7:F3} ms/call | New Win32 MIB table: {newNicMs,7:F4} ms/call | Speedup: {oldNicMs / Math.Max(0.0001, newNicMs):F1}x");

        // Benchmark A2: Log Redact Fast-Path (99% log lines without password)
        const int logIters = 20_000;
        var normalLog = "发送认证请求: http://211.103.11.101:801/eportal/?c=Portal&a=login&user_account=,b,13800000000&wlan_user_ip=172.29.212.1";
        var oldRedactRe = new Regex(@"(user_password|password|passwd|pwd|upass)=([^&\s)'""]+)", RegexOptions.IgnoreCase);
        var swOldLog = Stopwatch.StartNew();
        for (var i = 0; i < logIters; i++) _ = oldRedactRe.Replace(normalLog, "$1=***");
        swOldLog.Stop();
        var swNewLog = Stopwatch.StartNew();
        for (var i = 0; i < logIters; i++) _ = AppLogger.Redact(normalLog);
        swNewLog.Stop();
        Console.WriteLine($"[BENCH-REDACT] Old Regex always:{swOldLog.Elapsed.TotalMilliseconds,7:F2} ms/20k  | New Fast-Path Guard: {swNewLog.Elapsed.TotalMilliseconds,7:F3} ms/20k  | Speedup: {swOldLog.Elapsed.TotalMilliseconds / Math.Max(0.001, swNewLog.Elapsed.TotalMilliseconds):F1}x");

        // Benchmark B: Cold Protocol Auth (Old dual SocketsHttpHandler+HttpClient+TestTcp vs New raw bound socket 1-RTT)
        using var listener = new HttpListener();
        const int port = 18899;
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var okBytes = Encoding.GetEncoding("gb18030").GetBytes("dr1003({\"result\":\"1\",\"msg\":\"认证成功\"})");
        var server = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync(); } catch { break; }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentLength64 = okBytes.Length;
                await ctx.Response.OutputStream.WriteAsync(okBytes);
                ctx.Response.Close();
            }
        });

        // Simulate v1 per-connect path: construct 2 SocketsHttpHandler+HttpClient + TestTcp + GET
        var swOldHttp = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++)
        {
            using var h1 = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = true };
            using var h2 = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false };
            using var c1 = new HttpClient(h1);
            using var c2 = new HttpClient(h2);
            using (var probe = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                await probe.ConnectAsync(IPAddress.Loopback, port);
            using var resp = await c1.GetAsync($"http://127.0.0.1:{port}/eportal/?c=Portal&a=login&callback=dr1003");
            _ = await resp.Content.ReadAsByteArrayAsync();
        }
        swOldHttp.Stop();

        var cfg = new AppConfig { PortalHost = "127.0.0.1", PortalApiPort = port, Username = "13800000000", Password = "000000" };
        var p = PortalProtocol.DefaultParams(cfg, "127.0.0.1");
        var swNewHttp = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++)
            _ = await PortalProtocol.LoginDirectAsync(cfg, p, ["127.0.0.1"], CancellationToken.None);
        swNewHttp.Stop();

        listener.Stop();
        await server;

        Console.WriteLine($"[BENCH-AUTH]  Old HttpClient+Probe: {swOldHttp.Elapsed.TotalMilliseconds / 20,6:F3} ms/op  | New 1-RTT RawSocket: {swNewHttp.Elapsed.TotalMilliseconds / 20,6:F3} ms/op  | Speedup: {swOldHttp.Elapsed.TotalMilliseconds / Math.Max(0.001, swNewHttp.Elapsed.TotalMilliseconds):F1}x");

        // Benchmark C: Codec Hot Path (Old Regex + HttpUtility vs New zero-regex Span)
        var sampleJsonp = "dr1796871516766({\"result\":\"1\",\"msg\":\"Portal协议认证成功！\"})";
        var sampleRedir = "http://211.103.11.101:1028/a79.htm?wlanuserip=172.29.212.1&wlanusermac=F8:3D:C6:C3:BE:7E&wlanacname=0011.0519.250.00";
        var oldJsonpRe = new Regex(@"^[^(]*\((.*)\)\s*;?\s*$", RegexOptions.Singleline);

        const int codecIters = 10_000;
        var swOldCodec = Stopwatch.StartNew();
        for (var i = 0; i < codecIters; i++)
        {
            _ = oldJsonpRe.Match(sampleJsonp);
            var qs = HttpUtility.ParseQueryString(new Uri(sampleRedir).Query);
            _ = qs["wlanuserip"]; _ = qs["wlanacname"];
        }
        swOldCodec.Stop();

        var baseP = PortalProtocol.DefaultParams(new AppConfig(), "172.29.212.1");
        var swNewCodec = Stopwatch.StartNew();
        for (var i = 0; i < codecIters; i++)
        {
            _ = PortalProtocol.ParsePortalJsonp(sampleJsonp);
            _ = PortalProtocol.ApplyRedirectParams(baseP, sampleRedir);
        }
        swNewCodec.Stop();

        Console.WriteLine($"[BENCH-CODEC] Old Regex+HttpUtil:   {swOldCodec.Elapsed.TotalMilliseconds,6:F2} ms/10k | New Span+ZeroRegex:  {swNewCodec.Elapsed.TotalMilliseconds,6:F2} ms/10k | Speedup: {swOldCodec.Elapsed.TotalMilliseconds / Math.Max(0.001, swNewCodec.Elapsed.TotalMilliseconds):F1}x");
    }
}
