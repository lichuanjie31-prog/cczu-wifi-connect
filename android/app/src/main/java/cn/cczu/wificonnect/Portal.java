package cn.cczu.wificonnect;

import java.io.UnsupportedEncodingException;
import java.net.URI;
import java.net.URLDecoder;
import java.net.URLEncoder;
import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.Charset;
import java.nio.charset.StandardCharsets;
import java.util.Base64;
import java.util.Locale;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Dr.COM ePortal 协议：与电脑版 PortalProtocol.cs 保持一致。不依赖 Android，可在电脑上直接测试。 */
final class Portal {
    enum Outcome { SUCCESS, ALREADY_ONLINE, CREDENTIAL_ERROR, FAILURE }

    static final String HOST = "211.103.11.101";
    static final String AC_NAME = "0011.0519.250.00";
    static final String SSID = "CCZU-CMCC";
    /** 江理工与常州大学共用同一套门户，只有 Wi-Fi 名称不同。 */
    static final String JLG_SSID = "CMCC-JLG";
    static final int PAGE_PORT = 1028;
    static final int API_PORT = 801;

    // 徐工程：Dr.COM 4.x 门户，账号格式 ",0,学号@运营商"
    static final String XZIT_HOST = "172.16.49.2", XZIT_AC_IP = "172.16.49.1", XZIT_AC_NAME = "BRAS", XZIT_SSID = "xzit-student";
    static final String[] XZIT_CARRIER_NAMES = {"中国移动", "中国联通", "中国电信"};
    static final String[] XZIT_CARRIER_SUFFIXES = {"@cmcc", "@unicom", "@telecom"};

    private static final String[] ONLINE_TOKENS = {"already online", "already logged", "已经在线", "已在线"};
    private static final String[] CRED_TOKENS = {"密码", "口令", "账号", "用户不存在", "验证码", "ldap auth error"};

    static final class Reply {
        final String result, retCode, message;

        Reply(String result, String retCode, String message) {
            this.result = result;
            this.retCode = retCode;
            this.message = message;
        }
    }

    static final class Params {
        String ip, mac = "000000000000", acIp = "", acName = AC_NAME;

        Params(String ip) {
            this.ip = ip;
        }
    }

    private Portal() { }

    /** 网关接受的账号写法，按电脑版的顺序依次尝试。 */
    static String[] accounts(String user) {
        return new String[] {",b," + user, ",a," + user, user};
    }

    static String loginPath(String account, String password, Params p, long now) {
        return "/eportal/?" + query("c", "Portal", "a", "login", "callback", "dr" + (now + 1000),
                "login_method", "1", "user_account", account, "user_password", password,
                "wlan_user_ip", p.ip, "wlan_user_ipv6", "", "wlan_user_mac", p.mac,
                "wlan_ac_ip", p.acIp, "wlan_ac_name", p.acName,
                "jsVersion", "3.0", "v", Long.toString(now), "_", Long.toString(now));
    }

    static String logoutPath(String user, String ip, long now) {
        return "/eportal/?" + query("c", "Portal", "a", "logout", "callback", "dr" + (now + 1000),
                "login_method", "1", "user_account", user.isEmpty() ? "drcom" : ",b," + user,
                "user_password", "123", "ac_logout", "0", "wlan_user_ip", ip, "wlan_user_ipv6", "",
                "wlan_vlan_id", "0", "wlan_user_mac", "000000000000", "wlan_ac_ip", "", "wlan_ac_name", AC_NAME,
                "jsVersion", "3.0", "v", Long.toString(now), "_", Long.toString(now));
    }

    static String xzitAccount(String user, String suffix) {
        return ",0," + user + suffix;
    }

    static String xzitLoginPath(String account, String password, String ip, long now) {
        return "/eportal/portal/login?" + query("callback", "dr" + (now % 100000), "login_method", "1",
                "user_account", account, "user_password", password, "wlan_user_ip", ip, "wlan_user_ipv6", "",
                "wlan_user_mac", "000000000000", "wlan_ac_ip", XZIT_AC_IP, "wlan_ac_name", XZIT_AC_NAME,
                "jsVersion", "4.1.3", "terminal_type", "1", "lang", "zh-cn", "v", Long.toString(now % 10000 + 500), "lang", "zh");
    }

    static String xzitLogoutPath(String ip, long now) {
        return "/eportal/portal/logout?" + query("callback", "dr" + (now % 100000), "login_method", "1",
                "user_account", "drcom", "user_password", "123", "ac_logout", "1", "register_mode", "1",
                "wlan_user_ip", ip, "wlan_user_ipv6", "", "wlan_vlan_id", "1", "wlan_user_mac", "000000000000",
                "wlan_ac_ip", "", "wlan_ac_name", "", "jsVersion", "4.1.3", "v", Long.toString(now % 10000 + 500), "lang", "zh");
    }

