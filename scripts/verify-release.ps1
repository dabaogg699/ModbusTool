# © 2026 工控菜鸡刘 · ModbusTool · MIT License
<#
.SYNOPSIS
    发布产物一键校验：重算哈希、比对 SHA256SUMS.txt / update-manifest.json / RELEASE-COPY.txt / Source.zip。

.DESCRIPTION
    发版前在 publish/ 上执行，替代人工逐项核对：
    1. 必需产物齐全（Setup×2、Portable net8/net6 × fd/sc、Source.zip、update-manifest.json、SHA256SUMS.txt、RELEASE-COPY.txt）。
    2. 目录中不存在非当前版本的历史产物或临时文件。
    3. SHA256SUMS.txt 中每条哈希重算一致，且与实际产物一一对应（无遗漏、无多余）。
    4. update-manifest.json 版本、通道、URL、SHA256、大小与本地产物一致。
    5. RELEASE-COPY.txt 覆盖全部交付物且版本号一致。
    6. Source.zip 不含 .workbuddy/.box-agent/publish/bin/obj/docs/archive 等本地或构建内容，且内含当前版本发布记录。

.PARAMETER PublishDirectory
    发布输出目录，默认仓库根目录下的 publish/。

.PARAMETER Version
    期望版本；留空时读取 version.json 的 current。
#>
param(
    [string]$PublishDirectory = "",
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($PublishDirectory)) {
    $PublishDirectory = Join-Path $root "publish"
}

if (-not (Test-Path -LiteralPath $PublishDirectory)) {
    Write-Host "发布目录不存在：$PublishDirectory" -ForegroundColor Red
    exit 1
}

$publish = (Resolve-Path -LiteralPath $PublishDirectory).Path
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = (Get-Content -LiteralPath (Join-Path $root "version.json") -Raw -Encoding UTF8 | ConvertFrom-Json).current
}

