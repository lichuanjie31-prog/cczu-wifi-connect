# CCZU-CMCC 一键校园网

常州大学 `CCZU-CMCC` 移动校园网的 Windows 一键连接工具。**双击一次**，自动连 Wi-Fi、等待分配 IP、完成认证。

> **手动联网约 50 秒 → 用本工具通常 3 秒内**
> （作者实测：19 次联网日志中位数 1.8 秒，最慢 4.2 秒。实际耗时受信号强度、DHCP 分配速度和认证网关响应影响。）

> 非学校或中国移动官方工具，仅供登录本人账号使用。

<p align="center">
  <img src="docs/connecting.png" width="380" alt="连接中">
  <img src="docs/connected.png" width="380" alt="连接成功">
  <br><sub>界面示意，图中为示例数据</sub>
</p>

## 原理

### 联网其实只要三件事

1. 连上 `CCZU-CMCC` 热点（它没有 Wi-Fi 密码）。
2. 拿到一个本机 IP。
3. 让认证网关放行这个 IP。

认证网页只是第 3 步的一张表单。点下「登录」时，它做的事就是向网关发一个 HTTP 请求。**程序自己把这个请求发出去，网页就不需要了。**

<p align="center">
  <img src="docs/principle.svg" width="860" alt="一键联网原理：连接热点、获取 IP、向认证网关发送一条请求、网关放行">
</p>

### 为什么能自动化

请求大致长这样（省略了部分参数）：

```text
GET http://211.103.11.101:801/eportal/?c=Portal&a=login
    &user_account=,b,<账号>
    &user_password=<验证码>
    &wlan_user_ip=<本机 IP>
    &wlan_ac_name=0011.0519.250.00

返回：dr…({"result":"1","msg":"认证成功"})
```

要让程序代劳，请求里的每一项都得事先知道，或者能自己算出来：

| 请求里的内容 | 从哪里来 |
|---|---|
| 发给谁 | 网关地址固定：`211.103.11.101:801` |
| 账号 | 首次填写后保存在本机 |
| **验证码** | **长期有效**，填一次后一直复用 |
| 本机 IP | 每次可能不同，程序从无线网卡读取 |
| AC 名称（接入控制器的编号） | 固定值 |
| 时间戳、`callback` | 程序现场生成 |

整个方案靠两个前提：

- **验证码可以重复使用。** 它实际上就是一个固定密码，网关只核对对不对，不要求是新的。
- **认证地址固定。** 不用打开网页去找该往哪里提交。

如果改成每次登录都要新的短信验证码，或者加上图形验证码，这个办法就失效了。

### 为什么快

从头想一遍：联网时真正绕不开的只有无线关联、分配 IP 和一次网络往返。手动操作的其余时间都花在「给人看、等人点」上。

| 手动联网 | 本工具 |
|---|---|
| 打开 Wi-Fi 列表，找到并点选 | 调用 Windows 接口直接连接 |
| 等认证页弹出来 | 不需要认证页 |
| 浏览器跳转、加载网页 | 按 IP 直接请求接口，不查 DNS |
| 找输入框，填账号和验证码 | 已经保存 |
| 点登录，看是否成功 | 发请求，读返回的 `result` |

再加上几处工程上的处理：

- **不空等**：监听 Wi-Fi 和 IP 的变化通知，状态一变就进入下一步，定时检查只作兜底。
- **不等界面**：程序启动后先开始联网，窗口同时加载。
- **先走近路**：默认直接请求固定地址；只有失败且不是账号问题时，才去识别认证页的跳转参数再试一次。

从上图可以看出，时间主要花在连 Wi-Fi 上，认证本身不到 0.1 秒。

### 程序结构

<p align="center">
  <img src="docs/architecture.svg" width="760" alt="程序架构：入口、界面、连接编排，以及无线、IP、认证三个模块">
</p>

## 优势

### 省事

- **一次双击完成全流程**：不用手动选 Wi-Fi、不用开浏览器、不用等认证页弹出、不用重复输账号密码。
- **没连过也能用**：电脑里没有 `CCZU-CMCC` 的无线配置时会自动创建；已经连着则跳过切换，直接认证。
- **连上自动退出**：默认倒计时 3 秒关闭，鼠标移入暂停，也可以设置为常驻。
- **不怕重复点**：只会运行一个实例，再次双击会唤起已有窗口并重新连接。

### 快

