using System;
using System.IO;
using System.Net;
using System.Text;

namespace XzitWifiConnect
{
    internal static class PortalClient
    {
        public static bool Authenticate(string studentId, string password, Carrier carrier, WifiNetworkInfo networkInfo, out string message)
        {
            message = "";
            if (networkInfo == null)
            {
                message = "没有可用的网络信息。";
                return false;
            }

            try
            {
                string url = PortalRules.BuildLoginUrl(studentId, password, carrier, networkInfo.IPv4, networkInfo.Gateway);
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.Accept = "*/*";
                request.Referer = "http://172.16.49.2/a79.htm";
                request.Timeout = 20000;
                request.ReadWriteTimeout = 20000;
                request.AllowAutoRedirect = false;

                string responseText;
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    responseText = reader.ReadToEnd();

                int result;
                string portalMessage;
                if (!PortalRules.TryParseLoginResponse(responseText, out result, out portalMessage))
                {
                    message = "门户响应格式无法识别，请检查网络状态后重试。";
                    return false;
                }

                message = "result=" + result + "; msg=" + portalMessage;
                return result == 1;
            }
            catch (WebException ex)
            {
                HttpWebResponse response = ex.Response as HttpWebResponse;
                if (response != null)
                {
                    try
                    {
                        using (Stream stream = response.GetResponseStream())
                        using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                        {
                            string body = reader.ReadToEnd();
                            int result;
                            string portalMessage;
                            if (PortalRules.TryParseLoginResponse(body, out result, out portalMessage))
                            {
                                message = "result=" + result + "; msg=" + portalMessage;
                                return result == 1;
                            }
                        }
                    }
                    catch { }
                    finally { response.Close(); }
                }
                message = "连接认证服务器失败（" + ex.Status + "）。";
                return false;
            }
            catch (Exception)
            {
                message = "构造或解析认证请求失败，请检查网络状态后重试。";
                return false;
            }
        }
    }
}