$script:errors = New-Object System.Collections.Generic.List[string]
$script:checks = 0
function Add-Failure([string]$message) {
    $script:errors.Add($message) | Out-Null
}
function Assert-True([bool]$condition, [string]$message) {
    $script:checks++
    if (-not $condition) {
        Add-Failure $message
    }
}
function Get-Sha256([string]$path) {
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Get-RelativePath([string]$fullPath) {
    return $fullPath.Substring($publish.Length).TrimStart('\').Replace('\', '/')
}

Write-Host "校验发布目录：$publish"
Write-Host "期望版本：$Version"

# 1. 必需产物
$setupNet8 = Join-Path $publish "Setup\ModbusTool-v$Version-Setup-net8.exe"
$setupNet6 = Join-Path $publish "Setup\ModbusTool-v$Version-Setup-net6.exe"
Assert-True (Test-Path -LiteralPath $setupNet8) "缺少安装包：Setup/ModbusTool-v$Version-Setup-net8.exe"
Assert-True (Test-Path -LiteralPath $setupNet6) "缺少安装包：Setup/ModbusTool-v$Version-Setup-net6.exe"

$portableFiles = @{}
foreach ($variant in @("net8", "net6")) {
    foreach ($mode in @("fd", "sc")) {
        $base = Join-Path $publish "Portable\ModbusTool-v$Version-Portable-$variant-$mode"
        $found = @("$base.zip", "$base.7z") | Where-Object { Test-Path -LiteralPath $_ }
        Assert-True ($found.Count -ge 1) "缺少免安装包：Portable/ModbusTool-v$Version-Portable-$variant-$mode.zip（或 .7z）"
        if ($found.Count -ge 1) {
            $portableFiles["$variant-$mode"] = $found[0]
        }
    }
}

$sourceZip = Join-Path $publish "ModbusTool-v$Version-Source.zip"
$manifestPath = Join-Path $publish "update-manifest.json"
$hashPath = Join-Path $publish "SHA256SUMS.txt"
$releaseCopyPath = Join-Path $publish "RELEASE-COPY.txt"
Assert-True (Test-Path -LiteralPath $sourceZip) "缺少源码包：ModbusTool-v$Version-Source.zip"
Assert-True (Test-Path -LiteralPath $manifestPath) "缺少更新清单：update-manifest.json"
Assert-True (Test-Path -LiteralPath $hashPath) "缺少校验文件：SHA256SUMS.txt"
Assert-True (Test-Path -LiteralPath $releaseCopyPath) "缺少 Release 文案：RELEASE-COPY.txt"

# 2. 版本一致性：禁止历史产物与临时文件混入
$allowedRootFiles = @(
    "SHA256SUMS.txt", "RELEASE-COPY.txt", "update-manifest.json", "ModbusTool-v$Version-Source.zip"
)
Get-ChildItem -LiteralPath $publish -File | ForEach-Object {
    Assert-True ($allowedRootFiles -contains $_.Name) "发布根目录存在非预期文件：$($_.Name)"
}
Get-ChildItem -LiteralPath $publish -Recurse -File | ForEach-Object {
    $relative = Get-RelativePath $_.FullName
    Assert-True ($_.Name -notmatch '\.tmp$') "发布目录存在临时文件：$relative"
    Assert-True ($_.Name -notmatch '\.corrupt-') "发布目录存在损坏备份文件：$relative"
    if ($_.Name -match '^ModbusTool-v') {
        Assert-True ($_.Name.Contains("-v$Version-")) "存在非当前版本产物：$relative"
    }
}
Get-ChildItem -LiteralPath $publish -Directory | ForEach-Object {
    Assert-True (@("Setup", "Portable") -contains $_.Name) "发布根目录存在非预期目录：$($_.Name)"
}

# 3. SHA256SUMS.txt：重算哈希并核对清单完整性
$actualArtifacts = @()
$actualArtifacts += @(Get-ChildItem -LiteralPath (Join-Path $publish "Setup") -File -ErrorAction SilentlyContinue | ForEach-Object { Get-RelativePath $_.FullName })
$actualArtifacts += @(Get-ChildItem -LiteralPath (Join-Path $publish "Portable") -File -ErrorAction SilentlyContinue | ForEach-Object { Get-RelativePath $_.FullName })
if (Test-Path -LiteralPath $sourceZip) { $actualArtifacts += "ModbusTool-v$Version-Source.zip" }
if (Test-Path -LiteralPath $manifestPath) { $actualArtifacts += "update-manifest.json" }

$listed = @{}
if (Test-Path -LiteralPath $hashPath) {
    foreach ($line in (Get-Content -LiteralPath $hashPath -Encoding UTF8)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^([0-9a-fA-F]{64})\s+(.+)$') {
            Add-Failure "SHA256SUMS.txt 行格式无效：$line"
            continue
        }
        $expectedHash = $Matches[1].ToLowerInvariant()
        $relative = $Matches[2].Trim().Replace('\', '/')
        $listed[$relative] = $expectedHash
        $filePath = Join-Path $publish ($relative.Replace('/', '\'))
        if (-not (Test-Path -LiteralPath $filePath)) {
            Add-Failure "SHA256SUMS.txt 列出的文件不存在：$relative"
            continue
        }
        $actualHash = Get-Sha256 $filePath
        Assert-True ($actualHash -eq $expectedHash) "SHA256 不一致：$relative（清单 $expectedHash，实际 $actualHash）"
    }
}

foreach ($relative in ($actualArtifacts | Sort-Object -Unique)) {
    Assert-True ($listed.ContainsKey($relative)) "SHA256SUMS.txt 未登记产物：$relative"
}
foreach ($relative in ($listed.Keys | Sort-Object)) {
    Assert-True ($actualArtifacts -contains $relative) "SHA256SUMS.txt 登记了不存在的交付物：$relative"
}

# 4. update-manifest.json：版本、通道、URL、哈希与大小
if (Test-Path -LiteralPath $manifestPath) {
    try {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        Assert-True ($manifest.schemaVersion -eq 1) "update-manifest.json schemaVersion 必须为 1"
        Assert-True ($manifest.version -eq $Version) "update-manifest.json 版本为 $($manifest.version)，期望 $Version"
        $packageNames = @($manifest.packages.PSObject.Properties | ForEach-Object { $_.Name })
        Assert-True ($packageNames -contains "win-x64") "update-manifest.json 缺少 win-x64 通道"
        Assert-True ($packageNames -contains "win-x64-net6") "update-manifest.json 缺少 win-x64-net6 通道"
        $downloadPrefix = "https://github.com/dabaogg699/ModbusTool/releases/download/v$Version/"
        foreach ($property in $manifest.packages.PSObject.Properties) {
            $channel = $property.Name
            $package = $property.Value
            Assert-True ([string]$package.url -like "$downloadPrefix*") "清单 $channel 下载地址不是 v$Version Release 资产：$($package.url)"
            $fileName = Split-Path -Leaf ([string]$package.url)
            $localPath = Get-ChildItem -LiteralPath $publish -Recurse -File -Filter $fileName -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($null -eq $localPath) {
                Add-Failure "清单 $channel 指向的产物不存在：$fileName"
                continue
            }
            Assert-True ((Get-Sha256 $localPath.FullName) -eq ([string]$package.sha256).ToLowerInvariant()) "清单 $channel SHA256 与产物不一致：$fileName"
            Assert-True ($localPath.Length -eq [long]$package.size) "清单 $channel 大小与产物不一致：$fileName（清单 $($package.size)，实际 $($localPath.Length)）"
        }
    }
    catch {
        Add-Failure "update-manifest.json 解析失败：$($_.Exception.Message)"
    }
}

# 5. RELEASE-COPY.txt：交付物覆盖与版本一致
if (Test-Path -LiteralPath $releaseCopyPath) {
    $releaseText = Get-Content -LiteralPath $releaseCopyPath -Raw -Encoding UTF8
    $requiredNames = @()
    if (Test-Path -LiteralPath $setupNet8) { $requiredNames += "ModbusTool-v$Version-Setup-net8.exe" }
    if (Test-Path -LiteralPath $setupNet6) { $requiredNames += "ModbusTool-v$Version-Setup-net6.exe" }
    if (Test-Path -LiteralPath $sourceZip) { $requiredNames += "ModbusTool-v$Version-Source.zip" }
    foreach ($name in ($requiredNames | Sort-Object -Unique)) {
        Assert-True ($releaseText.Contains($name)) "RELEASE-COPY.txt 未列出交付物：$name"
    }
    # 免安装包同时产出 .zip 与 .7z 时，Release 文案按检测到的 7-Zip 只推荐其中一种扩展名。
    foreach ($variant in @("net8", "net6")) {
        foreach ($mode in @("fd", "sc")) {
            $base = "ModbusTool-v$Version-Portable-$variant-$mode"
            $listedAny = $releaseText.Contains("$base.7z") -or $releaseText.Contains("$base.zip")
            Assert-True $listedAny "RELEASE-COPY.txt 未列出免安装包：Portable/$base.zip（或 .7z）"
        }
    }
    Assert-True ($releaseText.Contains("SHA256SUMS.txt")) "RELEASE-COPY.txt 未提示校验文件 SHA256SUMS.txt"
    foreach ($match in [regex]::Matches($releaseText, 'ModbusTool-v([0-9][0-9A-Za-z.\-]*?)-(Setup|Portable|Source)')) {
        Assert-True ($match.Groups[1].Value -eq $Version) "RELEASE-COPY.txt 含有非当前版本文本：$($match.Value)"
    }
}

# 6. Source.zip：禁止本地/构建内容混入，校验内置版本记录
if (Test-Path -LiteralPath $sourceZip) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = $null
    try {
        $archive = [System.IO.Compression.ZipFile]::OpenRead($sourceZip)
        $entryNames = @($archive.Entries | ForEach-Object { $_.FullName.Replace('\', '/') })
        $forbidden = @(
            '(^|/)\.workbuddy/', '(^|/)\.box-agent', '(^|/)\.box-agent-scratch/', '(^|/)\.trae/', '(^|/)\.vs/',
            '(^|/)\.screenshots/', '(^|/)publish/', '(^|/)bin/', '(^|/)obj/', '^docs/archive/', '(^|/)TestResults/'
        )
        foreach ($entryName in $entryNames) {
            foreach ($pattern in $forbidden) {
                Assert-True ($entryName -notmatch $pattern) "Source.zip 混入禁止内容：$entryName"
            }
        }
        foreach ($requiredEntry in @("version.json", "README.md", "CHANGELOG.md")) {
            Assert-True ($entryNames -contains $requiredEntry) "Source.zip 缺少根文件：$requiredEntry"
        }
        Assert-True (@($entryNames | Where-Object { $_ -like "src/*" }).Count -gt 0) "Source.zip 缺少 src/ 源码"
        Assert-True (@($entryNames | Where-Object { $_ -like "tests/*" }).Count -gt 0) "Source.zip 缺少 tests/ 测试"

        $versionEntry = $archive.Entries | Where-Object { $_.FullName.Replace('\', '/') -eq "version.json" } | Select-Object -First 1
        if ($null -ne $versionEntry) {
            $reader = New-Object System.IO.StreamReader($versionEntry.Open(), [System.Text.Encoding]::UTF8)
            try {
                $zipVersion = $reader.ReadToEnd() | ConvertFrom-Json
            }
            finally {
                $reader.Dispose()
            }
            Assert-True ($zipVersion.current -eq $Version) "Source.zip 内 version.json current 为 $($zipVersion.current)，期望 $Version"
            $releasedVersions = @($zipVersion.released | ForEach-Object { $_.version })
            Assert-True ($releasedVersions -contains $Version) "Source.zip 内 version.json 未登记 released $Version"
        }
    }
    catch {
        Add-Failure "Source.zip 校验失败：$($_.Exception.Message)"
    }
    finally {
        if ($null -ne $archive) { $archive.Dispose() }
    }
}

Write-Host ""
Write-Host "检查项：$script:checks，失败：$($script:errors.Count)"
if ($script:errors.Count -gt 0) {
    foreach ($errorItem in $script:errors) {
        Write-Host "  [FAIL] $errorItem" -ForegroundColor Red
    }
    Write-Host "发布产物校验未通过。" -ForegroundColor Red
    exit 1
}

Write-Host "发布产物校验通过：版本 $Version，共 $($actualArtifacts.Count) 个交付物。" -ForegroundColor Green
exit 0