- **只做必要的事**：跳过认证网页，一条请求完成认证（见[原理](#原理)）。
- **原生系统接口**：直接调用 `wlanapi.dll` 和 `iphlpapi.dll` 读取网卡与 IP。

### 稳

- **直连失败有后备方案**：自动从认证跳转页识别网关和 AC 参数后重试。
- **识别已在线**：无需认证时直接提示，不重复提交。
- **兼容代理软件**：认证请求不走系统代理，并绑定无线网卡的 IP；能识别 Clash Fake-IP 和常见虚拟网卡。开启 TUN 模式仍失败时，会提示把认证网关设为直连。
- **超时与重试**：Wi-Fi 连接和 IP 获取都有超时上限，不会一直转圈；Wi-Fi 迟迟连不上会自动重试一次。
- **中文提示不乱码**：兼容网关返回的 UTF-8、GBK 和 Base64 错误信息，账号密码错误时直接打开设置。

### 轻

- **单个 exe，约 320 KB**，免安装。
- **没有第三方依赖包**。
- **不常驻后台**：联网完就退出，没有服务，也不自启动。

### 好用好看

- 玻璃质感界面，三步进度一眼看清卡在哪里。
- 显示 Wi-Fi 信号、本机 IP、认证网关和外网延迟，点击本机 IP 即可复制。
- 支持注销下线（按住约 1 秒，防止误触）。
- 可一键创建桌面快捷方式、查看日志。

## 使用方法

**环境要求**：64 位 Windows 10 / 11，带无线网卡，安装 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)。

1. 从 [Releases](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases) 下载 exe，放到一个单独的、可写入的文件夹（不要放在 `Program Files`）。
2. 双击运行。首次使用会提示未填写账号，并自动展开设置面板。
3. 填写校园网账号和密码，点「保存并重新连接」。
4. 以后双击即可联网。

### 配置项

设置保存在 exe 同目录的 `config.json`：

| 字段 | 默认值 | 说明 |
|---|---|---|
| `ssid` | `CCZU-CMCC` | 校园网 Wi-Fi 名称 |
| `username` | 空 | 校园网账号 |
| `password` | 空 | 密码或验证码 |
| `portalHost` | `211.103.11.101` | 认证网关 |
| `portalPagePort` | `1028` | 认证页端口 |
| `portalApiPort` | `801` | 认证接口端口 |
| `defaultAcName` | `0011.0519.250.00` | 默认 AC 名称 |
| `autoCloseSeconds` | `3` | 成功后自动关闭的秒数，`0` 为不关闭 |

## 常见问题

**联网失败怎么排查？** 点「设置 → 日志」查看 `cczu-connect.log`，或运行诊断：

```powershell
.\CCZU一键联网.exe --diag --out diag.txt
```

**提交 issue 前请打码。** 日志会隐去密码，但**保留账号（手机号）和 IP**；诊断报告包含网卡 MAC 地址。

**密码安全吗？** 账号密码以**明文**保存在本机 `config.json`，认证接口使用 **HTTP 明文**传输（网关接口如此）。不要把自己的 `config.json` 发给别人。另外，`CCZU-CMCC` 是不加密的开放热点，而验证码长期有效，附近的人理论上可以抓包截获，请把它当密码对待，不要和其他账号的密码相同。

**其他学校能用吗？** 认证走 Dr.COM ePortal 接口，参数按常州大学设置。其他学校可以尝试修改配置，但未经测试。

## 开发

需要 .NET 10 SDK。

```powershell
# 属性测试与性能基准（13 组，6000+ 用例）
dotnet run --project tests\CczuWifiConnect.Tests -c Release

# 发布单文件程序
dotnet publish src\CczuWifiConnect\CczuWifiConnect.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o dist
```

| 目录 | 内容 |
|---|---|
| `src/CczuWifiConnect/Core` | Wi-Fi、网卡、认证协议、配置与日志 |
| `src/CczuWifiConnect` | WPF 界面与程序入口 |
| `tests` | 属性测试与基准 |

历史故障与不变量分析见 [INVARIANTS.md](INVARIANTS.md)。

## 致谢

界面设计参考了以下项目（用 WPF 重新实现）：

- [bilalgursen/liquid-glass](https://github.com/bilalgursen/liquid-glass)：玻璃材质
- [guanmo-ai/ui-moments](https://github.com/guanmo-ai/ui-moments)：交互动效

## 许可证

[MIT](LICENSE)
