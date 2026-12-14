using System;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace XzitWifiConnect
{
    internal sealed class WifiNetworkInfo
    {
        public string Ssid = "未连接";
        public string IPv4 = "未获取";
        public string Gateway = "未获取";
    }

    internal static class WifiConnector
    {
        private const uint ClientVersion = 2;
        private const uint Success = 0;
        private const uint CurrentConnection = 7;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct InterfaceInfo
        {
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
            public uint State;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProfileInfo
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SsidInfo
        {
            public uint Length;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Bytes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AssociationInfo
        {
            public SsidInfo Ssid;
            public uint BssType;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public byte[] Bssid;
            public uint PhyType;
            public uint PhyIndex;
            public uint SignalQuality;
            public uint RxRate;
            public uint TxRate;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ConnectionInfo
        {
            public uint State;
            public uint Mode;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string ProfileName;
            public AssociationInfo Association;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ConnectionParameters
        {
            public uint Mode;
            [MarshalAs(UnmanagedType.LPWStr)] public string ProfileName;
            public IntPtr Ssid;
            public IntPtr Bssid;
            public uint BssType;
            public uint Flags;
        }

        [DllImport("wlanapi.dll")] private static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiatedVersion, out IntPtr clientHandle);
        [DllImport("wlanapi.dll")] private static extern uint WlanCloseHandle(IntPtr clientHandle, IntPtr reserved);
        [DllImport("wlanapi.dll")] private static extern void WlanFreeMemory(IntPtr memory);
        [DllImport("wlanapi.dll")] private static extern uint WlanEnumInterfaces(IntPtr clientHandle, IntPtr reserved, out IntPtr interfaceList);
        [DllImport("wlanapi.dll")] private static extern uint WlanGetProfileList(IntPtr clientHandle, ref Guid interfaceGuid, IntPtr reserved, out IntPtr profileList);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern uint WlanSetProfile(IntPtr clientHandle, ref Guid interfaceGuid, uint flags, string profileXml, string allUserProfileSecurity, bool overwrite, IntPtr reserved, out uint reasonCode);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern uint WlanConnect(IntPtr clientHandle, ref Guid interfaceGuid, ref ConnectionParameters parameters, IntPtr reserved);
        [DllImport("wlanapi.dll")] private static extern uint WlanQueryInterface(IntPtr clientHandle, ref Guid interfaceGuid, uint operation, IntPtr reserved, out uint dataSize, out IntPtr data, out uint valueType);

        public static bool Connect(string ssid, Action<string> reportProgress, out WifiNetworkInfo networkInfo, out string error)
        {
            networkInfo = new WifiNetworkInfo();
            error = "";
            IntPtr handle = IntPtr.Zero;
            try
            {
                uint negotiated;
                uint result = WlanOpenHandle(ClientVersion, IntPtr.Zero, out negotiated, out handle);
                if (result != Success) { error = "无法访问 Windows WLAN 服务（错误码 " + result + "）。"; return false; }

                IntPtr list;
                result = WlanEnumInterfaces(handle, IntPtr.Zero, out list);
                if (result != Success || list == IntPtr.Zero) { error = "无法读取无线网卡列表（错误码 " + result + "）。"; return false; }

                Guid guid;
                try
                {
                    int count = Marshal.ReadInt32(list);
                    if (count < 1) { error = "没有检测到可用的无线网卡，请检查 Wi-Fi 是否开启。"; return false; }
                    InterfaceInfo info = (InterfaceInfo)Marshal.PtrToStructure(IntPtr.Add(list, 8), typeof(InterfaceInfo));
                    guid = info.InterfaceGuid;
                }
                finally { WlanFreeMemory(list); }

                string current = GetConnectedSsid(handle, guid);
                if (String.Equals(current, ssid, StringComparison.OrdinalIgnoreCase))
                {
                    networkInfo.Ssid = current;
                    Report(reportProgress, "Wi-Fi 已连接，正在获取 IP 地址…");
                    return WaitForIPv4(guid, ssid, reportProgress, out networkInfo, out error);
                }

                if (!HasProfile(handle, guid, ssid))
                {
                    uint reason;
                    string xml = BuildOpenProfile(ssid);
                    result = WlanSetProfile(handle, ref guid, 0, xml, null, true, IntPtr.Zero, out reason);
                    if (result != Success)
                    {
                        error = "无法创建「" + ssid + "」Wi-Fi 配置（错误码 " + result + "，原因 " + reason + "）。";
                        return false;
                    }
                }

                ConnectionParameters parameters = new ConnectionParameters();
                parameters.Mode = 0;
                parameters.ProfileName = ssid;
                parameters.BssType = 1;
                result = WlanConnect(handle, ref guid, ref parameters, IntPtr.Zero);
                if (result != Success)
                {
                    error = "无法发起「" + ssid + "」Wi-Fi 连接（错误码 " + result + "）。请检查 Wi-Fi 开关和热点信号。";
                    return false;
                }

                Report(reportProgress, "正在连接 Wi-Fi「" + ssid + "」…");
                DateTime deadline = DateTime.UtcNow.AddSeconds(20);
                while (DateTime.UtcNow < deadline)
                {
                    Thread.Sleep(500);
                    current = GetConnectedSsid(handle, guid);
                    if (String.Equals(current, ssid, StringComparison.OrdinalIgnoreCase))
                    {
                        networkInfo.Ssid = current;
                        Report(reportProgress, "Wi-Fi 已连接，正在获取 IP 地址…");
                        return WaitForIPv4(guid, ssid, reportProgress, out networkInfo, out error);
                    }
                }

                error = "连接「" + ssid + "」超时。请确认附近有校园网信号且电脑 Wi-Fi 已开启。";
                return false;
            }
            catch (Exception ex)
            {
                error = "自动连接 Wi-Fi 出错：" + ex.Message;
                return false;
            }
            finally
            {
                if (handle != IntPtr.Zero) WlanCloseHandle(handle, IntPtr.Zero);
            }
        }

        private static bool WaitForIPv4(Guid interfaceGuid, string ssid, Action<string> reportProgress, out WifiNetworkInfo networkInfo, out string error)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);
            do
            {
                networkInfo = ReadNetworkInfo(interfaceGuid, ssid);
                if (!String.IsNullOrEmpty(networkInfo.IPv4) && networkInfo.IPv4 != "未获取")
                {
                    error = "";
                    Report(reportProgress, "已获取 IP 地址 " + networkInfo.IPv4 + "。");
                    return true;
                }
                Thread.Sleep(500);
            } while (DateTime.UtcNow < deadline);

            networkInfo = ReadNetworkInfo(interfaceGuid, ssid);
            error = "Wi-Fi 已连接，但等待 IPv4 地址超时。请检查校园网热点的 DHCP 分配状态。";
            return false;
        }

        public static WifiNetworkInfo ReadCurrentNetworkInfo()
        {
            IntPtr handle = IntPtr.Zero;
            try
            {
                uint negotiated;
                if (WlanOpenHandle(ClientVersion, IntPtr.Zero, out negotiated, out handle) != Success) return new WifiNetworkInfo();
                IntPtr list;
                if (WlanEnumInterfaces(handle, IntPtr.Zero, out list) != Success || list == IntPtr.Zero) return new WifiNetworkInfo();
                try
                {
                    int count = Marshal.ReadInt32(list);
                    int size = Marshal.SizeOf(typeof(InterfaceInfo));
                    for (int i = 0; i < count; i++)
                    {
                        InterfaceInfo info = (InterfaceInfo)Marshal.PtrToStructure(IntPtr.Add(list, 8 + i * size), typeof(InterfaceInfo));
                        string ssid = GetConnectedSsid(handle, info.InterfaceGuid);
                        if (!String.IsNullOrEmpty(ssid)) return ReadNetworkInfo(info.InterfaceGuid, ssid);
                    }
                }
                finally { WlanFreeMemory(list); }
            }
            catch { }
            finally { if (handle != IntPtr.Zero) WlanCloseHandle(handle, IntPtr.Zero); }
            return new WifiNetworkInfo();
        }

        private static WifiNetworkInfo ReadNetworkInfo(Guid interfaceGuid, string ssid)
        {
            WifiNetworkInfo result = new WifiNetworkInfo();
            result.Ssid = String.IsNullOrEmpty(ssid) ? "未连接" : ssid;
            string id = interfaceGuid.ToString("B");
            foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (!String.Equals(adapter.Id, id, StringComparison.OrdinalIgnoreCase)) continue;
                IPInterfaceProperties properties = adapter.GetIPProperties();
                foreach (UnicastIPAddressInformation address in properties.UnicastAddresses)
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork && !address.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                    {
                        result.IPv4 = address.Address.ToString();
                        break;
                    }
                }
                foreach (GatewayIPAddressInformation gateway in properties.GatewayAddresses)
                {
                    if (gateway.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        result.Gateway = gateway.Address.ToString();
                        break;
                    }
                }
                break;
            }
            return result;
        }

        private static void Report(Action<string> reportProgress, string message)
        {
            if (reportProgress != null) reportProgress(message);
        }

        private static bool HasProfile(IntPtr handle, Guid guid, string ssid)
        {
            IntPtr list;
            if (WlanGetProfileList(handle, ref guid, IntPtr.Zero, out list) != Success || list == IntPtr.Zero) return false;
            try
            {
                int count = Marshal.ReadInt32(list);
                int size = Marshal.SizeOf(typeof(ProfileInfo));
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = IntPtr.Add(list, 8 + i * size);
                    ProfileInfo profile = (ProfileInfo)Marshal.PtrToStructure(item, typeof(ProfileInfo));
                    if (String.Equals(profile.Name, ssid, StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            }
            finally { WlanFreeMemory(list); }
        }

        private static string GetConnectedSsid(IntPtr handle, Guid guid)
        {
            uint size, type;
            IntPtr data;
            if (WlanQueryInterface(handle, ref guid, CurrentConnection, IntPtr.Zero, out size, out data, out type) != Success || data == IntPtr.Zero) return "";
            try
            {
                ConnectionInfo info = (ConnectionInfo)Marshal.PtrToStructure(data, typeof(ConnectionInfo));
                if (info.State != 1) return "";
                int length = (int)Math.Min(info.Association.Ssid.Length, 32u);
                return length == 0 ? "" : Encoding.UTF8.GetString(info.Association.Ssid.Bytes, 0, length);
            }
            finally { WlanFreeMemory(data); }
        }

        private static string BuildOpenProfile(string ssid)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(ssid);
            if (bytes.Length == 0 || bytes.Length > 32) throw new ArgumentException("Wi-Fi 名称长度无效。", "ssid");
            string hex = BitConverter.ToString(bytes).Replace("-", "");
            string escaped = SecurityElement.Escape(ssid);
            return "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>" + escaped + "</name><SSIDConfig><SSID><hex>" + hex + "</hex><name>" + escaped + "</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>manual</connectionMode><MSM><security><authEncryption><authentication>open</authentication><encryption>none</encryption><useOneX>false</useOneX></authEncryption></security></MSM></WLANProfile>";
        }
    }
}
