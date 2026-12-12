# 校园网认证页探测工具
# 只发送只读的 GET 请求，不需要、也不会读取你的账号密码；结果只保存在本机，由你自己决定发给谁。
param(
    [string]$Gateway = "",              # 留空则自动检测；测试时可手动指定
    [int[]]$Ports = @(80, 801, 8080, 8443, 1028),
    [string]$OutRoot = ""
)

$ErrorActionPreference = "Continue"
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$strictUtf8 = New-Object Text.UTF8Encoding($false, $true)

if (-not $OutRoot) { $OutRoot = [Environment]::GetFolderPath("Desktop") }
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$dir = Join-Path $OutRoot "portal-probe-$stamp"
New-Item -ItemType Directory -Force -Path $dir, (Join-Path $dir "pages"), (Join-Path $dir "scripts") | Out-Null

$summary = New-Object Collections.Generic.List[string]
function Say([string]$text) { Write-Host $text; $summary.Add($text) }
function Save-Text([string]$path, [string]$text) { [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding($true))) }

# 把本机 MAC 之类的信息打码，页面里经常会回显
function Mask([string]$text) {
    $text = [regex]::Replace($text, '(?i)\b[0-9a-f]{2}([:-])[0-9a-f]{2}(?:\1[0-9a-f]{2}){4}\b', 'XX:XX:XX:XX:XX:XX')
    return [regex]::Replace($text, '(?i)(?<![0-9a-z])[0-9a-f]{12}(?![0-9a-z])', 'XXXXXXXXXXXX')
}

# 有些网关不声明 Content-Encoding 却直接返回 gzip 数据，这里按文件头识别并解压
function Expand-IfGzip([byte[]]$bytes) {
    if ($bytes -and $bytes.Length -gt 2 -and $bytes[0] -eq 0x1f -and $bytes[1] -eq 0x8b) {
        try {
            $in = New-Object IO.MemoryStream(, $bytes); $gz = New-Object IO.Compression.GZipStream($in, [IO.Compression.CompressionMode]::Decompress)
            $out = New-Object IO.MemoryStream; $gz.CopyTo($out); return $out.ToArray()
        } catch { return $bytes }
    }
    return $bytes
}

function Decode([byte[]]$bytes) {
    $bytes = Expand-IfGzip $bytes
    if (-not $bytes -or $bytes.Length -eq 0) { return "" }
    try { return $strictUtf8.GetString($bytes) } catch { return [Text.Encoding]::GetEncoding(54936).GetString($bytes) }
}

# 不走系统代理、不自动跟随跳转，方便看到网关原本的响应
function Get-Raw([string]$url, [int]$timeoutMs = 4000) {
    $r = [ordered]@{ Url = $url; Status = 0; Location = ""; Headers = ""; Bytes = $null; Error = "" }
    try {
        $req = [Net.HttpWebRequest]::Create($url)
        $req.Method = "GET"; $req.Proxy = $null; $req.AllowAutoRedirect = $false
        $req.AutomaticDecompression = [Net.DecompressionMethods]::GZip -bor [Net.DecompressionMethods]::Deflate
        $req.Timeout = $timeoutMs; $req.ReadWriteTimeout = $timeoutMs; $req.UserAgent = "Mozilla/5.0"
        try { $resp = $req.GetResponse() } catch [Net.WebException] { $resp = $_.Exception.Response; if (-not $resp) { throw } }
        $r.Status = [int]$resp.StatusCode
        $r.Location = [string]$resp.Headers["Location"]
        $r.Headers = ($resp.Headers.AllKeys | ForEach-Object { "$_ : $($resp.Headers[$_])" }) -join "`n"
        $ms = New-Object IO.MemoryStream
        $stream = $resp.GetResponseStream(); $buf = New-Object byte[] 8192
        while (($n = $stream.Read($buf, 0, $buf.Length)) -gt 0 -and $ms.Length -lt 1048576) { $ms.Write($buf, 0, $n) }
        $r.Bytes = $ms.ToArray(); $resp.Close()
    } catch { $r.Error = $_.Exception.Message }
    return [pscustomobject]$r
}

