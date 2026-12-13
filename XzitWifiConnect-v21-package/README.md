# 徐工院校园网一键认证（Windows，第二十一版）

第二十一版沿用第二十版的 WinForms 界面和校园网认证流程，新增启动时的只读网络状态检查。打开程序后先读取当前 Wi-Fi 和 IPv4；只有连接 xzit-student 且获取可用 IPv4 时，才通过 Microsoft NCSI 检测地址检查互联网连通性。此检查不会自动连接 Wi-Fi、提交账号密码或触发门户认证，检测失败也不会直接断言认证失败。

首屏将分别显示未接入目标 Wi-Fi、尚无可用 IPv4、互联网可访问、疑似门户拦截和无法确认等状态。仅在连通性探测返回预期响应时显示互联网可访问；Wi-Fi 和 IP 本身不会被误报为已经联网。点击“重新连接 / 开始认证”后，仍使用第二十版既有连接和认证流程。运营商选择控件和视觉样式继续使用自绘控件，选择结果映射到原有运营商枚举。

主窗口高度约 680 像素；点击“设置”后，窗口会在屏幕空间足够时扩高以展示账号表单，较矮屏幕则保留内容滚动。诊断日志仍可单独展开。Wi-Fi 自动关联、IPv4 获取、认证协议、门户识别、注销操作和本机加密凭据存储均沿用第二十版实现，没有接入预览页面中的模拟数据或演示控制。

## 使用

1. 打开程序后先查看当前网络状态。启动检查是只读的，最多等待约数秒；它不会自动提交认证。
2. 首次使用时点击主窗口“设置”，填写学号、密码和运营商，选择“保存账号设置”。账号仍加密保存在当前 Windows 用户中。
3. 点击“重新连接 / 开始认证”。程序会连接 xzit-student，等待获取 IPv4，再按原有校园网门户协议发送认证请求。
4. 状态卡和步骤指示器会随真实连接回调更新；网络信息区显示 Wi-Fi 名称、本机 IPv4、认证网关和当前网络状态，状态卡显示本次用时。
5. “注销下线”仍尝试点击门户提供的注销控件。“Wi-Fi 设置”仍打开 Windows 网络设置。设置卡片中可修改账号或清除本机保存信息。
6. 认证失败时，展开“连接诊断信息”查看日志；日志仍可选中复制。也可使用出现的“手动打开认证门户”入口。

仅供界面截图使用的 --ui-preview 参数会显示明确标注“预览模式 · 未检测”的首屏，跳过设备网络读取，也不加载或写入保存的账号。

认证门户地址为 172.16.49.2。使用多运营商账号前需在学校自助服务页面绑定。账号信息保存在当前 Windows 用户的 LocalAppData 加密文件中，不会明文写入配置文件。

## 验证边界

网络状态分类和探测响应测试、运营商菜单选择生命周期回归测试、认证请求构造和门户 JSONP 解析测试均通过。启动连通性探测只验证 NCSI 测试响应，不保证所有网站或校内服务均可访问；代理、网络策略或 NCSI 服务不可用时可能显示“无法确认”。Windows WLAN 自动关联、真实门户认证和注销操作仍需在校内实机验证。

## 编译

需要 Windows .NET Framework 4.8 Developer Pack / C# 编译器。

```powershell
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$framework\csc.exe" /nologo /target:winexe /out:XzitWifiConnect-v21.exe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll src\Program.cs src\LoginForm.cs src\ProgressSteps.cs src\SettingsForm.cs src\UiTheme.cs src\PortalRules.cs src\PortalClient.cs src\WifiConnector.cs src\CredentialStore.cs src\NetworkStatus.cs

& "$framework\csc.exe" /nologo /target:exe /out:CarrierPickerLifecycleTests.exe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\UiTheme.cs CarrierPickerLifecycleTests.cs
.\CarrierPickerLifecycleTests.exe

& "$framework\csc.exe" /nologo /target:exe /out:PortalRulesTests.exe /r:System.dll src\PortalRules.cs PortalRulesTests.cs
.\PortalRulesTests.exe

& "$framework\csc.exe" /nologo /target:exe /out:NetworkStatusTests.exe /r:System.dll src\WifiConnector.cs src\NetworkStatus.cs tests\NetworkStatusTests.cs
.\NetworkStatusTests.exe
```
