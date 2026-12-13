using System.Runtime.InteropServices;
using System.Security;
using System.Text;

namespace CczuWifiConnect.Core;

public sealed record WlanStatus(bool HasAdapter, Guid InterfaceGuid, string Description, bool IsConnected, string CurrentSsid, int SignalQuality, string Bssid, string ErrorMessage = "");

public static class WlanNative
{
    private const uint Ver = 2, Ok = 0, OpCurrConn = 7, SourceAcm = 8, AcmConnDone = 10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IfInfo { public Guid Guid; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Desc; public uint State; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Ssid { public uint Len; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Bytes; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Assoc { public Ssid Ssid; public uint Bss; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public byte[] Bssid; public uint Phy, Idx, Sig, Rx, Tx; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ConnAttrs { public uint State, Mode; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Profile; public Assoc Assoc; public int Sec, OneX; public uint Auth, Cipher; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ConnParams { public uint Mode; [MarshalAs(UnmanagedType.LPWStr)] public string? Profile; public IntPtr Ssid, Bssid; public uint Bss, Flags; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProfInfo { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Notif { public uint Source, Code; public Guid Guid; public uint Size; public IntPtr Data; }

    private delegate void NotifCb(ref Notif data, IntPtr ctx);

    [DllImport("wlanapi.dll")] private static extern uint WlanOpenHandle(uint v, IntPtr r, out uint n, out IntPtr h);
    [DllImport("wlanapi.dll")] private static extern uint WlanCloseHandle(IntPtr h, IntPtr r);
    [DllImport("wlanapi.dll")] private static extern void WlanFreeMemory(IntPtr p);
    [DllImport("wlanapi.dll")] private static extern uint WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr list);
    [DllImport("wlanapi.dll")] private static extern uint WlanQueryInterface(IntPtr h, ref Guid g, uint op, IntPtr r, out uint sz, out IntPtr d, out uint t);
    [DllImport("wlanapi.dll")] private static extern uint WlanGetProfileList(IntPtr h, ref Guid g, IntPtr r, out IntPtr list);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern uint WlanSetProfile(IntPtr h, ref Guid g, uint f, string xml, string? sec, bool ow, IntPtr r, out uint reason);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern uint WlanConnect(IntPtr h, ref Guid g, ref ConnParams p, IntPtr r);
    [DllImport("wlanapi.dll")] private static extern uint WlanScan(IntPtr h, ref Guid g, IntPtr s, IntPtr ie, IntPtr r);
    [DllImport("wlanapi.dll")] private static extern uint WlanGetAvailableNetworkList(IntPtr h, ref Guid g, uint f, IntPtr r, out IntPtr list);
    [DllImport("wlanapi.dll")] private static extern uint WlanRegisterNotification(IntPtr h, uint src, bool ign, NotifCb? cb, IntPtr ctx, IntPtr r, out uint prev);

    public static WlanStatus GetCurrentStatus()
    {
        if (WlanOpenHandle(Ver, IntPtr.Zero, out _, out var h) is var rc && rc != Ok)
            return new(false, Guid.Empty, "", false, "", 0, "", $"无法访问 Windows 无线服务（错误码 {rc}）");
        try { return QueryStatus(h); } finally { WlanCloseHandle(h, IntPtr.Zero); }
    }

    public static List<string> GetSavedProfiles(Guid guid)
    {
        if (WlanOpenHandle(Ver, IntPtr.Zero, out _, out var h) != Ok) return [];
        try { return QueryProfiles(h, guid); } finally { WlanCloseHandle(h, IntPtr.Zero); }
    }

    /// <summary>
    /// 开机静默启动用：附近有目标热点才值得连接，避免在家或校外开机时打断现有网络。
    /// 系统不允许读取热点列表时（如关闭了定位权限），仅在当前没有任何 Wi-Fi 连接时尝试。
    /// </summary>
    public static async Task<bool> WaitForNetworkAsync(string targetSsid, CancellationToken ct, int maxSec = 20)
    {
        var start = Compat.TickMs;
        while (true)
        {
            var st = GetCurrentStatus();
            if (targetSsid.Length == 0) { if (st.IsConnected) return true; }
            else if (st.IsConnected && st.CurrentSsid.Equals(targetSsid, StringComparison.OrdinalIgnoreCase)) return true;
            if (targetSsid.Length > 0 && st.HasAdapter)
            {
                var visible = IsNetworkVisible(st.InterfaceGuid, targetSsid);
                if (visible == true) return true;
                if (visible is null) return !st.IsConnected;
            }
            // 刚开机时无线服务和扫描结果可能还没就绪
            if (Compat.TickMs - start >= maxSec * 1000L) return false;
            await Task.Delay(2000, ct);
        }
    }

    /// <summary>返回 null 表示读不到热点列表。同时发起一次扫描，供下一次查询使用。</summary>
    internal static bool? IsNetworkVisible(Guid guid, string ssid)
        => VisibleSsids(guid) is { } list ? list.Any(n => n.Equals(ssid, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>附近可见的 Wi-Fi 名称（去重）；读不到列表返回 null。</summary>
    internal static List<string>? VisibleSsids(Guid guid)
    {
        // WLAN_AVAILABLE_NETWORK：配置名 512 字节之后是 SSID 长度与内容，整条 628 字节
        const int ItemSize = 628, SsidOffset = 512;
        if (WlanOpenHandle(Ver, IntPtr.Zero, out _, out var h) != Ok) return null;
        try
        {
            WlanScan(h, ref guid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (WlanGetAvailableNetworkList(h, ref guid, 0, IntPtr.Zero, out var ptr) != Ok || ptr == IntPtr.Zero) return null;
            try
            {
                var count = Marshal.ReadInt32(ptr, 0);
                var names = new List<string>();
                for (var i = 0; i < count; i++)
                {
                    var item = IntPtr.Add(ptr, 8 + i * ItemSize);
                    var bytes = new byte[Math.Min(Math.Max(Marshal.ReadInt32(item, SsidOffset), 0), 32)];
                    Marshal.Copy(IntPtr.Add(item, SsidOffset + 4), bytes, 0, bytes.Length);
                    var n = Encoding.UTF8.GetString(bytes);
                    if (n.Length > 0 && !names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);
                }
                return names;
            }
            finally { WlanFreeMemory(ptr); }
        }
        finally { WlanCloseHandle(h, IntPtr.Zero); }
    }

    public static async Task<(bool Ok, WlanStatus Status, string Message)> EnsureConnectedAsync(string targetSsid, Action<string>? onProgress, CancellationToken ct)
    {
        if (WlanOpenHandle(Ver, IntPtr.Zero, out _, out var h) is var openRc && openRc != Ok)
            return (false, new(false, Guid.Empty, "", false, "", 0, ""), $"无法打开 WLAN 服务（错误码 {openRc}）");

        NotifCb? cb = null;
        try
        {
            var st = QueryStatus(h);
            if (!st.HasAdapter) return (false, st, st.ErrorMessage.Length > 0 ? st.ErrorMessage : "未检测到无线网卡");
            if (targetSsid.Length == 0) // 未指定 Wi-Fi 名称：只使用当前已连上的网络
                {
                if (st.IsConnected) return (true, st, $"已连接 {st.CurrentSsid}");
                var near = VisibleSsids(st.InterfaceGuid);
                var hint = near is { Count: > 0 } ? $"附近可见：{string.Join("、", near.Take(6))}。" : "";
                return (false, st, $"电脑当前没有连接任何 Wi-Fi。{hint}请在设置里填写宿舍 Wi-Fi 名称后点「保存并重新连接」，或先在系统里连上它");
            }
            if (st.IsConnected && st.CurrentSsid.Equals(targetSsid, StringComparison.OrdinalIgnoreCase))
            {
                AppLogger.Info($"当前已连接到 {st.CurrentSsid}（信号 {st.SignalQuality}%），跳过 Wi-Fi 切换");
                return (true, st, $"已连接 {st.CurrentSsid}");
            }

            var guid = st.InterfaceGuid;
            if (!QueryProfiles(h, guid).Any(p => p.Equals(targetSsid, StringComparison.OrdinalIgnoreCase)))
            {
                onProgress?.Invoke($"正在创建 {targetSsid} 无线配置文件...");
                var setRc = WlanSetProfile(h, ref guid, 0, BuildOpenProfileXml(targetSsid), null, true, IntPtr.Zero, out var reason);
                AppLogger.Info($"WlanSetProfile({targetSsid}) -> res={setRc} reason={reason}");
                if (setRc != Ok) return (false, st, $"无法创建 {targetSsid} 配置文件（错误码 {setRc}）");
            }

            using var signal = new SemaphoreSlim(0);
            cb = (ref Notif d, IntPtr _) => { if (d.Guid == guid && d.Code == AcmConnDone) try { signal.Release(); } catch { } };
            WlanRegisterNotification(h, SourceAcm, true, cb, IntPtr.Zero, IntPtr.Zero, out _);

            onProgress?.Invoke($"正在连接 Wi-Fi「{targetSsid}」...");
            WlanScan(h, ref guid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            var cp = new ConnParams { Mode = 0, Profile = targetSsid, Bss = 1 };
            var connRc = WlanConnect(h, ref guid, ref cp, IntPtr.Zero);
            AppLogger.Info($"WlanConnect({targetSsid}) -> res={connRc}");
            if (connRc != Ok) return (false, st, $"发起 Wi-Fi 连接失败（错误码 {connRc}），请检查电脑 Wi-Fi 开关是否开启");

            var start = Compat.TickMs;
            var retried = false;
            while (Compat.TickMs - start < 10_000)
            {
                ct.ThrowIfCancellationRequested();
                await signal.WaitAsync(250, ct);
                var cur = QueryStatus(h);
                if (cur.IsConnected && cur.CurrentSsid.Equals(targetSsid, StringComparison.OrdinalIgnoreCase))
                {
                    AppLogger.Info($"Wi-Fi 已关联到 {cur.CurrentSsid}（信号 {cur.SignalQuality}%，耗时 {(Compat.TickMs - start) / 1000.0:F2}s）");
                    return (true, cur, $"已连接 {cur.CurrentSsid}");
                }
                if (!retried && Compat.TickMs - start >= 3_500)
                {
                    retried = true;
                    onProgress?.Invoke($"正在搜索并重试连接「{targetSsid}」...");
                    WlanConnect(h, ref guid, ref cp, IntPtr.Zero);
                }
            }
            var end = QueryStatus(h);
            AppLogger.Warn($"等待连接 {targetSsid} 超时，当前 SSID={end.CurrentSsid}");
            return (false, end, $"连接「{targetSsid}」超时，请确认当前位置有校园网信号且 Wi-Fi 已开启");
        }
        finally
        {
            if (cb is not null) WlanRegisterNotification(h, 0, true, null, IntPtr.Zero, IntPtr.Zero, out _);
            WlanCloseHandle(h, IntPtr.Zero);
            GC.KeepAlive(cb);
        }
    }

    private static WlanStatus QueryStatus(IntPtr h)
    {
        if (WlanEnumInterfaces(h, IntPtr.Zero, out var ptr) != Ok || ptr == IntPtr.Zero)
            return new(false, Guid.Empty, "", false, "", 0, "", "未检测到可用的无线网卡（WLAN）");
        try
        {
            var count = Marshal.ReadInt32(ptr, 0);
            if (count == 0) return new(false, Guid.Empty, "", false, "", 0, "", "未检测到可用的无线网卡（WLAN）");
            var sz = Marshal.SizeOf<IfInfo>();
            var sel = Marshal.PtrToStructure<IfInfo>(IntPtr.Add(ptr, 8));
            for (var i = 1; i < count; i++)
            {
                var info = Marshal.PtrToStructure<IfInfo>(IntPtr.Add(ptr, 8 + i * sz));
                if (info.State == 1 || (sel.State == 0 && info.State != 0)) { sel = info; if (info.State == 1) break; }
            }
            var g = sel.Guid;
            if (sel.State != 1 || WlanQueryInterface(h, ref g, OpCurrConn, IntPtr.Zero, out _, out var d, out _) != Ok || d == IntPtr.Zero)
                return new(true, g, sel.Desc, false, "", 0, "");
            try
            {
                var a = Marshal.PtrToStructure<ConnAttrs>(d);
                var len = (int)Math.Min(a.Assoc.Ssid.Len, 32u);
                var ssid = len > 0 ? Encoding.UTF8.GetString(a.Assoc.Ssid.Bytes, 0, len) : a.Profile ?? "";
                var bssid = a.Assoc.Bssid is { Length: 6 } b ? $"{b[0]:X2}:{b[1]:X2}:{b[2]:X2}:{b[3]:X2}:{b[4]:X2}:{b[5]:X2}" : "";
                return new(true, g, sel.Desc, a.State == 1 && ssid.Length > 0, ssid, (int)Math.Min(a.Assoc.Sig, 100u), bssid);
            }
            finally { WlanFreeMemory(d); }
        }
        finally { WlanFreeMemory(ptr); }
    }

    private static List<string> QueryProfiles(IntPtr h, Guid g)
    {
        var list = new List<string>();
        if (WlanGetProfileList(h, ref g, IntPtr.Zero, out var ptr) != Ok || ptr == IntPtr.Zero) return list;
        try
        {
            var count = Marshal.ReadInt32(ptr, 0);
            var sz = Marshal.SizeOf<ProfInfo>();
            for (var i = 0; i < count; i++)
                if (Marshal.PtrToStructure<ProfInfo>(IntPtr.Add(ptr, 8 + i * sz)).Name is { Length: > 0 } n) list.Add(n);
        }
        finally { WlanFreeMemory(ptr); }
        return list;
    }

    internal static string BuildOpenProfileXml(string ssid)
    {
        var bytes = Encoding.UTF8.GetBytes(ssid);
        if (bytes.Length is 0 or > 32) throw new ArgumentException("SSID 须为 1~32 UTF-8 字节", nameof(ssid));
        var esc = SecurityElement.Escape(ssid) ?? ssid;
        return $"<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>{esc}</name><SSIDConfig><SSID><hex>{BitConverter.ToString(bytes).Replace("-", "")}</hex><name>{esc}</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>manual</connectionMode><MSM><security><authEncryption><authentication>open</authentication><encryption>none</encryption><useOneX>false</useOneX></authEncryption></security></MSM></WLANProfile>";
    }
}
