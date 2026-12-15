# CCZU-CMCC 一键校园网

常州大学 `CCZU-CMCC` 校园网的一键连接工具，支持 Windows、安卓手机，以及 iOS 测试版。

<!-- release:start -->
## v2.4.6 更新（2026-12-15）

- 脚本版：Release 附带脚本版压缩包，README 补充智能应用控制拦截的原因、脚本版用法与关闭教程，版本号 2.4.6
- 安卓版新增江理工（CMCC-JLG）支持
- 安卓版新增徐工程（xzit-student）支持，版本号 2.4.5
- docs: README 更新到 v2.4.5 [skip ci]

**下载：** [CCZU-WiFi-Connect.exe](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases/latest/download/CCZU-WiFi-Connect.exe)　|　[脚本版（被智能应用控制拦截时用）](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases/latest/download/CCZU-WiFi-Connect-Scripts.zip)　|　[历史版本](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases)
<!-- release:end -->

| 平台 | 状态 | 获取方式 |
|---|---|---|
| Windows 10 / 11（64 位） | 正式版 | [下载 exe](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases/latest/download/CCZU-WiFi-Connect.exe) |
| Android 8.0 及以上 | 已实测可用 | [下载 apk](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases/latest/download/CCZU-WiFi-Connect.apk) |
| iOS 15 及以上 | 测试版，未经真机验证，需侧载 | [安装说明](ios/README.md) |

每次联网都要打开认证网页、填手机号、等验证码，顺利也得 1 分钟，卡的时候 5 分钟都弄不好。
其实收到过的验证码可以一直用。所以有了这个工具：**双击一次，通常 3 秒内连上网。**

## 三步上手（Windows）

**第 1 步：下载**（现在还没网的话，先用手机热点）

[点这里下载](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases/latest/download/CCZU-WiFi-Connect.exe)（约 140 KB），放进一个单独的、可写入的文件夹（不要放在 `Program Files`）。支持 64 位 Windows 10 / 11，不用安装任何东西。

**第 2 步：打开**

双击运行。如果弹出「Windows 已保护你的电脑」，点「更多信息」→「仍要运行」。

