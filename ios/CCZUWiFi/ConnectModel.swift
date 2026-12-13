import Foundation
import Security
import SwiftUI

/// 密码放钥匙串，账号放 UserDefaults。
enum Keychain {
    private static let service = "cn.cczu.wificonnect"

    private static func base(_ key: String) -> [String: Any] {
        [kSecClass as String: kSecClassGenericPassword,
         kSecAttrService as String: service,
         kSecAttrAccount as String: key]
    }

    static func read(_ key: String) -> String {
        var query = base(key)
        query[kSecReturnData as String] = true
        query[kSecMatchLimit as String] = kSecMatchLimitOne
        var out: AnyObject?
        guard SecItemCopyMatching(query as CFDictionary, &out) == errSecSuccess,
              let data = out as? Data else { return "" }
        return String(data: data, encoding: .utf8) ?? ""
    }

    static func write(_ key: String, _ value: String) {
        SecItemDelete(base(key) as CFDictionary)
        guard !value.isEmpty else { return }
        var item = base(key)
        item[kSecValueData as String] = Data(value.utf8)
        item[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlock
        SecItemAdd(item as CFDictionary, nil)
    }
}

@MainActor
final class ConnectModel: ObservableObject {
    enum Phase { case idle, busy, online, failed, loggedOut }
    enum StepState { case pending, active, done, failed }

    @Published var phase: Phase = .idle
    @Published var title = "准备连接"
    @Published var detail = "先在系统设置里连上 \(Portal.ssid)，再回到这里"
    @Published var ip = ""
    @Published var netText = "未连接"
    @Published var username: String
    @Published var password: String
    @Published var showSettings: Bool
    @Published var failedAtWifi = false

    /// 回到前台时是否自动重试。联网成功或手动注销后关闭，避免来回切换应用时反复认证。
    private var retryOnActive = true

    init() {
        username = UserDefaults.standard.string(forKey: "username") ?? ""
        password = Keychain.read("password")
        showSettings = username.isEmpty || password.isEmpty
    }

    var hasCredentials: Bool {
        !username.trimmingCharacters(in: .whitespaces).isEmpty && !password.trimmingCharacters(in: .whitespaces).isEmpty
    }

    var busy: Bool { phase == .busy }

    /// 三步进度：连接 Wi-Fi → 获取 IP → 认证。
    var steps: [StepState] {
        switch phase {
        case .idle, .loggedOut: return [.pending, .pending, .pending]
        case .busy: return [.done, .done, .active]
        case .online: return [.done, .done, .done]
        case .failed: return failedAtWifi ? [.failed, .pending, .pending] : [.done, .done, .failed]
        }
    }

    func appBecameActive() {
        if retryOnActive && hasCredentials { connect() }
    }

    func openWifiSettings() {
        retryOnActive = true
        // 系统没有公开的 Wi-Fi 设置入口：先试这个，不行就退回到本应用的设置页。
        if let wifi = URL(string: "App-Prefs:root=WIFI") {
            UIApplication.shared.open(wifi, options: [:]) { ok in
                if !ok, let app = URL(string: UIApplication.openSettingsURLString) {
                    UIApplication.shared.open(app)
                }
            }
        }
    }

    @discardableResult
    func connect() -> Bool {
        guard !busy else { return false }
        let user = username.trimmingCharacters(in: .whitespaces)
        let pass = password.trimmingCharacters(in: .whitespaces)
        guard !user.isEmpty, !pass.isEmpty else {
            title = "请先填写账号和验证码"
            detail = "账号是手机号，验证码用认证网页发给你的那条短信"
            showSettings = true
            return false
        }
        UserDefaults.standard.set(user, forKey: "username")
        Keychain.write("password", pass)
        run(progress: "正在连接…", hint: "正在通过 Wi-Fi 向认证网关登录") {
            await Campus().login(user: user, password: pass)
        }
        return true
    }

    func logout() {
        retryOnActive = false
        let user = username.trimmingCharacters(in: .whitespaces)
        run(progress: "正在注销…", hint: "正在向校园网发送注销请求") {
            await Campus().logout(user: user)
        }
    }

    private func run(progress: String, hint: String, task: @escaping () async -> Campus.Result) {
        guard !busy else { return }
        phase = .busy
        title = progress
        detail = hint
        netText = "检测中…"
        Task {
            let result = await task()
            show(result)
        }
    }

    private func show(_ r: Campus.Result) {
        title = r.title
        detail = r.detail
        ip = r.ip
        if r.online {
            retryOnActive = false
            phase = .online
            netText = "已联网"
        } else if r.loggedOut {
            phase = .loggedOut
            netText = "已下线"
        } else {
            phase = .failed
            // 没拿到 IP 说明卡在第一步
            failedAtWifi = r.ip.isEmpty
            netText = r.ip.isEmpty ? "未连接" : "未认证"
            if r.outcome == .credentialError { showSettings = true }
        }
    }
}
