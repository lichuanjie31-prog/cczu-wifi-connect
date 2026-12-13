# 校园网一键联网（脚本版）
# 给被 Windows「智能应用控制」拦截 exe 的用户使用。流程与 exe 版相同：连 Wi-Fi -> 取 IP -> 向认证网关提交账号。
# 只用 PowerShell 自带命令，不依赖 .NET 方法调用，所以在智能应用控制强制的「受限语言模式」下也能运行。
# 默认打开浏览器页面显示进度并完成认证（账号保存在浏览器里）；加 -Console 则在命令行里完成，账号保存在同目录 config.json（与 exe 版一致）。
param([switch]$Console, [switch]$LibOnly)

$ErrorActionPreference = 'Stop'
$ConfigPath = Join-Path $PSScriptRoot 'config.json'

function Write-Step($msg) { Write-Host "  $msg" }
function Write-Ok($msg)   { Write-Host "  [成功] $msg" -ForegroundColor Green }
function Write-Fail($msg) { Write-Host "  [失败] $msg" -ForegroundColor Red }

function New-DefaultConfig {
    [ordered]@{
        ssid = 'CCZU-CMCC'; username = ''; password = ''
        portalHost = '211.103.11.101'; portalPagePort = 1028; portalApiPort = 801
        defaultAcName = '0011.0519.250.00'; autoCloseSeconds = 3
    }
}

function Read-Config {
    $cfg = New-DefaultConfig
    if (Test-Path $ConfigPath) {
        try {
            $saved = Get-Content $ConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
            foreach ($k in @($cfg.Keys)) {
                $v = $saved.$k
                if ($null -ne $v -and "$v".Trim() -ne '') { $cfg[$k] = $v }
            }
        } catch { Write-Step "config.json 读取失败，将重新填写：$($_.Exception.Message)" }
    }
    $cfg
}

function Save-Config($cfg) {
    try { ($cfg | ConvertTo-Json) | Set-Content -Path $ConfigPath -Encoding UTF8 }
    catch { Write-Step "保存 config.json 失败（可把脚本放进可写入的文件夹）：$($_.Exception.Message)" }
}

function Ask-Credentials($cfg) {
    Write-Host ''
    Write-Host '  首次使用，请填写一次账号（保存在本目录 config.json，明文）。'
    Write-Host '  校区： 1 = 常州大学 (CCZU-CMCC)   2 = 江理工 (CMCC-JLG)'
    $c = Read-Host '  请选择校区 [1/2，默认 1]'
    if ($c.Trim() -eq '2') { $cfg.ssid = 'CMCC-JLG' } else { $cfg.ssid = 'CCZU-CMCC' }
    $cfg.username = (Read-Host '  校园网账号（手机号）').Trim()
    $cfg.password = (Read-Host '  密码 / 验证码').Trim()
    Save-Config $cfg
}

# 只编码 URL 里需要转义的字符；非 ASCII 字符尽力交给 .NET，受限语言模式下会被跳过
function ConvertTo-UrlEncoded([string]$s) {
    $sb = ''
    foreach ($ch in $s.ToCharArray()) {
        $code = [int]$ch
        if ($ch -match '[A-Za-z0-9\-_.~]') { $sb += $ch }
        elseif ($code -lt 128) { $sb += ('%{0:X2}' -f $code) }
        else { try { $sb += [uri]::EscapeDataString([string]$ch) } catch { $sb += '' } }
    }
    $sb
}

# 网关有时不带 charset，Invoke-WebRequest 会按 Latin-1 解码，这里尽量还原中文（失败则原样返回）
function Repair-Text([string]$t) {
    if ($t -notmatch '[\u0080-ÿ]') { return $t }
    try {
        $bytes = [Text.Encoding]::GetEncoding(28591).GetBytes($t)
        $u = [Text.Encoding]::UTF8.GetString($bytes)
        if ($u -notmatch '�') { return $u }
        return [Text.Encoding]::GetEncoding('gb18030').GetString($bytes)
    } catch { return $t }
}

function Get-JsonField([string]$text, [string]$name) {
    if ($text -match ('"' + $name + '"\s*:\s*"([^"]*)"')) { return $Matches[1] }
    if ($text -match ('"' + $name + '"\s*:\s*([^",}\s]+)')) { if ($Matches[1] -ne 'null') { return $Matches[1] } }
    ''
}

# 返回 Success / AlreadyOnline / CredentialError / Failure
function Get-PortalOutcome([string]$result, [string]$code, [string]$msg) {
    if ($result -in @('1', 'ok', 'true')) { return 'Success' }
    if ($code -eq '2' -or $msg -match 'already online|already logged|已经在线|已在线') { return 'AlreadyOnline' }
    if ($code -in @('3', '4') -or $msg -match '密码|口令|账号|用户不存在|验证码|ldap auth error') { return 'CredentialError' }
    'Failure'
}

