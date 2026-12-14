package cn.cczu.wificonnect;

import android.content.SharedPreferences;
import android.net.ConnectivityManager;
import android.net.LinkAddress;
import android.net.LinkProperties;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.util.Log;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.Inet4Address;
import java.net.Proxy;
import java.net.URL;
import java.util.Locale;

/** 在 Wi-Fi 网卡上完成认证。校园网认证前没有外网，系统默认会走流量，所以请求必须绑定到 Wi-Fi。 */
final class Campus {
    static final class Result {
        final Portal.Outcome outcome;
        final String title, detail, ip;
        /** 注销成功：界面按“待机”显示，而不是“失败”。 */
        boolean loggedOut;

        Result(Portal.Outcome outcome, String title, String detail, String ip) {
            this.outcome = outcome;
            this.title = title;
            this.detail = detail;
            this.ip = ip;
        }

        boolean online() {
            return outcome == Portal.Outcome.SUCCESS || outcome == Portal.Outcome.ALREADY_ONLINE;
        }
    }

    private static final class Wifi {
        final Network network;
        final String ip;

        Wifi(Network network, String ip) {
            this.network = network;
            this.ip = ip;
        }
    }

    private static final class Response {
        int status;
        String location, charset;
        byte[] body = new byte[0];
    }

    private static final String TAG = "CczuWifi";

    private final ConnectivityManager cm;
    private final String portalHost, probeUrl;
    private final int apiPort;
    private final boolean xzit;
    private final boolean jlg;
    private final String suffix;

    /** 网关地址和探测地址有默认值，保留在设置存储里便于学校改动或本地测试。 */
    Campus(ConnectivityManager cm, SharedPreferences prefs) {
        this.cm = cm;
        xzit = "xzit".equals(prefs.getString("campus", "cczu"));
        jlg = "jlg".equals(prefs.getString("campus", "cczu"));
        suffix = prefs.getString("carrier", Portal.XZIT_CARRIER_SUFFIXES[0]);
        portalHost = xzit ? Portal.XZIT_HOST : prefs.getString("portalHost", Portal.HOST);
        apiPort = prefs.getInt("apiPort", Portal.API_PORT);
        probeUrl = prefs.getString("probeUrl", "http://connect.rom.miui.com/generate_204");
    }

    Result login(String user, String password) {
        Wifi wifi = findWifi();
        if (wifi == null) return noWifi();

        Portal.Params params = new Portal.Params(wifi.ip);
        try {
            Response probe = get(wifi.network, probeUrl, null, 1500);
            if (probe.status == 204) {
                cm.reportNetworkConnectivity(wifi.network, true);
                return new Result(Portal.Outcome.ALREADY_ONLINE, "已经可以上网", "当前 Wi-Fi 无需认证", wifi.ip);
            }
            if (probe.location != null) Portal.applyRedirect(params, probe.location, portalHost);
        } catch (IOException e) {
            Log.i(TAG, "联网探测失败，直接认证: " + e.getClass().getSimpleName());
        }

        String referer = xzit ? "http://" + portalHost + "/a79.htm"
                : "http://" + portalHost + ":" + Portal.PAGE_PORT + "/a79.htm?wlanacname=" + params.acName + "&ssid=" + ssid();
        String lastError = "认证网关返回格式无法识别";
        String[] accounts = xzit ? new String[] {Portal.xzitAccount(user, suffix)} : Portal.accounts(user);
        for (String account : accounts) {
            Portal.Reply reply;
            try {
                Response r = get(wifi.network, api(xzit ? Portal.xzitLoginPath(account, password, params.ip, System.currentTimeMillis())
                        : Portal.loginPath(account, password, params, System.currentTimeMillis())), referer, 3000);
                reply = Portal.parse(Portal.decode(r.body, r.charset));
            } catch (IOException e) {
                Log.w(TAG, "认证请求失败: " + e.getClass().getSimpleName());
                return new Result(Portal.Outcome.FAILURE, "连不上认证网关",
                        "请确认连的是 " + ssid() + "；开着 VPN 或代理时请先关闭", params.ip);
            }
            if (reply == null) continue;
            Log.i(TAG, "认证返回 result=" + reply.result + " ret_code=" + reply.retCode);
            Portal.Outcome outcome = Portal.classify(reply);
            if (outcome == Portal.Outcome.SUCCESS || outcome == Portal.Outcome.ALREADY_ONLINE) {
                // 让系统立刻重新检测，尽快把流量切回 Wi-Fi
                cm.reportNetworkConnectivity(wifi.network, true);
                String title = outcome == Portal.Outcome.SUCCESS ? "校园网已连接" : "校园网已在线";
                return new Result(outcome, title, reply.message.isEmpty() ? "认证成功" : reply.message, params.ip);
            }
            if (outcome == Portal.Outcome.CREDENTIAL_ERROR) {
                return new Result(outcome, "账号或验证码错误", reply.message, params.ip);
            }
            if (!reply.message.isEmpty()) lastError = reply.message;
        }
        return new Result(Portal.Outcome.FAILURE, "认证失败", lastError, params.ip);
    }

