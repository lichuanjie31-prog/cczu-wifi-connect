# 把新版本信息插入飞书文档顶部（最新版本在最上面）。
# 需要环境变量：FEISHU_APP_ID / FEISHU_APP_SECRET / FEISHU_DOC_ID
# 飞书应用需开通「查看、评论、编辑和管理云空间所有文件 / docx 编辑」权限，
# 并在目标文档的「分享/协作者」里把该应用添加为可编辑。
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$NotesFile,
    [Parameter(Mandatory)][string]$DownloadUrl,
    [Parameter(Mandatory)][string]$ReleaseUrl
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

if (-not ($env:FEISHU_APP_ID -and $env:FEISHU_APP_SECRET -and $env:FEISHU_DOC_ID)) {
    Write-Warning '未配置 FEISHU_APP_ID / FEISHU_APP_SECRET / FEISHU_DOC_ID，跳过飞书同步。'
    exit 0
}

$base = 'https://open.feishu.cn/open-apis'

function Invoke-Feishu($Method, $Uri, $Body, $Token) {
    $headers = @{}
    if ($Token) { $headers['Authorization'] = "Bearer $Token" }
    $json = $Body | ConvertTo-Json -Depth 20 -Compress
    $resp = Invoke-RestMethod -Method $Method -Uri $Uri -Headers $headers `
        -ContentType 'application/json; charset=utf-8' `
        -Body ([Text.Encoding]::UTF8.GetBytes($json))
    if ($resp.code -ne 0) { throw "飞书接口失败 [$($resp.code)]: $($resp.msg)" }
    return $resp
}

function Text-Run($content, $link) {
    $run = @{ content = $content }
    if ($link) { $run['text_element_style'] = @{ link = @{ url = [Uri]::EscapeDataString($link) } } }
    return @{ text_run = $run }
}

$auth = Invoke-Feishu Post "$base/auth/v3/tenant_access_token/internal" @{
    app_id = $env:FEISHU_APP_ID; app_secret = $env:FEISHU_APP_SECRET
}
$token = $auth.tenant_access_token

$date = Get-Date -Format 'yyyy-MM-dd'
$children = @()
# block_type: 4=二级标题 2=正文 12=无序列表
$children += @{ block_type = 4; heading2 = @{ elements = @(Text-Run "v$Version（$date）" $null) } }
$children += @{ block_type = 2; text = @{ elements = @(
    (Text-Run '下载：' $null), (Text-Run 'CCZU-WiFi-Connect.exe' $DownloadUrl),
    (Text-Run '　|　' $null), (Text-Run 'Release 页面' $ReleaseUrl)) } }
$notes = Get-Content $NotesFile -Encoding UTF8 | Where-Object { $_.Trim() }
foreach ($n in $notes) {
    $children += @{ block_type = 12; bullet = @{ elements = @(Text-Run ($n -replace '^- ', '') $null) } }
}

$doc = $env:FEISHU_DOC_ID
# 文档根块 id 与文档 id 相同；index=0 表示插到最前面
Invoke-Feishu Post "$base/docx/v1/documents/$doc/blocks/$doc/children" @{
    children = $children; index = 0
} $token | Out-Null
Write-Host "已同步 v$Version 到飞书文档 $doc"
