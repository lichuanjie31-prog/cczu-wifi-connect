# CCZU 一键校园网（安卓版）

支持 Android 8.0 及以上。已在真机和学校网络上实测可用。

## 使用

1. 在系统 Wi-Fi 里连接 `CCZU-CMCC`（安卓不允许应用静默切换热点）。
2. 打开应用，首次填写手机号和验证码，点「保存并连接」。
3. 以后打开应用就会自动认证。

开着 VPN 或代理时认证会失败，请先关闭。

界面与电脑版一致：三步进度、本机 IP（点击复制）、按住约 1 秒注销下线。

## 开发

需要 JDK 17 或更新版本和 Android SDK（API 34）。用 Android Studio 打开本目录，或在本目录运行：

```powershell
.\gradlew testDebugUnitTest assembleDebug
```

调试包生成在 `app\build\outputs\apk\debug\app-debug.apk`，仅供自测。

发布包用 `.\gradlew assembleRelease` 生成。签名配置从用户目录下的 `.cczu-signing\keystore.properties` 读取（`storeFile`、`keyAlias`、`password`），密钥不进仓库；没有这个文件时生成的包不带签名。
