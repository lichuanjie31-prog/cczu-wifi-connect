import Foundation

/// 在 Wi-Fi 网卡上完成认证。
/// 校园网认证前没有外网，iOS 可能把请求悄悄切到蜂窝网络，所以请求一律禁用蜂窝并绕过系统代理。
struct Campus {
    struct Result {
        var outcome: Portal.Outcome
        var title: String
        var detail: String
        var ip: String
        /// 注销成功：界面按“待机”显示，而不是“失败”。
        var loggedOut = false

        var online: Bool { outcome == .success || outcome == .alreadyOnline }
    }

    private struct Response {
        var status = 0
        var location: String?
        var charset: String?
        var body = Data()
    }

    var portalHost = Portal.host
    var apiPort = Portal.apiPort
    var probeURL = "http://connect.rom.miui.com/generate_204"

    func login(user: String, password: String) async -> Result {
        guard let ip = Self.wifiIPv4() else { return Self.noWifi() }

        var params = Portal.Params(ip: ip)
        if let probe = try? await get(probeURL, referer: nil, timeout: 1.5) {
            if probe.status == 204 {
                return Result(outcome: .alreadyOnline, title: "已经可以上网", detail: "当前 Wi-Fi 无需认证", ip: ip)
            }
            if let location = probe.location { Portal.applyRedirect(&params, url: location, portalHost: portalHost) }
        }

        let referer = "http://\(portalHost):\(Portal.pagePort)/a79.htm?wlanacname=\(params.acName)&ssid=\(Portal.ssid)"
        var lastError = "认证网关返回格式无法识别"
        for account in Portal.accounts(user) {
            let path = Portal.loginPath(account: account, password: password, params: params, now: Self.nowMillis())
            let response: Response
            do {
                response = try await get(api(path), referer: referer, timeout: 3)
            } catch {
                return Result(outcome: .failure, title: "连不上认证网关",
                              detail: "请确认连的是 \(Portal.ssid)；开着 VPN 或代理时请先关闭", ip: params.ip)
            }
            guard let reply = Portal.parse(Portal.decode(response.body, charset: response.charset)) else { continue }
            let outcome = Portal.classify(reply)
            switch outcome {
            case .success, .alreadyOnline:
                let title = outcome == .success ? "校园网已连接" : "校园网已在线"
                return Result(outcome: outcome, title: title,
                              detail: reply.message.isEmpty ? "认证成功" : reply.message, ip: params.ip)
            case .credentialError:
                return Result(outcome: outcome, title: "账号或验证码错误", detail: reply.message, ip: params.ip)
            case .failure:
                if !reply.message.isEmpty { lastError = reply.message }
            }
        }
        return Result(outcome: .failure, title: "认证失败", detail: lastError, ip: params.ip)
    }

    func logout(user: String) async -> Result {
        guard let ip = Self.wifiIPv4() else { return Self.noWifi() }
        do {
            let r = try await get(api(Portal.logoutPath(user: user, ip: ip, now: Self.nowMillis())), referer: nil, timeout: 3)
            let reply = Portal.parse(Portal.decode(r.body, charset: r.charset))
            let ok = reply.map { Portal.classify($0) == .success } ?? false
            let detail = reply.flatMap { $0.message.isEmpty ? nil : $0.message } ?? (ok ? "已下线" : "网关没有确认注销")
            var result = Result(outcome: .failure, title: ok ? "校园网已注销" : "注销未成功", detail: detail, ip: ip)
            result.loggedOut = ok
            return result
        } catch {
            return Result(outcome: .failure, title: "注销未成功", detail: "连不上认证网关", ip: ip)
        }
    }

    private static func noWifi() -> Result {
        Result(outcome: .failure, title: "还没连上 Wi-Fi", detail: "请先在系统设置里连接 \(Portal.ssid)", ip: "")
    }

    private static func nowMillis() -> Int64 { Int64(Date().timeIntervalSince1970 * 1000) }

    private func api(_ path: String) -> String { "http://\(portalHost):\(apiPort)\(path)" }

    // MARK: 网络

    /// Wi-Fi 网卡（en0）的 IPv4 地址；没连 Wi-Fi 或只拿到 169.254 自分配地址时返回 nil。
    static func wifiIPv4() -> String? {
        var head: UnsafeMutablePointer<ifaddrs>?
        guard getifaddrs(&head) == 0, let first = head else { return nil }
        defer { freeifaddrs(head) }
        var cursor: UnsafeMutablePointer<ifaddrs>? = first
        while let entry = cursor {
            defer { cursor = entry.pointee.ifa_next }
            guard let addr = entry.pointee.ifa_addr, addr.pointee.sa_family == UInt8(AF_INET),
                  String(cString: entry.pointee.ifa_name) == "en0",
                  entry.pointee.ifa_flags & UInt32(IFF_UP) != 0 else { continue }
            var buffer = [CChar](repeating: 0, count: Int(NI_MAXHOST))
            guard getnameinfo(addr, socklen_t(addr.pointee.sa_len), &buffer, socklen_t(buffer.count),
                              nil, 0, NI_NUMERICHOST) == 0 else { continue }
            let ip = String(cString: buffer)
            if !ip.hasPrefix("169.254.") { return ip }
        }
        return nil
    }

    /// 不跟随跳转：认证探测要读 302 的 Location，里面带着本机 IP 等参数。
    private final class NoRedirect: NSObject, URLSessionTaskDelegate {
        func urlSession(_ session: URLSession, task: URLSessionTask,
                        willPerformHTTPRedirection response: HTTPURLResponse,
                        newRequest request: URLRequest,
                        completionHandler: @escaping (URLRequest?) -> Void) {
            completionHandler(nil)
        }
    }

    private func get(_ urlString: String, referer: String?, timeout: TimeInterval) async throws -> Response {
        guard let url = URL(string: urlString) else { throw URLError(.badURL) }
        let config = URLSessionConfiguration.ephemeral
        config.allowsCellularAccess = false
        config.connectionProxyDictionary = [:]
        config.timeoutIntervalForRequest = timeout
        config.timeoutIntervalForResource = timeout + 1
        config.httpShouldSetCookies = false
        config.requestCachePolicy = .reloadIgnoringLocalAndRemoteCacheData
        let session = URLSession(configuration: config, delegate: NoRedirect(), delegateQueue: nil)
        defer { session.finishTasksAndInvalidate() }

        var request = URLRequest(url: url, timeoutInterval: timeout)
        request.setValue("Mozilla/5.0", forHTTPHeaderField: "User-Agent")
        if let referer { request.setValue(referer, forHTTPHeaderField: "Referer") }

        let (data, response) = try await session.data(for: request)
        guard let http = response as? HTTPURLResponse else { throw URLError(.badServerResponse) }
        return Response(status: http.statusCode, location: http.value(forHTTPHeaderField: "Location"),
                        charset: http.textEncodingName, body: data.prefix(262_144))
    }
}
