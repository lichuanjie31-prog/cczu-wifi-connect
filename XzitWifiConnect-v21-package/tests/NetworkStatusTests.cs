using System;
using System.Net;
using XzitWifiConnect;

internal static class NetworkStatusTests
{
    private static int _passed;

    private static void Equal<T>(T expected, T actual, string name)
    {
        if (!Object.Equals(expected, actual))
            throw new Exception(name + ": expected [" + expected + "], got [" + actual + "]");
        _passed++;
    }

    private static WifiNetworkInfo Network(string ssid, string ip)
    {
        return new WifiNetworkInfo { Ssid = ssid, IPv4 = ip };
    }

    public static int Main()
    {
        try
        {
            Equal(InitialNetworkState.NotTargetWifi,
                NetworkStatus.Classify(Network("Other-WiFi", "192.168.1.8"), InternetProbeResult.Connected), "other Wi-Fi");
            Equal(InitialNetworkState.NotTargetWifi,
                NetworkStatus.Classify(null, InternetProbeResult.Connected), "missing network information");
            Equal(InitialNetworkState.NoIpv4,
                NetworkStatus.Classify(Network("xzit-student", "未获取"), InternetProbeResult.Connected), "missing IPv4");
            Equal(false, NetworkStatus.HasUsableIpv4("169.254.4.2"), "APIPA is unusable");
            Equal(false, NetworkStatus.HasUsableIpv4("127.0.0.1"), "loopback is unusable");
            Equal(false, NetworkStatus.HasUsableIpv4("0.0.0.0"), "unspecified IPv4 is unusable");
            Equal(InitialNetworkState.InternetAvailable,
                NetworkStatus.Classify(Network("xzit-student", "10.1.2.3"), InternetProbeResult.Connected), "validated internet");
            Equal(InitialNetworkState.PortalMayIntercept,
                NetworkStatus.Classify(Network("xzit-student", "10.1.2.3"), InternetProbeResult.Redirected), "portal redirect");
            Equal(InitialNetworkState.PortalMayIntercept,
                NetworkStatus.Classify(Network("xzit-student", "10.1.2.3"), InternetProbeResult.UnexpectedResponse), "unexpected probe response");
            Equal(InitialNetworkState.InternetUnconfirmed,
                NetworkStatus.Classify(Network("xzit-student", "10.1.2.3"), InternetProbeResult.Unreachable), "unreachable probe");
            Equal(InternetProbeResult.Connected,
                InternetConnectivityProbe.ClassifyResponse(HttpStatusCode.OK, "Microsoft Connect Test", null), "NCSI success response");
            Equal(InternetProbeResult.Redirected,
                InternetConnectivityProbe.ClassifyResponse(HttpStatusCode.Found, "", "http://172.16.49.2/"), "redirect response");
            Equal(InternetProbeResult.UnexpectedResponse,
                InternetConnectivityProbe.ClassifyResponse(HttpStatusCode.OK, "login page", null), "intercepted response");
            Equal(InternetProbeResult.Unreachable,
                InternetConnectivityProbe.ClassifyResponse(HttpStatusCode.ServiceUnavailable, "", null), "HTTP error response");

            Console.WriteLine(_passed + " initial network state checks passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.GetType().FullName + ": " + ex.Message);
            return 1;
        }
    }
}
