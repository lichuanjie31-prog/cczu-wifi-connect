# 用新版本信息重写 README.md 中 <!-- release:start --> 与 <!-- release:end --> 之间的内容。
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$NotesFile,
    [Parameter(Mandatory)][string]$Repo
)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object Text.UTF8Encoding($false)
$readme = Join-Path (Split-Path $PSScriptRoot -Parent) 'README.md'
$text = [IO.File]::ReadAllText($readme, $utf8)

$date  = Get-Date -Format 'yyyy-MM-dd'
$notes = ([IO.File]::ReadAllText((Resolve-Path $NotesFile), $utf8)).Trim()
$dl    = "https://github.com/$Repo/releases/latest/download/CCZU-WiFi-Connect.exe"
$zip   = "https://github.com/$Repo/releases/latest/download/CCZU-WiFi-Connect-Scripts.zip"
$block = @"
<!-- release:start -->
## v$Version 更新（$date）

$notes

**下载：** [CCZU-WiFi-Connect.exe]($dl)　|　[脚本版（被智能应用控制拦截时用）]($zip)　|　[历史版本](https://github.com/$Repo/releases)
<!-- release:end -->
"@

$pattern = '(?s)<!-- release:start -->.*?<!-- release:end -->'
if ($text -notmatch $pattern) { throw 'README.md 中没有 release 标记' }
$new = [regex]::Replace($text, $pattern, { param($m) $block })
if ($new -ne $text) { [IO.File]::WriteAllText($readme, $new, $utf8) }
Write-Host "README 已更新到 v$Version"
