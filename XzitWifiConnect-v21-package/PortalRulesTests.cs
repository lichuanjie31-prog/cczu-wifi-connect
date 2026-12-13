using System;
using System.Text;
using XzitWifiConnect;

internal static class PortalRulesTests
{
    private static int _passed;

    private static void Equal(string expected, string actual, string name)
    {
        if (expected != actual) throw new Exception(name + ": expected [" + expected + "], got [" + actual + "]");
        _passed++;
    }

    private static void Throws(Action action, string name)
    {
        try { action(); }
        catch (ArgumentException) { _passed++; return; }
        throw new Exception(name + ": expected ArgumentException");
    }

    public static int Main()
    {
        try
        {
            Equal("13800000000", PortalRules.AccountFor(" 13800000000 ", Carrier.ChinaMobile), "plain mobile account field");
            Equal("20260001", PortalRules.AccountFor("20260001", Carrier.ChinaUnicom), "plain unicom account field");
            Equal("20260001", PortalRules.AccountFor("20260001", Carrier.ChinaTelecom), "plain telecom account field");
            Equal("@cmcc", PortalRules.CarrierSuffix(Carrier.ChinaMobile), "mobile suffix field");
            Equal("@unicom", PortalRules.CarrierSuffix(Carrier.ChinaUnicom), "unicom suffix field");
            Equal("@telecom", PortalRules.CarrierSuffix(Carrier.ChinaTelecom), "telecom suffix field");
            Throws(delegate { PortalRules.AccountFor(" ", Carrier.ChinaMobile); }, "empty student id");
            string requestUrl = PortalRules.BuildLoginUrl("20260001", "test-secret", Carrier.ChinaMobile, "10.3.247.192", "172.16.49.1");
            if (!requestUrl.StartsWith("http://172.16.49.2:801/eportal/portal/login?", StringComparison.Ordinal))
                throw new Exception("request endpoint mismatch");
            if (!requestUrl.Contains("callback=dr1003") || !requestUrl.Contains("login_method=1"))
                throw new Exception("request protocol parameters missing");
            if (!requestUrl.Contains("user_account=%2C0%2C20260001%40cmcc"))
                throw new Exception("carrier account format mismatch");
            if (!requestUrl.Contains("user_password=test-secret") || !requestUrl.Contains("wlan_user_ip=10.3.247.192") ||
                !requestUrl.Contains("wlan_ac_ip=172.16.49.1") || !requestUrl.Contains("wlan_ac_name=BRAS"))
                throw new Exception("request identity parameters missing");
            if (!requestUrl.Contains("wlan_user_ipv6=8"))
                throw new Exception("IPv6 portal parameter mismatch");
            int portalResult;
            string portalMessage;
            if (!PortalRules.TryParseLoginResponse("dr1003({\"result\":1,\"msg\":\"Portal协议认证成功！\"});", out portalResult, out portalMessage) ||
                portalResult != 1 || portalMessage != "Portal协议认证成功！")
                throw new Exception("successful JSONP response was not parsed");
            if (!PortalRules.TryParseLoginResponse("dr1003({\"result\":0,\"msg\":\"认证失败\"});", out portalResult, out portalMessage) ||
                portalResult != 0 || portalMessage != "认证失败")
                throw new Exception("failed JSONP response was not parsed");
            if (PortalRules.TryParseLoginResponse("not-jsonp", out portalResult, out portalMessage))
                throw new Exception("invalid response should not be accepted");
            Equal("校园网已连接", PortalRules.ClassifyPage("http://172.16.49.2/Dr.COMWebLoginID_3.htm", ""), "success page");
            if (!PortalRules.IsAuthenticatedPortalState("注销页", "", true))
                throw new Exception("logout page with logout control should confirm authentication");
            if (PortalRules.IsAuthenticatedPortalState("上网登录页", "", false))
                throw new Exception("login page should not confirm authentication");
            if (!PortalRules.IsAuthenticatedPortalState("", "You have successfully logged into our system", false))
                throw new Exception("success text should confirm authentication");
            _passed += 3;
            Equal("账号或密码错误，请核对学号、密码和运营商", PortalRules.ClassifyPage("http://172.16.49.2/a79.htm", "密码错误"), "credential error");
            Equal("设备已经在线", PortalRules.ClassifyPage("http://172.16.49.2/a79.htm", "用户已经在线"), "already online");
            Equal("校园网已下线", PortalRules.ClassifyLogoutPage("校园网账号注销成功"), "logout success page");
            Equal("校园网注销失败，请检查网络状态后重试", PortalRules.ClassifyLogoutPage("注销失败，请稍后重试"), "logout failure page");
            Equal("门户未返回明确的下线结果，请检查当前账号状态", PortalRules.ClassifyLogoutPage("校园网认证页面"), "unknown logout response");
            Console.WriteLine(_passed + " protocol and response checks passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.GetType().FullName + ": " + ex.Message);
            return 1;
        }
    }
}
