package cn.cczu.wificonnect;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

import java.nio.charset.Charset;
import java.nio.charset.StandardCharsets;
import java.util.Base64;

public class PortalTest {
    private static Portal.Outcome outcome(String jsonp) {
        return Portal.classify(Portal.parse(jsonp));
    }

    @Test
    public void classifiesGatewayReplies() {
        assertEquals(Portal.Outcome.SUCCESS, outcome("dr1({\"result\":\"1\",\"msg\":\"认证成功\"})"));
        assertEquals(Portal.Outcome.ALREADY_ONLINE, outcome("dr1({\"result\":\"0\",\"ret_code\":2,\"msg\":\"\"})"));
        assertEquals(Portal.Outcome.CREDENTIAL_ERROR, outcome("dr1({\"result\":\"0\",\"msg\":\"密码错误\"})"));
        assertEquals(Portal.Outcome.FAILURE, outcome("dr1({\"result\":\"0\",\"msg\":\"系统繁忙\"})"));
        assertNull(Portal.parse("<html></html>"));
    }

    @Test
    public void readsEncodedMessages() {
        Charset gbk = Charset.forName("GB18030");
        assertEquals("账号错误", Portal.decode("账号错误".getBytes(gbk), null));
        assertEquals("账号错误", Portal.decode("账号错误".getBytes(StandardCharsets.UTF_8), null));
        assertEquals("密码", Portal.parse("({\"msg\":\"\\u5bc6\\u7801\"})").message);
        String b64 = Base64.getEncoder().encodeToString("ldap auth error".getBytes(StandardCharsets.UTF_8));
        assertEquals("ldap auth error", Portal.parse("({\"result\":\"0\",\"msg\":\"" + b64 + "\"})").message);
    }

    @Test
    public void encodesCredentials() {
        String path = Portal.loginPath(",b,13800000000", "a b&c+d", new Portal.Params("172.29.1.2"), 5);
        assertTrue(path.contains("user_account=%2Cb%2C13800000000"));
        assertTrue(path.contains("user_password=a%20b%26c%2Bd&"));
        assertTrue(path.contains("wlan_user_ip=172.29.1.2&"));
    }

    @Test
    public void trustsRedirectsFromTheCampusGatewayOnly() {
        Portal.Params p = new Portal.Params("10.0.0.2");
        Portal.applyRedirect(p, "http://evil.example/a?wlanuserip=1.2.3.4&wlanacname=x", Portal.HOST);
        assertEquals("10.0.0.2", p.ip);
        assertEquals(Portal.AC_NAME, p.acName);
        Portal.applyRedirect(p, "http://" + Portal.HOST + ":1028/a79.htm?wlanuserip=172.29.9.9"
                + "&wlanusermac=F8:3D:C6:C3:BE:7E&wlanacname=ac2", Portal.HOST);
        assertEquals("172.29.9.9", p.ip);
        assertEquals("f83dc6c3be7e", p.mac);
        assertEquals("ac2", p.acName);
    }

    @Test
    public void jlgSharesCczuPortal() {
        assertEquals("CMCC-JLG", Portal.JLG_SSID);
        assertTrue(Portal.loginPath(",b,138", "x", new Portal.Params("10.0.0.2"), 1).startsWith("/eportal/?c=Portal&a=login"));
    }

    @Test
    public void buildsXzitRequests() {
        assertEquals(",0,2021001@cmcc", Portal.xzitAccount("2021001", "@cmcc"));
        String path = Portal.xzitLoginPath(",0,2021001@cmcc", "p&w", "10.1.2.3", 123456);
        assertTrue(path.startsWith("/eportal/portal/login?"));
        assertTrue(path.contains("user_account=%2C0%2C2021001%40cmcc"));
        assertTrue(path.contains("user_password=p%26w"));
        assertTrue(path.contains("wlan_ac_ip=172.16.49.1") && path.contains("wlan_ac_name=BRAS"));
        assertTrue(Portal.xzitLogoutPath("10.1.2.3", 1).contains("ac_logout=1"));
    }
}