function Get-WlanInfo {
    # 不依赖中文关键字（不同控制台代码页下中文会乱码）：
    # 第一条「键 : 值」是网卡名称；出现 BSSID 行说明已连上某个 Wi-Fi。
    $info = @{ Name = ''; Ssid = ''; Connected = $false }
    foreach ($line in (netsh wlan show interfaces 2>$null)) {
        if ($line -match '^\s*(AP )?BSSID\s*:') { $info.Connected = $true }
        elseif ($line -match '^\s*SSID\s*:\s*(.+?)\s*$') { $info.Ssid = $Matches[1] }
        elseif (-not $info.Name -and $line -match '^\s+\S.*?\s+:\s+(.+?)\s*$') { $info.Name = $Matches[1] }
    }
    $info
}

function Test-UsableIp([string]$ip) {
    -not ($ip -match '^(0|127)\.' -or $ip -match '^169\.254\.' -or $ip -match '^198\.1[89]\.')
}

function Get-UsableIp([string]$ifName) {
    try {
        foreach ($a in (Get-NetIPAddress -InterfaceAlias $ifName -AddressFamily IPv4 -ErrorAction Stop)) {
            if (Test-UsableIp $a.IPAddress) { return $a.IPAddress }
        }
        return ''
    } catch { }
    # 备用：解析 ipconfig 输出（网络模块加载不了时用）
    $inAdapter = $false
    foreach ($line in (ipconfig 2>$null)) {
        if ($line -match '^\S.*:\s*$') { $inAdapter = $line.Contains($ifName) }
        elseif ($inAdapter -and $line -match 'IPv4.*?:\s*(\d+\.\d+\.\d+\.\d+)') {
            if (Test-UsableIp $Matches[1]) { return $Matches[1] }
        }
    }
    ''
}

function Connect-Wifi($cfg) {
    $w = Get-WlanInfo
    if (-not $w.Name) { throw '没有找到无线网卡，请确认电脑的 Wi-Fi 已打开。' }
    if ($w.Connected -and $w.Ssid -eq $cfg.ssid) { Write-Step "已连上 $($cfg.ssid)"; return $w }

    Write-Step "正在连接 $($cfg.ssid) ..."
    $r = netsh wlan connect name="$($cfg.ssid)" ssid="$($cfg.ssid)" interface="$($w.Name)" 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) {
        throw "无法连接 $($cfg.ssid)：$($r.Trim())`n  如果之前从没连过，请先在系统 Wi-Fi 列表里手动连一次（勾选自动连接），再运行本脚本。"
    }
    for ($i = 0; $i -lt 20; $i++) {
        Start-Sleep -Milliseconds 500
        $w = Get-WlanInfo
        if ($w.Connected -and $w.Ssid -eq $cfg.ssid) { return $w }
    }
    throw "等待 $($cfg.ssid) 连接超时。请确认信号正常、附近有该 Wi-Fi。"
}

function Wait-LocalIp($ifName) {
    for ($i = 0; $i -lt 30; $i++) {
        $ip = Get-UsableIp $ifName
        if ($ip) { return $ip }
        Start-Sleep -Milliseconds 500
    }
    ''
}

function Send-PortalLogin($cfg, [string]$ip) {
    $user = "$($cfg.username)".Trim(); $pass = "$($cfg.password)".Trim()
    $referer = "http://$($cfg.portalHost):$($cfg.portalPagePort)/a79.htm?wlanacname=$(ConvertTo-UrlEncoded $cfg.defaultAcName)&ssid=$(ConvertTo-UrlEncoded $cfg.ssid)"
    $lastMsg = '校园网认证失败'

    foreach ($acc in @(",b,$user", ",a,$user", $user)) {
        $now = [int64](Get-Date -UFormat %s) * 1000
        $pairs = [ordered]@{
            c = 'Portal'; a = 'login'; callback = "dr$($now + (Get-Random -Minimum 500 -Maximum 10500))"
            login_method = '1'; user_account = $acc; user_password = $pass
            wlan_user_ip = $ip; wlan_user_ipv6 = ''; wlan_user_mac = '000000000000'
            wlan_ac_ip = ''; wlan_ac_name = $cfg.defaultAcName
            jsVersion = '3.0'; v = "$now"; _ = "$now"
        }
        $query = (@($pairs.Keys | ForEach-Object { "$_=$(ConvertTo-UrlEncoded ([string]$pairs[$_]))" })) -join '&'
        $url = "http://$($cfg.portalHost):$($cfg.portalApiPort)/eportal/?$query"

        try {
            $resp = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 5 -Headers @{ Referer = $referer; 'User-Agent' = 'Mozilla/5.0' }
        } catch {
            return @{ Outcome = 'Failure'; Message = "认证网关 $($cfg.portalHost):$($cfg.portalApiPort) 暂不可达：$($_.Exception.Message)" }
        }

        $text = Repair-Text ([string]$resp.Content)
        $result = Get-JsonField $text 'result'
        $code = Get-JsonField $text 'ret_code'
        $msg = Get-JsonField $text 'msg'
        if (-not $msg) { $msg = Get-JsonField $text 'ret_msg' }
        if (-not $result -and -not $code -and -not $msg) { $lastMsg = '网关返回格式无法识别'; continue }

        $outcome = Get-PortalOutcome $result $code $msg
        if ($outcome -ne 'Failure') { return @{ Outcome = $outcome; Message = $msg } }
        $lastMsg = if ($msg) { $msg } else { "认证失败（错误码 $code）" }
    }
    @{ Outcome = 'Failure'; Message = $lastMsg }
}