function Test-Port([string]$ip, [int]$port, [int]$timeoutMs = 800) {
    try {
        $c = New-Object Net.Sockets.TcpClient
        $iar = $c.BeginConnect($ip, $port, $null, $null)
        $ok = $iar.AsyncWaitHandle.WaitOne($timeoutMs) -and $c.Connected
        $c.Close(); return $ok
    } catch { return $false }
}

Say "=== 校园网认证页探测 $stamp ==="
Say "本工具只发送只读请求，不读取账号密码。"
Say ""

# 1. 网络信息（不含 MAC）
Say "--- 1. 本机网络 ---"
$ssidLine = (netsh wlan show interfaces 2>$null | Select-String '^\s*SSID\s*:' | Select-Object -First 1)
$ssid = if ($ssidLine) { ($ssidLine.ToString() -split ':', 2)[1].Trim() } else { "(未连接 Wi-Fi 或无法读取)" }
Say "Wi-Fi 名称(SSID): $ssid"
$gw = $Gateway; $myIp = ""
try {
    $cfg = Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway -and $_.NetAdapter.Status -eq "Up" } | Select-Object -First 1
    if ($cfg) {
        $myIp = $cfg.IPv4Address.IPAddress
        if (-not $gw) { $gw = $cfg.IPv4DefaultGateway.NextHop }
        Say "本机 IPv4: $myIp"
        Say "默认网关: $($cfg.IPv4DefaultGateway.NextHop)"
        Say "DNS: $(($cfg.DnsServer.ServerAddresses) -join ', ')"
    }
} catch { Say "读取网络配置失败: $($_.Exception.Message)" }
Say ""

# 2. 联网探测：看有没有被重定向到认证页
Say "--- 2. 联网探测（有没有被重定向到认证页） ---"
$candidates = New-Object Collections.Generic.List[string]
$probeDomains = @("microsoft.com", "msn.com", "apple.com", "miui.com", "windows.com")
function Test-ProbeDomain([string]$url) { foreach ($d in $probeDomains) { if ($url -match [regex]::Escape($d)) { return $true } }; return $false }
foreach ($probe in @("http://connect.rom.miui.com/generate_204", "http://www.msftconnecttest.com/redirect", "http://captive.apple.com/")) {
    $r = Get-Raw $probe 3000
    $body = Mask (Decode $r.Bytes)
    Say "GET $probe -> HTTP $($r.Status) $($r.Error)"
    if ($r.Location -and -not (Test-ProbeDomain $r.Location)) { Say "   Location: $(Mask $r.Location)"; $candidates.Add($r.Location) }
    elseif ($r.Location) { Say "   Location: (系统自带的联网检测地址，忽略)" }
    if ($body -match '(?i)(https?://[^\s"''<>]+)' -and -not $r.Location -and $r.Status -ne 204) {
        $m = [regex]::Match($body, '(?i)(?:location\.href|window\.location|url=|NextURL>)\s*=?\s*["'']?(https?://[^\s"''<>]+)')
        if ($m.Success -and -not (Test-ProbeDomain $m.Groups[1].Value)) { Say "   页面内跳转: $($m.Groups[1].Value)"; $candidates.Add($m.Groups[1].Value) }
    }
}
Say ""

# 3. 网关端口
Say "--- 3. 网关端口 ---"
$hosts = New-Object Collections.Generic.List[string]
if ($gw) { $hosts.Add($gw) }
if ($gw -ne "172.19.0.1") { $hosts.Add("172.19.0.1") }
foreach ($c in $candidates) { try { $h = ([Uri]$c).Host; if ($h -and -not $hosts.Contains($h)) { $hosts.Add($h) } } catch {} }
$openBases = New-Object Collections.Generic.List[string]
foreach ($h in $hosts) {
    foreach ($p in $Ports) {
        $open = Test-Port $h $p
        Say ("{0}:{1} {2}" -f $h, $p, $(if ($open) { "开放" } else { "-" }))
        if ($open) { $openBases.Add("http://${h}:$p") }
    }
}
Say ""

