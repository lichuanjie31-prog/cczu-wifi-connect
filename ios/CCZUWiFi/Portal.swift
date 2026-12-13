import Foundation

/// Dr.COM ePortal 协议：与安卓版 Portal.java、电脑版 PortalProtocol.cs 保持一致。
/// 只依赖 Foundation，不碰网络，可以直接做单元测试。
enum Portal {
    enum Outcome { case success, alreadyOnline, credentialError, failure }

    static let host = "211.103.11.101"
    static let acName = "0011.0519.250.00"
    static let ssid = "CCZU-CMCC"
    static let pagePort = 1028
    static let apiPort = 801

    private static let onlineTokens = ["already online", "already logged", "已经在线", "已在线"]
    private static let credentialTokens = ["密码", "口令", "账号", "用户不存在", "验证码", "ldap auth error"]

    struct Reply {
        var result: String
        var retCode: String
        var message: String
    }

    struct Params {
        var ip: String
        var mac = "000000000000"
        var acIp = ""
        var acName = Portal.acName
    }

    /// 网关接受的账号写法，按电脑版的顺序依次尝试。
    static func accounts(_ user: String) -> [String] {
        [",b," + user, ",a," + user, user]
    }

    static func loginPath(account: String, password: String, params p: Params, now: Int64) -> String {
        "/eportal/?" + query([
            ("c", "Portal"), ("a", "login"), ("callback", "dr\(now + 1000)"),
            ("login_method", "1"), ("user_account", account), ("user_password", password),
            ("wlan_user_ip", p.ip), ("wlan_user_ipv6", ""), ("wlan_user_mac", p.mac),
            ("wlan_ac_ip", p.acIp), ("wlan_ac_name", p.acName),
            ("jsVersion", "3.0"), ("v", String(now)), ("_", String(now)),
        ])
    }

    static func logoutPath(user: String, ip: String, now: Int64) -> String {
        "/eportal/?" + query([
            ("c", "Portal"), ("a", "logout"), ("callback", "dr\(now + 1000)"),
            ("login_method", "1"), ("user_account", user.isEmpty ? "drcom" : ",b," + user),
            ("user_password", "123"), ("ac_logout", "0"), ("wlan_user_ip", ip), ("wlan_user_ipv6", ""),
            ("wlan_vlan_id", "0"), ("wlan_user_mac", "000000000000"), ("wlan_ac_ip", ""), ("wlan_ac_name", acName),
            ("jsVersion", "3.0"), ("v", String(now)), ("_", String(now)),
        ])
    }