# ---------------- 网页界面模式 ----------------
$KnownSsids = @('CCZU-CMCC', 'CMCC-JLG')

function Select-Ssid($cfg) {
    $w = Get-WlanInfo
    if ($w.Connected -and $KnownSsids -contains $w.Ssid) { return $w.Ssid }
    if (Test-Path $ConfigPath) { return $cfg.ssid }   # 用户在 config.json 里指定过就按它的
    $visible = @(netsh wlan show networks 2>$null | ForEach-Object { if ($_ -match '^\s*SSID\s+\d+\s*:\s*(.+?)\s*$') { $Matches[1] } })
    foreach ($k in $KnownSsids) { if ($visible -contains $k) { return $k } }
    $cfg.ssid
}

function Get-WorkDir {
    foreach ($base in @($env:ProgramData, $env:TEMP)) {
        if (-not $base) { continue }
        $d = Join-Path $base 'cczu-wifi-connect'
        try { if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }; return $d } catch { }
    }
    ''
}

function Write-Status([string]$dir, $cfg, [string]$stage, [string]$msg, [string]$ssid, [string]$ip) {
    $o = [ordered]@{ stage = $stage; msg = $msg; ssid = $ssid; ip = $ip; host = $cfg.portalHost; port = [int]$cfg.portalApiPort; ac = $cfg.defaultAcName }
    try { "window.__cczu($($o | ConvertTo-Json -Compress));" | Set-Content -Path (Join-Path $dir 'status.js') -Encoding UTF8 } catch { }
}

function Invoke-Gui {
    $page = Join-Path $PSScriptRoot 'CCZU-WiFi-Connect.html'
    $dir = Get-WorkDir
    if (-not (Test-Path $page) -or -not $dir) { return $false }

    $cfg = Read-Config
    try {
        Copy-Item $page (Join-Path $dir 'index.html') -Force
        Write-Status $dir $cfg 'wifi' '正在检测校园 Wi-Fi…' '' ''
        $url = 'file:///' + ((Join-Path $dir 'index.html') -replace '\\', '/' -replace ' ', '%20')
        Start-Process $url
    } catch { return $false }

    try {
        $cfg.ssid = Select-Ssid $cfg
        Write-Status $dir $cfg 'wifi' "正在连接 $($cfg.ssid)…" $cfg.ssid ''
        $w = Connect-Wifi $cfg
        Write-Status $dir $cfg 'ip' '' $cfg.ssid ''
        $ip = Wait-LocalIp $w.Name
        if (-not $ip) { throw '已连上 Wi-Fi，但长时间没有分到 IPv4 地址，请稍后重试。' }
        Write-Status $dir $cfg 'ready' '' $cfg.ssid $ip
    } catch {
        Write-Status $dir $cfg 'error' $_.Exception.Message $cfg.ssid ''
    }
    $true
}

function Invoke-Main {
    Write-Host ''
    Write-Host '  校园网一键联网（脚本版）' -ForegroundColor Cyan
    Write-Host ''

    $cfg = Read-Config
    if (-not "$($cfg.username)".Trim() -or -not "$($cfg.password)".Trim()) { Ask-Credentials $cfg }

    try {
        $w = Connect-Wifi $cfg
        Write-Step '正在获取本机 IP ...'
        $ip = Wait-LocalIp $w.Name
        if (-not $ip) { throw '已连上 Wi-Fi，但长时间没有分到 IPv4 地址，请稍后重试。' }
        Write-Step "本机 IP $ip，正在向 $($cfg.portalHost) 提交认证 ..."

        $res = Send-PortalLogin $cfg $ip
        switch ($res.Outcome) {
            'Success'         { Write-Ok '校园网已连接'; $ok = $true }
            'AlreadyOnline'   { Write-Ok '校园网已在线，无需重复认证'; $ok = $true }
            'CredentialError' {
                Write-Fail "账号或密码（验证码）错误：$($res.Message)"
                Write-Step '删除本目录的 config.json 后重新运行，可重新填写账号。'
                $ok = $false
            }
            default           { Write-Fail $res.Message; $ok = $false }
        }
    } catch {
        Write-Fail $_.Exception.Message
        $ok = $false
    }

    if ($ok) {
        $secs = [int]$cfg.autoCloseSeconds
        if ($secs -gt 0) { Write-Host ''; Write-Step "$secs 秒后自动关闭 ..."; Start-Sleep -Seconds $secs }
        exit 0
    }
    exit 1
}

if (-not $LibOnly) {
    if (-not $Console -and (Invoke-Gui)) { exit 0 }
    Invoke-Main
}