# 4. 抓取认证页
Say "--- 4. 认证页内容 ---"
$urls = New-Object Collections.Generic.List[string]
foreach ($c in $candidates) { if ($c -match '^https?://') { $urls.Add($c) } }
foreach ($b in $openBases) {
    foreach ($path in @("/", "/a79.htm", "/a70.htm", "/1.htm", "/drcom/chkstatus?callback=dr1002")) { $urls.Add("$b$path") }
}
$deadBases = @{}; $seen = @{}; $idx = 0; $scriptUrls = New-Object Collections.Generic.List[string]
$firstOkBase = ""; $fileVer = ""
foreach ($u in $urls) {
    if ($seen.ContainsKey($u)) { continue }; $seen[$u] = $true
    $baseKey = try { ([Uri]$u).GetLeftPart([UriPartial]::Authority) } catch { $u }
    if ($deadBases.ContainsKey($baseKey)) { continue }
    $r = Get-Raw $u
    if ($r.Error -and $r.Status -eq 0) { Say "[失败] $(Mask $u) : $($r.Error)"; $deadBases[$baseKey] = $true; continue }
    $text = Mask (Decode $r.Bytes)
    $idx++
    $file = "pages\{0:D2}.html" -f $idx
    Save-Text (Join-Path $dir $file) ("<!-- URL: $(Mask $u)`nHTTP $($r.Status)`n$(Mask $r.Headers)`n-->`n" + $text)
    if (-not $firstOkBase -and $r.Status -eq 200 -and $text -match '(?i)Dr\.COM|DrcomServer|fileVersion') { $firstOkBase = $baseKey }
    if (-not $fileVer) { $fv = [regex]::Match($text, 'fileVersion\s*=\s*"(\d+)"'); if ($fv.Success) { $fileVer = $fv.Groups[1].Value } }
    $title = [regex]::Match($text, '(?is)<title[^>]*>(.*?)</title>').Groups[1].Value.Trim()
    Say "[$idx] $(Mask $u)  HTTP $($r.Status)  标题: $title  ($file)"
    if ($r.Location) { Say "     Location: $(Mask $r.Location)" }

    foreach ($m in [regex]::Matches($text, '(?is)<form\b[^>]*>')) { Say "     表单: $($m.Value -replace '\s+', ' ')" }
    foreach ($m in [regex]::Matches($text, '(?is)<input\b[^>]*>')) { Say "     输入框: $($m.Value -replace '\s+', ' ')" }
    foreach ($m in [regex]::Matches($text, '(?is)<select\b.*?</select>')) { Say "     下拉框: $($m.Value -replace '\s+', ' ')" }
    foreach ($m in [regex]::Matches($text, '(?is)<script\b[^>]*\bsrc\s*=\s*["'']?([^"'' >]+)')) {
        try { $abs = (New-Object Uri((New-Object Uri($u)), $m.Groups[1].Value)).AbsoluteUri; $scriptUrls.Add($abs); Say "     脚本: $abs" } catch {}
    }
    foreach ($m in [regex]::Matches($text, '(?i)[^\r\n]{0,80}(eportal|drcom/login|ajax|\.open\(|login_method|DDDDD|upass|callback=)[^\r\n]{0,120}')) {
        $hint = $m.Value.Trim() -replace '\s+', ' '; if ($hint.Length -gt 240) { $hint = $hint.Substring(0, 240) + "..." }; Say "     线索: $hint"
    }
}
if ($idx -eq 0) { Say "没有抓到任何认证页（可能当前网络没有认证页，或已经是在线状态）。" }
Say ""

