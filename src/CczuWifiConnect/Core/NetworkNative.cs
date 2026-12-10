using System.Buffers;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace CczuWifiConnect.Core;

public sealed record WlanIpInfo(string IpAddress, string AdapterName, string MacAddress, List<string> FallbackIps, List<string> VirtualAdapters, string RawWlanIps = "");

public static partial class NetworkNative
{
    private const uint AfInet = 2, GaaFlags = 0x008E, ErrOverflow = 111;
    private const uint IfEth = 6, IfLoop = 24, IfWifi = 71, IfTunnel = 131;

    [GeneratedRegex(@"wintun|meta|clash|mihomo|\btun\b|tunnel|tap-?win|\btap\b|wireguard|sing-?box|vmware|virtualbox|hyper-?v|vethernet|docker|vpn|softether|openvpn|zerotier|tailscale|netch|wi-?fi direct virtual", RegexOptions.IgnoreCase)]
    private static partial Regex VirtualNicRe();

    [DllImport("iphlpapi.dll")]
    private static extern unsafe uint GetAdaptersAddresses(uint family, uint flags, IntPtr reserved, byte* buffer, ref uint size);
    [DllImport("iphlpapi.dll")] private static extern uint GetUnicastIpAddressTable(ushort family, out IntPtr table);
    [DllImport("iphlpapi.dll")] private static extern void FreeMibTable(IntPtr p);
    [DllImport("iphlpapi.dll")] private static extern uint ConvertInterfaceGuidToLuid(ref Guid guid, out ulong luid);

    // Ultra-fast (~0.12ms, ~140x faster than NetworkInterface.GetAllNetworkInterfaces) direct MIB lookup by WLAN GUID.
    public static unsafe string GetFastWlanIp(Guid wlanGuid)
    {
        if (wlanGuid == Guid.Empty || ConvertInterfaceGuidToLuid(ref wlanGuid, out var targetLuid) != 0) return "";
        if (GetUnicastIpAddressTable((ushort)AfInet, out var ptr) != 0 || ptr == IntPtr.Zero) return "";
        try
        {
            var count = *(uint*)ptr;
            var row = (byte*)ptr + 8; // MIB_UNICASTIPADDRESS_ROW[0] on x64 (row size = 80 bytes)
            for (uint i = 0; i < count; i++, row += 80)
            {
                if (*(ulong*)(row + 0x20) != targetLuid) continue;
                var ip = new IPAddress(*(uint*)(row + 4));
                var prefix = row[0x3C]; // OnLinkPrefixLength
                if (IsUsableCampusIpv4(ip, prefix)) return ip.ToString();
            }
            return "";
        }
        finally { FreeMibTable(ptr); }
    }

    public static bool IsFakeIp(IPAddress ip) => ip.AddressFamily == AddressFamily.InterNetwork && ip.GetAddressBytes() is [198, 18 or 19, _, _];
    public static bool IsFakeIp(string s) => IPAddress.TryParse(s, out var ip) && IsFakeIp(ip);