> **提示「智能应用控制已阻止可能不安全的应用」？** 这是 Windows 11 的智能应用控制，exe 没有数字签名所以被拦，没有「仍要运行」按钮。两个办法：改用[脚本版](#被智能应用控制拦截用脚本版)（不用运行 exe，推荐），或者[关闭智能应用控制](#不想用脚本版关闭智能应用控制)。

**第 3 步：填一次账号**

- **校园网账号**：你的手机号
- **密码/验证码**：认证网页发到你手机的验证码。以前收到的短信还在就直接用；没有就打开认证网页获取一次

点「保存并重新连接」。以后双击就能联网。

> 非学校或中国移动官方工具，仅供登录本人账号使用。

<p align="center">
  <img src="docs/connecting.png" width="380" alt="连接中">
  <img src="docs/connected.png" width="380" alt="连接成功">
  <br><sub>界面示意，图中为示例数据</sub>
</p>

> **手动联网约 1 分钟 → 用本工具通常 3 秒内**
> （作者实测：19 次联网日志中位数 1.8 秒，最慢 4.2 秒。实际耗时受信号强度、DHCP 分配速度和认证网关响应影响。）

## 安卓手机版

<p align="center">
  <img src="docs/android.png" width="300" alt="安卓版连接成功界面">
  <br><sub>模拟器截图，图中为示例数据</sub>
</p>

[下载安装包](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases/latest/download/CCZU-WiFi-Connect.apk)（约 660 KB）。安装时如果提示「未知来源应用」，按提示允许本次安装。

1. 在系统 Wi-Fi 里连接 `CCZU-CMCC`。
2. 打开应用，首次填写手机号和验证码，点「保存并连接」。
3. 以后打开应用就会自动认证。

和电脑版的区别：

- **不会替你切换 Wi-Fi**，安卓不允许应用静默切换热点。应用里有「Wi-Fi 设置」按钮可以直接跳过去。
- 没有开机自动连接。
- 开着 VPN 或代理时认证会失败，请先关闭。

> 实测手机登录后，同账号的电脑不会掉线。

## 原理

以下以 Windows 版为例；安卓版向网关发送的认证请求相同。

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

## Windows 版优势

### 省事

- **一次双击完成全流程**：不用手动选 Wi-Fi、不用开浏览器、不用等认证页弹出、不用重复输账号密码。
- **没连过也能用**：电脑里没有 `CCZU-CMCC` 的无线配置时会自动创建；已经连着则跳过切换，直接认证。
- **连上自动退出**：默认倒计时 3 秒关闭，鼠标移入暂停，也可以设置为常驻。
- **不怕重复点**：只会运行一个实例，再次双击会唤起已有窗口并重新连接。
- **可选开机自启**：在「设置」里打开开关后，开机时在后台联网，连上即退出；附近没有 `CCZU-CMCC` 时不做任何事，账号密码错误或认证失败才弹出窗口。默认关闭；移动过 exe 需要重新打开开关。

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

- **单个 exe，约 140 KB**，免安装。使用 Windows 自带的 .NET Framework 4.8，不用另装运行环境。
- **没有第三方依赖包**。
- **不常驻后台**：联网完就退出，没有服务；开机自启默认关闭。

### 好用好看

- 玻璃质感界面，三步进度一眼看清卡在哪里。
- 显示 Wi-Fi 信号、本机 IP、认证网关和外网延迟，点击本机 IP 即可复制。
- 支持注销下线（按住约 1 秒，防止误触）。
- 可一键创建桌面快捷方式、查看日志。

## 被智能应用控制拦截：用脚本版

**现象：** 双击 exe 弹出「智能应用控制已阻止可能不安全的应用」，提示无法验证发布者，只有「正常」和「从 Microsoft Store 获得应用」两个按钮，没有「仍要运行」。

**原因：** Windows 11 的智能应用控制只放行有可信数字签名的程序，本工具的 exe 没有签名，所以被拦。个人项目拿不到这种签名，这不是病毒。

**办法一（推荐）：用脚本版。** 流程和 exe 相同（连 Wi-Fi → 取 IP → 提交认证），只是不运行 exe，也不用关任何防护：

1. 下载[脚本版压缩包](https://github.com/lichuanjie31-prog/cczu-wifi-connect/releases/latest/download/CCZU-WiFi-Connect-Scripts.zip)，右键「全部解压」。不要在压缩包里直接双击，三个文件要在同一个文件夹里。
2. 先在系统 Wi-Fi 列表手动连一次 `CCZU-CMCC`（江理工连 `CMCC-JLG`）。
3. 双击 `CCZU-WiFi-Connect.bat`，会自动打开一个网页，显示连 Wi-Fi、获取 IP、认证的进度。第一次在网页里填账号和密码，之后双击就能联网。
4. 建议：右键 `CCZU-WiFi-Connect.bat` → 发送到 → 桌面快捷方式，以后从桌面双击。

说明：

- 脚本只调用 PowerShell 和 `netsh`（都是系统自带、已签名的程序），在智能应用控制开着的情况下也能运行。
- 网页打不开时，在文件夹地址栏输入 `cmd` 回车，运行 `CCZU-WiFi-Connect.bat -Console` 用命令行版。命令行版的账号保存在同目录 `config.json`，格式与 exe 版相同。
- 如果电脑同时插着网线，请先拔掉，否则认证请求可能走错网卡。
- 账号写错时，网页版在页面里重新填写；命令行版删除 `config.json` 再运行即可。
- 脚本版没有图形界面、开机自启和注销功能。

## 不想用脚本版：关闭智能应用控制

如果不喜欢脚本版的网页，也可以关掉智能应用控制，直接用 exe：

1. 打开 设置 → 隐私和安全性 → Windows 安全中心 → 应用和浏览器控制。
2. 点「智能应用控制设置」，选「关」。
3. 回去重新双击 exe 即可。

注意：

- **关闭后不能再打开**，除非重装 Windows。
- 关闭会降低整机对未知程序的防护，只建议在自己的电脑、且只装正规软件时这么做。
- 如果这一项是灰色或找不到，说明这台电脑没开智能应用控制，拦截来自别的设置，请改用脚本版。

## 配置（Windows）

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

## 其他校区（实验性）

Windows 版的「设置 → 校区」里可以一键切换，目前支持三个校区。**常工已实测可用；江理工尚未经过账号实测**，欢迎反馈。

| 校区 | Wi-Fi 名称 | 认证方式 |
|---|---|---|
| 常州大学 | `CCZU-CMCC` | 常州移动 ePortal（`211.103.11.101`） |
| 江理工 | `CMCC-JLG` | 同上，只有 Wi-Fi 名称不同 |
| 常工 | 不固定（各宿舍楼不同，需先自己连上） | Dr.COM 本地认证（`172.19.0.1`），账号是学号，可选运营商 |

- 常工：先在系统里连上学校的 Wi-Fi，再打开本程序；「运营商」选「校园网」表示不加后缀，选移动 / 联通 / 电信会在学号后面加 `@cmcc` / `@unicom` / `@telecom`。
- 也可以手动填任意 Wi-Fi 名称。安卓版暂不支持。
- 失败时请把日志里「认证接口返回」那一行发给开发者（不含密码）。

## 常见问题

**联网失败怎么排查？** 点「设置 → 日志」查看 `cczu-connect.log`，或在程序所在文件夹打开 PowerShell，运行诊断：

```powershell
.\CCZU-WiFi-Connect.exe --diag --out diag.txt
```

**提交 issue 前请打码。** 日志会隐去密码，但**保留账号（手机号）和 IP**；诊断报告包含网卡 MAC 地址。

**密码安全吗？** 账号密码以**明文**保存在本机 `config.json`，认证接口使用 **HTTP 明文**传输（网关接口如此）。不要把自己的 `config.json` 发给别人。安卓版把账号密码保存在应用私有目录（同样未加密，且不参与系统备份）。另外，`CCZU-CMCC` 是不加密的开放热点，而验证码长期有效，附近的人理论上可以抓包截获，请把它当密码对待，不要和其他账号的密码相同。

**其他学校能用吗？** 认证走 Dr.COM ePortal 接口，参数按常州大学设置。其他学校可以尝试修改配置，但未经测试。

## 开发

需要 .NET SDK（8 或更新版本）和 [.NET Framework 4.8 Developer Pack](https://dotnet.microsoft.com/download/dotnet-framework/net48)，或者直接用装了 .NET 桌面开发组件的 Visual Studio。程序本身面向 .NET Framework 4.8，所以用户不用安装运行环境。

```powershell
# 属性测试与性能基准（13 组，6000+ 用例）
dotnet run --project tests\CczuWifiConnect.Tests -c Release

# 编译程序，生成 src\CczuWifiConnect\bin\Release\net48\校园网一键联网.exe
dotnet build src\CczuWifiConnect\CczuWifiConnect.csproj -c Release
```

| 目录 | 内容 |
|---|---|
| `src/CczuWifiConnect/Core` | Wi-Fi、网卡、认证协议、配置与日志 |
| `src/CczuWifiConnect` | WPF 界面与程序入口 |
| `tests` | Windows 版属性测试与基准 |
| `android` | 安卓版（原生 Java，没有第三方运行库），编译方法见 [android/README.md](android/README.md) |

历史故障与不变量分析见 [INVARIANTS.md](INVARIANTS.md)。

## 致谢

界面设计参考了以下项目（在 WPF 和安卓上重新实现）：

- [bilalgursen/liquid-glass](https://github.com/bilalgursen/liquid-glass)：玻璃材质
- [guanmo-ai/ui-moments](https://github.com/guanmo-ai/ui-moments)：交互动效

## 许可证

[MIT](LICENSE)
