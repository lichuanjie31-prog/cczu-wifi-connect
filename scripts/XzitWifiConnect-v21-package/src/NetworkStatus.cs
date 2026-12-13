using System;
using System.Net;
using System.Net.Sockets;

namespace XzitWifiConnect
{
    internal enum InternetProbeResult
    {
        Connected,
        Redirected,
        UnexpectedResponse,
        Unreachable
    }

    internal enum InitialNetworkState
    {
        NotTargetWifi,
        NoIpv4,
        InternetAvailable,
        PortalMayIntercept,
        InternetUnconfirmed
    }

    internal static class NetworkStatus
    {
        public static bool HasUsableIpv4(string value)
        {
            IPAddress address;
            if (!IPAddress.TryParse(value, out address) || address.AddressFamily != AddressFamily.InterNetwork)
                return false;
            byte[] bytes = address.GetAddressBytes();
            return !(bytes[0] == 169 && bytes[1] == 254) &&
                !(bytes[0] == 127) &&
                !(bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0);
        }

        public static InitialNetworkState Classify(WifiNetworkInfo info, InternetProbeResult probe)
        {
            if (info == null || !String.Equals(info.Ssid, "xzit-student", StringComparison.OrdinalIgnoreCase))
                return InitialNetworkState.NotTargetWifi;
            if (!HasUsableIpv4(info.IPv4)) return InitialNetworkState.NoIpv4;
            if (probe == InternetProbeResult.Connected) return InitialNetworkState.InternetAvailable;
            if (probe == InternetProbeResult.Redirected || probe == InternetProbeResult.UnexpectedResponse)
                return InitialNetworkState.PortalMayIntercept;
            return InitialNetworkState.InternetUnconfirmed;
        }
    }

    internal static class InternetConnectivityProbe
    {
        private const string ProbeUrl = "http://www.msftconnecttest.com/connecttest.txt";
        private const string ExpectedBody = "Microsoft Connect Test";

        public static InternetProbeResult Check()
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(ProbeUrl);
            request.Method = "GET";
            request.Timeout = 4500;
            request.ReadWriteTimeout = 4500;
            request.AllowAutoRedirect = false;
            request.UserAgent = "XzitWifiConnect/21 NetworkCheck";

            try
            {
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                    return ClassifyResponse(response.StatusCode, ReadShortBody(response), response.Headers["Location"]);
            }
            catch (WebException ex)
            {
                HttpWebResponse response = ex.Response as HttpWebResponse;
                if (response == null) return InternetProbeResult.Unreachable;
                using (response)
                    return ClassifyResponse(response.StatusCode, ReadShortBody(response), response.Headers["Location"]);
            }
            catch
            {
                return InternetProbeResult.Unreachable;
            }
        }

        internal static InternetProbeResult ClassifyResponse(HttpStatusCode status, string body, string location)
        {
            int code = (int)status;
            if (code >= 300 && code < 400) return InternetProbeResult.Redirected;
            if (code != 200) return InternetProbeResult.Unreachable;
            return String.Equals((body ?? String.Empty).Trim(), ExpectedBody, StringComparison.Ordinal)
                ? InternetProbeResult.Connected
                : InternetProbeResult.UnexpectedResponse;
        }

        private static string ReadShortBody(HttpWebResponse response)
        {
            using (System.IO.Stream stream = response.GetResponseStream())
            {
                if (stream == null) return String.Empty;
                byte[] buffer = new byte[128];
                int count = stream.Read(buffer, 0, buffer.Length);
                return System.Text.Encoding.UTF8.GetString(buffer, 0, count);
            }
        }
    }
}
