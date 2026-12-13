import SwiftUI

private extension Color {
    static let ok = Color(red: 0.24, green: 0.86, blue: 0.59)
    static let bad = Color(red: 1.0, green: 0.42, blue: 0.42)
    static let busy = Color(red: 0.30, green: 0.79, blue: 0.94)
    static let idle = Color(red: 0.55, green: 0.60, blue: 0.69)
}

struct ContentView: View {
    @StateObject private var model = ConnectModel()
    @Environment(\.scenePhase) private var scenePhase
    @State private var showPassword = false
    @State private var copied = false
    @State private var holding = false
    @State private var shake: CGFloat = 0

    private var tone: Color {
        switch model.phase {
        case .online: return .ok
        case .failed: return .bad
        case .busy: return .busy
        case .idle, .loggedOut: return .idle
        }
    }

    var body: some View {
        ZStack {
            background
            ScrollView {
                VStack(spacing: 16) {
                    header
                    hero
                    infoCard
                    actions
                    if model.showSettings { settingsPanel }
                    Text("非学校或中国移动官方工具，仅供登录本人账号使用")
                        .font(.footnote)
                        .foregroundColor(.secondary)
                        .padding(.top, 8)
                }
                .padding(.horizontal, 20)
                .padding(.vertical, 24)
            }
        }
        .onChange(of: scenePhase) { phase in
            if phase == .active { model.appBecameActive() }
        }
        .onChange(of: model.phase) { phase in
            if phase == .failed { withAnimation(.default) { shake += 1 } }
        }
    }

    // MARK: 背景

    private var background: some View {
        ZStack {
            Color(red: 0.04, green: 0.06, blue: 0.11)
            Circle().fill(tone.opacity(0.35)).frame(width: 340).blur(radius: 90).offset(x: -120, y: -260)
            Circle().fill(Color(red: 0.48, green: 0.38, blue: 1).opacity(0.30)).frame(width: 320).blur(radius: 90).offset(x: 140, y: 40)
            Circle().fill(Color(red: 0, green: 0.76, blue: 0.78).opacity(0.22)).frame(width: 300).blur(radius: 90).offset(x: -60, y: 320)
        }
        .animation(.easeInOut(duration: 0.6), value: model.phase)
        .ignoresSafeArea()
    }

    // MARK: 顶部

    private var header: some View {
        HStack(spacing: 10) {
            Image(systemName: "wifi")
                .font(.system(size: 16, weight: .bold))
                .frame(width: 34, height: 34)
                .background(Circle().fill(LinearGradient(colors: [.busy, Color(red: 0.48, green: 0.38, blue: 1)],
                                                         startPoint: .topLeading, endPoint: .bottomTrailing)))
            VStack(alignment: .leading, spacing: 1) {
                Text("一键校园网").font(.headline)
                Text("常州大学 · \(Portal.ssid)").font(.caption).foregroundColor(.secondary)
            }
            Spacer()
        }
    }

    // MARK: 状态

    private var hero: some View {
        VStack(spacing: 14) {
            ZStack {
                Circle().fill(tone.opacity(0.18)).frame(width: 104, height: 104)
                Circle().fill(LinearGradient(colors: [tone, tone.opacity(0.65)], startPoint: .topLeading, endPoint: .bottomTrailing))
                    .frame(width: 80, height: 80)
                if model.busy {
                    ProgressView().progressViewStyle(.circular).tint(.white).scaleEffect(1.4)
                } else {
                    Image(systemName: orbSymbol).font(.system(size: 34, weight: .semibold)).foregroundColor(.white)
                }
            }
            .padding(.top, 6)
            Text(model.title).font(.title3.weight(.semibold)).multilineTextAlignment(.center)
            Text(model.detail).font(.subheadline).foregroundColor(.secondary).multilineTextAlignment(.center)
            stepTrack
        }
        .frame(maxWidth: .infinity)
        .padding(20)
        .glass()
        .modifier(Shake(amount: shake))
    }

    private var orbSymbol: String {
        switch model.phase {
        case .online: return "checkmark"
        case .failed: return "xmark"
        case .idle, .loggedOut: return "wifi"
        case .busy: return "wifi"
        }
    }

    private var stepTrack: some View {
        let names = ["连接 Wi-Fi", "获取 IP", "认证"]
        return HStack(alignment: .top, spacing: 0) {
            ForEach(0..<3, id: \.self) { i in
                VStack(spacing: 6) {
                    Circle().fill(color(for: model.steps[i])).frame(width: 12, height: 12)
                    Text(names[i]).font(.caption2).foregroundColor(model.steps[i] == .pending ? .secondary : .primary)
                }
                .frame(maxWidth: .infinity)
            }
        }
        .padding(.top, 4)
        .animation(.easeInOut(duration: 0.3), value: model.phase)
    }

    private func color(for state: ConnectModel.StepState) -> Color {
        switch state {
        case .pending: return Color.white.opacity(0.18)
        case .active: return .busy
        case .done: return .ok
        case .failed: return .bad
        }
    }

    // MARK: 信息

    private var infoCard: some View {
        HStack(spacing: 0) {
            Button(action: copyIP) {
                tile(label: copied ? "✓ 已复制" : "本机 IP", value: model.ip.isEmpty ? "--" : model.ip,
                     labelColor: copied ? .ok : .secondary)
            }
            .buttonStyle(.plain)
            .accessibilityHint("点按复制")
            divider
            tile(label: "网络", value: model.netText, valueColor: tone)
            divider
            tile(label: "认证网关", value: Portal.host)
        }
        .glass()
    }

    private var divider: some View {
        Rectangle().fill(Color.white.opacity(0.1)).frame(width: 1, height: 34)
    }