    private static let unreserved = CharacterSet(charactersIn:
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~")

    private static func query(_ pairs: [(String, String)]) -> String {
        pairs.map { key, value in
            key + "=" + (value.addingPercentEncoding(withAllowedCharacters: unreserved) ?? "")
        }.joined(separator: "&")
    }

    // MARK: 解码与解析

    private static let gb18030 = String.Encoding(rawValue:
        CFStringConvertEncodingToNSStringEncoding(CFStringEncoding(CFStringEncodings.GB_18030_2000.rawValue)))

    /// 网关返回的中文可能是 UTF-8，也可能是 GBK。
    static func decode(_ data: Data, charset: String? = nil) -> String {
        if let name = charset, !name.isEmpty {
            let cf = CFStringConvertIANACharSetNameToEncoding(name as CFString)
            if cf != kCFStringEncodingInvalidId {
                let enc = String.Encoding(rawValue: CFStringConvertEncodingToNSStringEncoding(cf))
                if let text = String(data: data, encoding: enc) { return text }
            }
            // 网关写了无法识别的编码名，按内容判断
        }
        if let text = String(data: data, encoding: .utf8) { return text }
        return String(data: data, encoding: gb18030) ?? String(decoding: data, as: UTF8.self)
    }

    /// 解析 dr123({...}) 形式的返回；认不出时返回 nil。
    static func parse(_ text: String) -> Reply? {
        guard let start = text.firstIndex(of: "{"), let end = text.lastIndex(of: "}"), start < end else { return nil }
        let json = String(text[start...end])
        var message = field(json, "msg")
        if message.isEmpty { message = field(json, "ret_msg") }
        if message.isEmpty { message = field(json, "message") }
        let result = field(json, "result"), code = field(json, "ret_code")
        if result.isEmpty && code.isEmpty && message.isEmpty { return nil }
        return Reply(result: result, retCode: code, message: decodeBase64(message))
    }

    private static func field(_ json: String, _ key: String) -> String {
        let pattern = #""\#(key)"\s*:\s*(?:"((?:\\.|[^"\\])*)"|([^,}\s]+))"#
        guard let regex = try? NSRegularExpression(pattern: pattern) else { return "" }
        let ns = json as NSString
        guard let m = regex.firstMatch(in: json, range: NSRange(location: 0, length: ns.length)) else { return "" }
        if m.range(at: 1).location != NSNotFound { return unescape(ns.substring(with: m.range(at: 1))) }
        let bare = m.range(at: 2).location != NSNotFound ? ns.substring(with: m.range(at: 2)) : ""
        return bare == "null" ? "" : bare
    }

    private static func unescape(_ s: String) -> String {
        let chars = Array(s)
        var out = ""
        var i = 0
        while i < chars.count {
            let c = chars[i]
            if c != "\\" || i + 1 >= chars.count {
                out.append(c)
                i += 1
                continue
            }
            let next = chars[i + 1]
            i += 2
            if next == "u", i + 4 <= chars.count,
               let code = UInt32(String(chars[i..<i + 4]), radix: 16), let scalar = Unicode.Scalar(code) {
                out.unicodeScalars.append(scalar)
                i += 4
            } else {
                out.append(next == "n" || next == "r" || next == "t" ? " " : next)
            }
        }
        return out
    }

    private static func decodeBase64(_ msg: String) -> String {
        guard msg.count >= 8, msg.count % 4 == 0,
              msg.range(of: #"^[A-Za-z0-9+/]+={0,2}$"#, options: .regularExpression) != nil,
              let data = Data(base64Encoded: msg) else { return msg }
        let decoded = decode(data).trimmingCharacters(in: .whitespacesAndNewlines)
        let scalars = decoded.unicodeScalars
        let readable = !decoded.isEmpty
            && !scalars.contains { $0.value == 0xFFFD || $0.value < 32 || (127...159).contains($0.value) }
            && (decoded.contains(" ") || scalars.contains { (0x4E00...0x9FFF).contains($0.value) })
        return readable ? decoded : msg
    }

    static func classify(_ r: Reply) -> Outcome {
        let result = r.result.lowercased()
        if result == "1" || result == "ok" || result == "true" { return .success }
        let msg = r.message.lowercased()
        if r.retCode == "2" || onlineTokens.contains(where: { msg.contains($0) }) { return .alreadyOnline }
        if r.retCode == "3" || r.retCode == "4" || credentialTokens.contains(where: { msg.contains($0) }) { return .credentialError }
        return .failure
    }

    /// 从认证跳转地址里读取本机 IP、MAC 和 AC 参数。
    /// 只采信指向学校网关的跳转，别处的认证页（酒店、商场等）一律忽略，账号密码也不会发过去。
    static func applyRedirect(_ p: inout Params, url: String, portalHost: String = Portal.host) {
        let cleaned = url.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: "&amp;", with: "&")
        guard let comps = URLComponents(string: cleaned),
              comps.host?.lowercased() == portalHost.lowercased() else { return }
        for item in comps.queryItems ?? [] {
            guard let value = item.value, !value.isEmpty else { continue }
            switch item.name.lowercased() {
            case "wlanuserip", "userip":
                if isIPv4(value) && value != "0.0.0.0" { p.ip = value }
            case "wlanusermac", "usermac":
                let hex = value.replacingOccurrences(of: "[:\\- ]", with: "", options: .regularExpression).lowercased()
                if hex.range(of: "^[0-9a-f]{12}$", options: .regularExpression) != nil { p.mac = hex }
            case "wlanacip", "acip":
                p.acIp = value
            case "wlanacname":
                p.acName = value
            default:
                break
            }
        }
    }

    private static func isIPv4(_ s: String) -> Bool {
        s.range(of: #"^(\d{1,3}\.){3}\d{1,3}$"#, options: .regularExpression) != nil
    }
}