# 4b. Dr.COM 4.x 页面把真正的登录逻辑放在 a40/a43 等脚本里，配置由 eportal 接口返回
if ($firstOkBase) {
    foreach ($n in @("a40.js", "a42.js", "a43.js", "a44.js", "a58.js", "a59.js")) {
        $scriptUrls.Add("$firstOkBase/$n" + $(if ($fileVer) { "?v=_$fileVer" } else { "" }))
    }
    $epHost = ([Uri]$firstOkBase).Host
    $epPort = 801
    $ipB64 = if ($myIp) { [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes($myIp)) } else { "" }
    $cfgUrl = "http://${epHost}:$epPort/eportal/portal/page/loadConfig?callback=dr1001&program_index=&wlan_vlan_id=0&wlan_user_ip=$ipB64&wlan_user_ipv6=&wlan_user_ssid=&wlan_user_areaid=&wlan_ac_ip=&wlan_ap_mac=XXXXXXXXXXXX&gw_id=XXXXXXXXXXXX&jsVersion=4.X&v=1234&lang=zh"
    $r = Get-Raw $cfgUrl
    $cfgText = Mask (Decode $r.Bytes)
    $idx++; Save-Text (Join-Path $dir ("pages\{0:D2}.html" -f $idx)) ("<!-- URL: loadConfig`nHTTP $($r.Status) -->`n" + $cfgText)
    Say "[$idx] loadConfig  HTTP $($r.Status)  $($r.Error)"
    Say "     $($cfgText.Substring(0, [Math]::Min(1500, $cfgText.Length)))"
    $pn = [regex]::Match($cfgText, '"program_index"\s*:\s*"([^"]*)"').Groups[1].Value
    $pi = [regex]::Match($cfgText, '"page_index"\s*:\s*"([^"]*)"').Groups[1].Value
    if ($pn -and $pi) {
        foreach ($k in @("pc", "pc_1", "mobile")) {
            $scriptUrls.Add("http://${epHost}:$epPort/eportal/extern/$pn/$pi/$k.js" + $(if ($fileVer) { "?v=_$fileVer" } else { "" }))
        }
    }
}
Say ""

# 5. 同域脚本
Say "--- 5. 认证页脚本 ---"
$sIdx = 0
foreach ($s in ($scriptUrls | Select-Object -Unique | Select-Object -First 30)) {
    $r = Get-Raw $s
    if ($r.Error -and $r.Status -eq 0) { Say "[失败] $s : $($r.Error)"; continue }
    $sIdx++
    $name = "scripts\{0:D2}-{1}" -f $sIdx, ([IO.Path]::GetFileName(([Uri]$s).AbsolutePath) -replace '[^\w\.\-]', '_')
    [IO.File]::WriteAllBytes((Join-Path $dir ($name + ".raw")), [byte[]]$r.Bytes)   # 原始字节，防止转码损坏
    Save-Text (Join-Path $dir $name) (Mask (Decode $r.Bytes))
    $js = Mask (Decode $r.Bytes)
    foreach ($m in [regex]::Matches($js, '(?i)[^
]{0,100}(eportal|ACSetting|login|logout|suffix|@cmcc|@dx|@lt|upass|DDDDD|ajax|XMLHttp)[^
]{0,140}')) {
        $hint = $m.Value.Trim() -replace '\s+', ' '; if ($hint.Length -gt 240) { $hint = $hint.Substring(0, 240) + "..." }; $summary.Add("     脚本线索: $hint")
    }
    Say "已保存 $name  ($s, HTTP $($r.Status), $($r.Bytes.Length) 字节)"
    if ($r.Headers) { Say "     响应头: $(($r.Headers -split "`n") -join ' | ')" }
}
Say ""
Say "=== 完成 ==="

Save-Text (Join-Path $dir "summary.txt") ($summary -join "`r`n")

$zip = "$dir.zip"
try { Compress-Archive -Path "$dir\*" -DestinationPath $zip -Force; Write-Host "`n已生成压缩包：$zip" -ForegroundColor Green; Start-Process explorer.exe "/select,`"$zip`"" }
catch { Write-Host "压缩失败，请直接发送文件夹：$dir" -ForegroundColor Yellow; Start-Process explorer.exe "`"$dir`"" }
Write-Host "请把这个压缩包发给对方（里面没有账号和密码）。" -ForegroundColor Green