    Result logout(String user) {
        Wifi wifi = findWifi();
        if (wifi == null) return noWifi();
        try {
            Response r = get(wifi.network, api(xzit ? Portal.xzitLogoutPath(wifi.ip, System.currentTimeMillis())
                    : Portal.logoutPath(user, wifi.ip, System.currentTimeMillis())), null, 3000);
            Portal.Reply reply = Portal.parse(Portal.decode(r.body, r.charset));
            boolean ok = reply != null && Portal.classify(reply) == Portal.Outcome.SUCCESS;
            if (ok) cm.reportNetworkConnectivity(wifi.network, false);
            String detail = reply != null && !reply.message.isEmpty() ? reply.message : (ok ? "已下线" : "网关没有确认注销");
            Result result = new Result(Portal.Outcome.FAILURE, ok ? "校园网已注销" : "注销未成功", detail, wifi.ip);
            result.loggedOut = ok;
            return result;
        } catch (IOException e) {
            return new Result(Portal.Outcome.FAILURE, "注销未成功", "连不上认证网关", wifi.ip);
        }
    }

    private String ssid() {
        return xzit ? Portal.XZIT_SSID : jlg ? Portal.JLG_SSID : Portal.SSID;
    }

    private Result noWifi() {
        return new Result(Portal.Outcome.FAILURE, "还没连上 Wi-Fi", "请先在系统设置里连接 " + ssid(), "");
    }

    private String api(String path) {
        return "http://" + portalHost + ":" + apiPort + path;
    }

    private Wifi findWifi() {
        for (Network network : cm.getAllNetworks()) {
            NetworkCapabilities caps = cm.getNetworkCapabilities(network);
            if (caps == null || !caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)
                    || caps.hasTransport(NetworkCapabilities.TRANSPORT_VPN)) continue;
            LinkProperties link = cm.getLinkProperties(network);
            if (link == null) continue;
            for (LinkAddress address : link.getLinkAddresses()) {
                if (address.getAddress() instanceof Inet4Address && !address.getAddress().isLinkLocalAddress()) {
                    return new Wifi(network, address.getAddress().getHostAddress());
                }
            }
        }
        return null;
    }

    private static Response get(Network network, String url, String referer, int timeoutMs) throws IOException {
        HttpURLConnection c = (HttpURLConnection) network.openConnection(new URL(url), Proxy.NO_PROXY);
        try {
            c.setConnectTimeout(timeoutMs);
            c.setReadTimeout(timeoutMs);
            c.setInstanceFollowRedirects(false);
            c.setUseCaches(false);
            c.setRequestProperty("User-Agent", "Mozilla/5.0");
            if (referer != null) c.setRequestProperty("Referer", referer);

            Response r = new Response();
            r.status = c.getResponseCode();
            r.location = c.getHeaderField("Location");
            String type = c.getContentType();
            int at = type == null ? -1 : type.toLowerCase(Locale.ROOT).indexOf("charset=");
            if (at >= 0) r.charset = type.substring(at + 8).split(";")[0].replace("\"", "").trim();
            try (InputStream in = r.status < 400 ? c.getInputStream() : c.getErrorStream()) {
                if (in != null) {
                    ByteArrayOutputStream out = new ByteArrayOutputStream();
                    byte[] buffer = new byte[4096];
                    for (int n; out.size() < 262_144 && (n = in.read(buffer)) > 0; ) out.write(buffer, 0, n);
                    r.body = out.toByteArray();
                }
            }
            return r;
        } finally {
            c.disconnect();
        }
    }
}