    private static String query(String... pairs) {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < pairs.length; i += 2) {
            if (i > 0) sb.append('&');
            sb.append(pairs[i]).append('=').append(encode(pairs[i + 1]));
        }
        return sb.toString();
    }

    private static String encode(String value) {
        try {
            return URLEncoder.encode(value, "UTF-8").replace("+", "%20");
        } catch (UnsupportedEncodingException e) {
            throw new AssertionError(e);
        }
    }

    /** 网关返回的中文可能是 UTF-8，也可能是 GBK。 */
    static String decode(byte[] bytes, String charset) {
        if (charset != null && !charset.isEmpty()) {
            try {
                return new String(bytes, Charset.forName(charset));
            } catch (IllegalArgumentException ignored) {
                // 网关写了无法识别的编码名，按内容判断
            }
        }
        try {
            return StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString();
        } catch (CharacterCodingException e) {
            return new String(bytes, Charset.forName("GB18030"));
        }
    }

    /** 解析 dr123({...}) 形式的返回；认不出时返回 null。 */
    static Reply parse(String text) {
        int start = text.indexOf('{'), end = text.lastIndexOf('}');
        if (start < 0 || end <= start) return null;
        String json = text.substring(start, end + 1);
        String message = field(json, "msg");
        if (message.isEmpty()) message = field(json, "ret_msg");
        if (message.isEmpty()) message = field(json, "message");
        String result = field(json, "result"), code = field(json, "ret_code");
        if (result.isEmpty() && code.isEmpty() && message.isEmpty()) return null;
        return new Reply(result, code, decodeBase64(message));
    }

    private static String field(String json, String key) {
        Matcher m = Pattern.compile("\"" + key + "\"\\s*:\\s*(?:\"((?:\\\\.|[^\"\\\\])*)\"|([^,}\\s]+))").matcher(json);
        if (!m.find()) return "";
        if (m.group(1) != null) return unescape(m.group(1));
        return "null".equals(m.group(2)) ? "" : m.group(2);
    }

    private static String unescape(String s) {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            if (c != '\\' || i + 1 >= s.length()) {
                sb.append(c);
                continue;
            }
            char next = s.charAt(++i);
            if (next == 'u' && i + 4 < s.length() && s.substring(i + 1, i + 5).matches("[0-9a-fA-F]{4}")) {
                sb.append((char) Integer.parseInt(s.substring(i + 1, i + 5), 16));
                i += 4;
            } else {
                sb.append(next == 'n' || next == 'r' || next == 't' ? ' ' : next);
            }
        }
        return sb.toString();
    }

    private static String decodeBase64(String msg) {
        if (msg.length() < 8 || msg.length() % 4 != 0 || !msg.matches("[A-Za-z0-9+/]+={0,2}")) return msg;
        try {
            String decoded = decode(Base64.getDecoder().decode(msg), null).trim();
            boolean readable = !decoded.isEmpty() && decoded.indexOf('�') < 0
                    && decoded.chars().noneMatch(Character::isISOControl)
                    && (decoded.indexOf(' ') >= 0 || decoded.chars().anyMatch(c -> c >= 0x4E00 && c <= 0x9FFF));
            return readable ? decoded : msg;
        } catch (IllegalArgumentException e) {
            return msg;
        }
    }

    static Outcome classify(Reply r) {
        if (r.result.equalsIgnoreCase("1") || r.result.equalsIgnoreCase("ok") || r.result.equalsIgnoreCase("true")) {
            return Outcome.SUCCESS;
        }
        String msg = r.message.toLowerCase(Locale.ROOT);
        if (r.retCode.equals("2") || containsAny(msg, ONLINE_TOKENS)) return Outcome.ALREADY_ONLINE;
        if (r.retCode.equals("3") || r.retCode.equals("4") || containsAny(msg, CRED_TOKENS)) return Outcome.CREDENTIAL_ERROR;
        return Outcome.FAILURE;
    }

    private static boolean containsAny(String text, String[] tokens) {
        for (String t : tokens) {
            if (text.contains(t)) return true;
        }
        return false;
    }

    /**
     * 从认证跳转地址里读取本机 IP、MAC 和 AC 参数。
     * 只采信指向学校网关的跳转，别处的认证页（酒店、商场等）一律忽略，账号密码也不会发过去。
     */
    static void applyRedirect(Params p, String url, String portalHost) {
        URI uri;
        try {
            uri = URI.create(url.trim().replace("&amp;", "&"));
        } catch (IllegalArgumentException e) {
            return;
        }
        if (!portalHost.equalsIgnoreCase(uri.getHost()) || uri.getRawQuery() == null) return;
        for (String segment : uri.getRawQuery().split("&")) {
            int eq = segment.indexOf('=');
            if (eq <= 0 || eq == segment.length() - 1) continue;
            String value;
            try {
                value = URLDecoder.decode(segment.substring(eq + 1), "UTF-8");
            } catch (UnsupportedEncodingException | IllegalArgumentException e) {
                continue;
            }
            switch (segment.substring(0, eq).toLowerCase(Locale.ROOT)) {
                case "wlanuserip":
                case "userip":
                    if (value.matches("(\\d{1,3}\\.){3}\\d{1,3}") && !value.equals("0.0.0.0")) p.ip = value;
                    break;
                case "wlanusermac":
                case "usermac":
                    String hex = value.replaceAll("[:\\- ]", "").toLowerCase(Locale.ROOT);
                    if (hex.matches("[0-9a-f]{12}")) p.mac = hex;
                    break;
                case "wlanacip":
                case "acip":
                    p.acIp = value;
                    break;
                case "wlanacname":
                    p.acName = value;
                    break;
                default:
                    break;
            }
        }
    }
}