    public static bool IsSubnetNetworkOrBroadcast(IPAddress ip, int prefix)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return true;
        if (prefix is <= 0 or >= 31) return false;
        var b = ip.GetAddressBytes();
        uint v = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        uint mask = ~0u << (32 - prefix);
        uint net = v & mask;
        return v == net || v == (net | ~mask);
    }

    public static bool IsUsableCampusIpv4(IPAddress ip, int prefix = -1)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        if (b[0] is 0 or 127 || b[0] >= 224 || (b[0] == 169 && b[1] == 254) || (b[0] == 198 && b[1] is 18 or 19)) return false;
        return prefix <= 0 || !IsSubnetNetworkOrBroadcast(ip, prefix);
    }

    public static bool IsPrivateCampusRange(IPAddress ip)
        => IsUsableCampusIpv4(ip) && ip.GetAddressBytes() is [10, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..] or [100, >= 64 and <= 127, ..];

    internal static bool ShouldSkipAsVirtual(bool isExactWlan, uint ifType, string name, string desc)
        => !isExactWlan && (ifType == IfTunnel || VirtualNicRe().IsMatch($"{name} {desc}"));

    public static unsafe WlanIpInfo InspectNetwork(Guid wlanGuid)
    {
        uint size = 16384;
        var buf = ArrayPool<byte>.Shared.Rent((int)size);
        try
        {
            uint rc;
            fixed (byte* p0 = buf) rc = GetAdaptersAddresses(AfInet, GaaFlags, IntPtr.Zero, p0, ref size);
            if (rc == ErrOverflow)
            {
                ArrayPool<byte>.Shared.Return(buf);
                buf = ArrayPool<byte>.Shared.Rent((int)size);
                fixed (byte* p1 = buf) rc = GetAdaptersAddresses(AfInet, GaaFlags, IntPtr.Zero, p1, ref size);
            }
            if (rc != 0) return new("", "", "", [], []);

            var virtuals = new List<string>();
            var rawWlan = new List<string>();
            var candidates = new List<(int Prio, string Ip, string Name, string Mac)>();

            fixed (byte* basePtr = buf)
            {
                for (byte* a = basePtr; a != null; a = *(byte**)(a + 0x08))
                {
                    if (*(int*)(a + 0x68) != 1) continue; // OperStatus != Up
                    var ifType = *(uint*)(a + 0x64);
                    if (ifType == IfLoop) continue;

                    var id = Marshal.PtrToStringAnsi(*(IntPtr*)(a + 0x10)) ?? "";
                    var desc = Marshal.PtrToStringUni(*(IntPtr*)(a + 0x40)) ?? "";
                    var name = Marshal.PtrToStringUni(*(IntPtr*)(a + 0x48)) ?? "";
                    var isExact = wlanGuid != Guid.Empty && Guid.TryParse(id, out var g) && g == wlanGuid;

                    if (ShouldSkipAsVirtual(isExact, ifType, name, desc)) { if (!virtuals.Contains(name)) virtuals.Add(name); continue; }

                    var mac = *(uint*)(a + 0x58) == 6 ? $"{a[0x50]:x2}{a[0x51]:x2}{a[0x52]:x2}{a[0x53]:x2}{a[0x54]:x2}{a[0x55]:x2}" : "";
                    HashSet<uint>? gws = null;
                    for (byte* gw = *(byte**)(a + 0xD0); gw != null; gw = *(byte**)(gw + 0x08))
                        if (TryReadIpv4(*(byte**)(gw + 0x10), out var gwRaw)) (gws ??= []).Add(gwRaw);

                    for (byte* u = *(byte**)(a + 0x18); u != null; u = *(byte**)(u + 0x08))
                    {
                        if (!TryReadIpv4(*(byte**)(u + 0x10), out var ipRaw)) continue;
                        var prefix = u[0x38];
                        var ip = new IPAddress(ipRaw);
                        if (isExact) rawWlan.Add($"{ip}/{prefix}");
                        if (!IsUsableCampusIpv4(ip, prefix) || (gws?.Contains(ipRaw) ?? false)) continue;

                        var prio = (isExact ? 0 : ifType == IfWifi ? 10 : ifType == IfEth ? 20 : 30)
                            + (gws is { Count: > 0 } ? 0 : 4) + (IsPrivateCampusRange(ip) ? 0 : 2);
                        candidates.Add((prio, ip.ToString(), name, mac));
                    }
                }
            }

            candidates.Sort((x, y) => x.Prio.CompareTo(y.Prio));
            var top = candidates.FirstOrDefault();
            return new(top.Ip ?? "", top.Name ?? "", top.Mac ?? "", candidates.Select(c => c.Ip).Distinct().ToList(), virtuals, string.Join(", ", rawWlan));
        }
        finally { ArrayPool<byte>.Shared.Return(buf); }
    }

    public static async Task<WlanIpInfo> WaitForWlanIpAsync(Guid wlanGuid, Action<string>? onProgress, CancellationToken ct, int maxSec = 8)
    {
        var fastIp = GetFastWlanIp(wlanGuid);
        if (fastIp.Length > 0) return new(fastIp, "WLAN", "", [fastIp], []);

        onProgress?.Invoke("正在等待校园网分配 IP 地址 (DHCP)...");
        using var signal = new SemaphoreSlim(0);
        NetworkAddressChangedEventHandler handler = (_, _) => { try { signal.Release(); } catch { } };
        NetworkChange.NetworkAddressChanged += handler;
        try
        {
            var start = Environment.TickCount64;
            while (Environment.TickCount64 - start < maxSec * 1000L)
            {
                ct.ThrowIfCancellationRequested();
                await signal.WaitAsync(150, ct);
                fastIp = GetFastWlanIp(wlanGuid);
                if (fastIp.Length > 0) { AppLogger.Info($"获取到 WLAN IP: {fastIp}（网卡 WLAN）"); return new(fastIp, "WLAN", "", [fastIp], []); }
            }
            var fallback = InspectNetwork(wlanGuid);
            if (fallback.IpAddress.Length == 0)
                AppLogger.Warn($"等待 WLAN IP 超时，网卡原始 IPv4={(fallback.RawWlanIps.Length > 0 ? fallback.RawWlanIps : "(无)")}");
            return fallback;
        }
        finally { NetworkChange.NetworkAddressChanged -= handler; }
    }

    public static bool TryCreateDesktopShortcut(out string path, out string error)
    {
        path = ""; error = "";
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe)) { error = "无法定位程序路径"; return false; }
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) { error = "系统不支持快捷方式组件"; return false; }
            path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "CCZU一键联网.lnk");
            dynamic lnk = ((dynamic)Activator.CreateInstance(shellType)!).CreateShortcut(path);
            lnk.TargetPath = exe; lnk.WorkingDirectory = Path.GetDirectoryName(exe);
            lnk.Description = "一键连接常州大学 CCZU-CMCC 校园网"; lnk.IconLocation = exe + ",0"; lnk.Save();
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    private static unsafe bool TryReadIpv4(byte* sockaddr, out uint rawAddr)
    {
        rawAddr = 0;
        if (sockaddr == null || *(ushort*)sockaddr != AfInet) return false;
        rawAddr = *(uint*)(sockaddr + 4);
        return true;
    }
}
