# CCZU 一键校园网（iOS 版）

**测试版，还没有在真机和学校网络上验证过。** 认证协议与安卓版、电脑版相同，界面按安卓版重做。

支持 iOS 15 及以上，仅 iPhone。

## 安装（侧载）

苹果不允许直接安装没上架 App Store 的应用，需要用自己的 Apple ID 给安装包签名一次。

1. 下载 [CCZU-WiFi-Connect-iOS.ipa](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases/download/ios-latest/CCZU-WiFi-Connect-iOS.ipa)（在手机上下载，或下到电脑上）。
2. 用下面任一工具安装：
   - [AltStore](https://altstore.io)：手机装 AltStore，电脑常开 AltServer，在 AltStore 里打开 .ipa。
   - [Sideloadly](https://sideloadly.io)：电脑上选中 .ipa，连上手机，填 Apple ID，点 Start。
3. 手机上打开 设置 → 通用 → VPN 与设备管理，信任你的 Apple ID。
4. 如果提示需要开启开发者模式：设置 → 隐私与安全性 → 开发者模式，打开后重启。

**免费 Apple ID 签的应用 7 天过期**，到期后打不开，用 AltStore / Sideloadly 重新签一次即可（AltStore 在 Wi-Fi 下能自动续签）。有付费开发者账号（99 美元/年）的话，可以改用 TestFlight，没有 7 天限制。

## 使用

1. 在系统「设置 → 无线局域网」里连接 `CCZU-CMCC`。
2. 打开应用，首次填写手机号和验证码，点「保存并连接」。
3. 以后打开应用就会自动认证。

和安卓版一样：

- **不会替你切换 Wi-Fi**，iOS 不允许应用静默连接热点。
- 没有开机自动连接。
- 开着 VPN 或代理时认证会失败，请先关闭。

## 开发

需要 macOS 和 Xcode 15 以上，以及 [XcodeGen](https://github.com/yonaskolb/XcodeGen)：

```bash
cd ios
brew install xcodegen
xcodegen generate     # 生成 CCZUWiFi.xcodeproj（不进仓库）
open CCZUWiFi.xcodeproj
```

没有 Mac 也能改代码：推送到 `main` 后，GitHub Actions（`.github/workflows/ios.yml`）会在 macOS 上跑测试并打出 .ipa，发布到 [`ios-latest`](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases/tag/ios-latest)。

代码结构：

| 文件 | 作用 |
|---|---|
| `Portal.swift` | 认证协议：拼请求、解析返回、判断结果。对应安卓版 `Portal.java`，不碰网络，有单元测试 |
| `Campus.swift` | 读 Wi-Fi 的 IP、发认证请求。请求禁用蜂窝网络并绕过系统代理，否则 iOS 会因为 Wi-Fi 没外网把请求切到流量 |
| `ConnectModel.swift` | 状态和账号存取（密码放钥匙串） |
| `ContentView.swift` | 界面 |

## 和安卓版的区别

- 读不到当前连的 Wi-Fi 名称（需要付费开发者账号的权限），所以只检查「有没有连上 Wi-Fi」，不检查是不是 `CCZU-CMCC`。
- 「Wi-Fi 设置」按钮用的是系统未公开的跳转地址，新版 iOS 上可能只能打开设置首页。