    private func tile(label: String, value: String, labelColor: Color = .secondary, valueColor: Color = .primary) -> some View {
        VStack(spacing: 4) {
            Text(label).font(.caption).foregroundColor(labelColor)
            Text(value).font(.footnote.weight(.semibold).monospacedDigit()).foregroundColor(valueColor)
                .lineLimit(1).minimumScaleFactor(0.7)
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, 14)
    }

    private func copyIP() {
        guard !model.ip.isEmpty else { return }
        UIPasteboard.general.string = model.ip
        copied = true
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.4) { copied = false }
    }

    // MARK: 按钮

    private var actions: some View {
        VStack(spacing: 12) {
            Button {
                model.connect()
            } label: {
                Text(model.busy ? "正在连接…" : "重新连接").frame(maxWidth: .infinity)
            }
            .buttonStyle(PrimaryButton(tint: tone))
            .disabled(model.busy)

            HStack(spacing: 12) {
                Button("Wi-Fi 设置") { model.openWifiSettings() }
                    .buttonStyle(SecondaryButton())
                Button(model.showSettings ? "收起 ▴" : "设置 ▾") {
                    withAnimation(.easeInOut(duration: 0.25)) { model.showSettings.toggle() }
                }
                .buttonStyle(SecondaryButton())
            }

            logoutButton
        }
    }

    /// 按住约 1 秒才下线，防误触。读屏用户用自定义操作直接触发。
    private var logoutButton: some View {
        Text(holding ? "继续按住…" : "按住注销")
            .font(.body.weight(.medium))
            .foregroundColor(Color(red: 1, green: 0.84, blue: 0.86))
            .frame(maxWidth: .infinity, minHeight: 48)
            .background(
                GeometryReader { geo in
                    Rectangle().fill(Color.bad.opacity(0.35))
                        .frame(width: holding ? geo.size.width : 0)
                        .animation(holding ? .linear(duration: 1.1) : .easeOut(duration: 0.2), value: holding)
                }
            )
            .glass(radius: 14)
            .opacity(model.busy ? 0.4 : 1)
            .onLongPressGesture(minimumDuration: 1.1, maximumDistance: 40, pressing: { pressing in
                if !model.busy { holding = pressing }
            }, perform: {
                holding = false
                if !model.busy { model.logout() }
            })
            .accessibilityElement(children: .ignore)
            .accessibilityLabel("注销校园网")
            .accessibilityAddTraits(.isButton)
            .accessibilityAction { if !model.busy { model.logout() } }
    }

    // MARK: 账号设置

    private var settingsPanel: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("校园网账号").font(.headline)
            field("手机号") {
                TextField("账号（手机号）", text: $model.username)
                    .keyboardType(.numberPad)
                    .textContentType(.username)
                    .disableAutocorrection(true)
                    .textInputAutocapitalization(.never)
            }
            field("验证码") {
                HStack {
                    Group {
                        if showPassword {
                            TextField("验证码 / 密码", text: $model.password)
                        } else {
                            SecureField("验证码 / 密码", text: $model.password)
                        }
                    }
                    .textContentType(.password)
                    .disableAutocorrection(true)
                    .textInputAutocapitalization(.never)
                    Button(showPassword ? "隐藏" : "显示") { showPassword.toggle() }
                        .font(.footnote)
                }
            }
            Text("验证码是认证网页发到手机的那条短信，收到过的一直能用，只需要填一次。")
                .font(.footnote).foregroundColor(.secondary)
            Button {
                if model.connect() { withAnimation { model.showSettings = false } }
            } label: {
                Text("保存并连接").frame(maxWidth: .infinity)
            }
            .buttonStyle(PrimaryButton(tint: .busy))
            .disabled(model.busy)
        }
        .padding(18)
        .glass()
        .transition(.opacity.combined(with: .move(edge: .top)))
    }

    private func field<Content: View>(_ label: String, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(label).font(.caption).foregroundColor(.secondary)
            content()
                .padding(.horizontal, 12)
                .frame(minHeight: 44)
                .background(RoundedRectangle(cornerRadius: 12).fill(Color.black.opacity(0.25)))
        }
    }
}

// MARK: - 样式

private extension View {
    func glass(radius: CGFloat = 20) -> some View {
        background(.ultraThinMaterial, in: RoundedRectangle(cornerRadius: radius, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: radius, style: .continuous).stroke(Color.white.opacity(0.14), lineWidth: 1))
            .clipShape(RoundedRectangle(cornerRadius: radius, style: .continuous))
    }
}

private struct PrimaryButton: ButtonStyle {
    var tint: Color

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.body.weight(.semibold))
            .foregroundColor(.white)
            .frame(minHeight: 50)
            .background(RoundedRectangle(cornerRadius: 16, style: .continuous)
                .fill(LinearGradient(colors: [tint, tint.opacity(0.7)], startPoint: .topLeading, endPoint: .bottomTrailing)))
            .opacity(configuration.isPressed ? 0.75 : 1)
            .scaleEffect(configuration.isPressed ? 0.98 : 1)
    }
}

private struct SecondaryButton: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.subheadline.weight(.medium))
            .foregroundColor(.primary)
            .frame(maxWidth: .infinity, minHeight: 44)
            .glass(radius: 14)
            .opacity(configuration.isPressed ? 0.7 : 1)
    }
}

/// 失败时左右抖一下；amount 每加 1 抖一次。
private struct Shake: GeometryEffect {
    var amount: CGFloat

    var animatableData: CGFloat {
        get { amount }
        set { amount = newValue }
    }

    func effectValue(size: CGSize) -> ProjectionTransform {
        ProjectionTransform(CGAffineTransform(translationX: 7 * sin(amount * .pi * 4), y: 0))
    }
}
