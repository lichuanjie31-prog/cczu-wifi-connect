using System;
using System.Text;
using System.Text.RegularExpressions;

namespace XzitWifiConnect
{
    public enum Carrier
    {
        ChinaMobile,
        ChinaUnicom,
        ChinaTelecom
    }

    public static class PortalRules
    {
        public static string CarrierSuffix(Carrier carrier)
        {
            switch (carrier)
            {
                case Carrier.ChinaMobile: return "@cmcc";
                case Carrier.ChinaUnicom: return "@unicom";
                case Carrier.ChinaTelecom: return "@telecom";
                default: throw new ArgumentOutOfRangeException("carrier");
            }
        }

        public static string AccountFor(string studentId, Carrier carrier)
        {
            if (String.IsNullOrWhiteSpace(studentId))
                throw new ArgumentException("请输入学号。", "studentId");
            // Dr.COM's form submits the plain account in DDDDD and the ISP suffix
            // separately through ISP_select; its own JavaScript combines them.
            CarrierSuffix(carrier);
            return studentId.Trim();
        }

        public static string BuildLoginUrl(string studentId, string password, Carrier carrier, string userIp, string accessPointIp)
        {
            if (String.IsNullOrWhiteSpace(studentId)) throw new ArgumentException("请输入学号。", "studentId");
            if (String.IsNullOrEmpty(password)) throw new ArgumentException("请输入密码。", "password");
            if (String.IsNullOrWhiteSpace(userIp)) throw new ArgumentException("未获取本机 IP 地址。", "userIp");
            if (String.IsNullOrWhiteSpace(accessPointIp)) throw new ArgumentException("未获取认证网关地址。", "accessPointIp");

            string account = ",0," + studentId.Trim() + CarrierSuffix(carrier);
            StringBuilder query = new StringBuilder();
            AppendParameter(query, "callback", "dr1003");
            AppendParameter(query, "login_method", "1");
            AppendParameter(query, "user_account", account);
            AppendParameter(query, "user_password", password);
            AppendParameter(query, "wlan_user_ip", userIp.Trim());
            AppendParameter(query, "wlan_user_ipv6", "8");
            AppendParameter(query, "wlan_user_mac", "0000000000000000");
            AppendParameter(query, "wlan_ac_ip", "172.16.49.1");
            AppendParameter(query, "wlan_ac_name", "BRAS");
            AppendParameter(query, "jsVersion", "4.1.3");
            AppendParameter(query, "terminal_type", "1");
            AppendParameter(query, "lang", "zh-cn");
            AppendParameter(query, "v", "9778");
            AppendParameter(query, "lang", "zh");
            return "http://172.16.49.2:801/eportal/portal/login?" + query.ToString();
        }

        private static void AppendParameter(StringBuilder query, string name, string value)
        {
            if (query.Length > 0) query.Append('&');
            query.Append(Uri.EscapeDataString(name));
            query.Append('=');
            query.Append(Uri.EscapeDataString(value ?? String.Empty));
        }

        public static bool TryParseLoginResponse(string response, out int result, out string message)
        {
            result = -1;
            message = "门户返回了无法识别的响应。";
            if (String.IsNullOrWhiteSpace(response)) return false;

            Match resultMatch = Regex.Match(response, "\\\"result\\\"\\s*:\\s*(-?\\d+)");
            if (!resultMatch.Success) return false;
            if (!Int32.TryParse(resultMatch.Groups[1].Value, out result)) return false;

            Match messageMatch = Regex.Match(response, "\\\"msg\\\"\\s*:\\s*\\\"((?:\\\\.|[^\\\"\\\\])*)\\\"");
            if (messageMatch.Success)
                message = Regex.Unescape(messageMatch.Groups[1].Value);
            else
                message = result == 1 ? "认证成功" : "门户返回认证失败。";
            return true;
        }

        public static bool IsAuthenticatedPortalState(string title, string bodyText, bool hasLogoutControl)
        {
            string body = (bodyText ?? String.Empty).ToLowerInvariant();
            string pageTitle = title ?? String.Empty;
            bool successText = body.Contains("您已经成功登录") || body.Contains("您已成功登录") ||
                body.Contains("已经成功登录") || body.Contains("已成功登录") ||
                body.Contains("you have successfully logged into our system");
            return successText || (pageTitle.Contains("注销页") && hasLogoutControl);
        }
        public static string ClassifyPage(string url, string bodyText)
        {
            string text = (bodyText ?? String.Empty).ToLowerInvariant();
            string address = (url ?? String.Empty).ToLowerInvariant();
            if (address.Contains("webloginid_3") || text.Contains("认证成功") || text.Contains("登录成功"))
                return "校园网已连接";
            if (text.Contains("密码错误") || text.Contains("账号不存在") || text.Contains("用户名或密码"))
                return "账号或密码错误，请核对学号、密码和运营商";
            if (text.Contains("已经在线") || text.Contains("已在线"))
                return "设备已经在线";
            if (address.Contains("172.16.49.2"))
                return "认证页已打开，请检查填写内容后重试";
            return "已提交认证，请确认浏览器页面的结果";
        }

        public static string ClassifyLogoutPage(string bodyText)
        {
            string text = (bodyText ?? String.Empty).ToLowerInvariant();
            if (text.Contains("注销成功") || text.Contains("下线成功") || text.Contains("已下线") || text.Contains("退出成功"))
                return "校园网已下线";
            if (text.Contains("注销失败") || text.Contains("下线失败") || text.Contains("退出失败") || text.Contains("注销错误"))
                return "校园网注销失败，请检查网络状态后重试";
            return "门户未返回明确的下线结果，请检查当前账号状态";
        }

        public static bool HasLogoutResult(string bodyText)
        {
            string text = (bodyText ?? String.Empty).ToLowerInvariant();
            return text.Contains("注销成功") || text.Contains("下线成功") || text.Contains("已下线") || text.Contains("退出成功") ||
                text.Contains("注销失败") || text.Contains("下线失败") || text.Contains("退出失败") || text.Contains("注销错误");
        }
    }
}
