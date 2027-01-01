# © 2026 工控菜鸡刘 · ModbusTool · MIT License
<#
.SYNOPSIS
    发布产物一键校验：重算哈希、比对清单、核对产物与 git HEAD 一致性。

.DESCRIPTION
    发版前在 publish/ 上执行，替代人工逐项核对：
    1. 必需产物齐全（Setup×2、Portable net8/net6 × fd/sc、Source.zip、update-manifest.json、SHA256SUMS.txt、RELEASE-COPY.txt、UPLOAD-ASSETS.txt）。
    2. 目录中不存在非当前版本的历史产物或临时文件。
    3. SHA256SUMS.txt 使用扁平文件名（禁止目录分隔符），每条哈希重算一致，且与实际产物一一对应（无遗漏、无多余）。
    4. update-manifest.json 版本、通道、URL、SHA256、大小与本地产物一致。
    5. RELEASE-COPY.txt 为公开稿并覆盖全部交付物且版本号一致；UPLOAD-ASSETS.txt 覆盖全部扁平上传资产。
    6. Source.zip 不含本地/构建/历史归档内容，且与 git archive HEAD 的共有文件子集（排除 docs/archive）清单与哈希一致；预登记发布提交的 version.json 字节一致。
    7. 仓库工作区干净、version.json.released 已登记当前版本。
    8. Setup 与 Portable 内主程序的 ProductVersion 提交号等于 git HEAD。

    兼容 Windows PowerShell 5.1 与 PowerShell 7+（文件须保持 UTF-8 with BOM）。

.PARAMETER PublishDirectory
    发布输出目录，默认仓库根目录下的 publish/。

.PARAMETER Version
    期望版本；留空时读取 version.json 的 current。

.PARAMETER SkipGitChecks
    跳过 git 相关检查（工作区干净、released 预登记、ProductVersion 提交号、Source.zip 与 HEAD 一致）；
    仅用于无 git 环境或本地演练。正式发布不得跳过。
#>
param(
    [string]$PublishDirectory = "",
    [string]$Version = "",
    [switch]$SkipGitChecks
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
function Get-StreamSha256($stream) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash($stream)
        return ([BitConverter]::ToString($bytes)).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
}
function Get-RelativePath([string]$fullPath) {
    return $fullPath.Substring($publish.Length).TrimStart('\').Replace('\', '/')
}
function Get-ExpectedHeadFiles {
    $files = @()
    $output = & git -C $root -c core.quotepath=false ls-files 2>$null
    if ($LASTEXITCODE -ne 0) {
        return $null
    }
    foreach ($line in @($output)) {
        $path = $line.ToString().Trim()
        if ([string]::IsNullOrWhiteSpace($path)) { continue }
        if ($path -like "docs/archive/*") { continue }
        $files += $path.Replace('\', '/')
    }
    return $files
}
function Get-PortableProductVersions([string]$archivePath) {
    $results = @()
    $tempDir = Join-Path ([IO.Path]::GetTempPath()) ("mbverify-" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force -Path $tempDir | Out-Null
    try {
        if ($archivePath -match '\.zip$') {
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $archive = [System.IO.Compression.ZipFile]::OpenRead($archivePath)
            try {
                foreach ($entry in $archive.Entries) {
                    if ($entry.Name -ieq "ModbusMaster.exe" -or $entry.Name -ieq "ModbusSlave.exe") {
                        $target = Join-Path $tempDir $entry.Name
                        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)
                        $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($target)
                        $results += [pscustomobject]@{ Name = $entry.Name; ProductVersion = $info.ProductVersion }
                    }
                }
            }
            finally {
                $archive.Dispose()
            }
            return $results
        }

        if ($archivePath -match '\.7z$') {
            $sevenZip = $null
            foreach ($candidate in @(
                (Join-Path $env:ProgramFiles "7-Zip\7z.exe"),
                (Join-Path ${env:ProgramFiles(x86)} "7-Zip\7z.exe")
            )) {
                if ($candidate -and (Test-Path -LiteralPath $candidate)) {
                    $sevenZip = $candidate
                    break
                }
            }
            if ($null -eq $sevenZip) {
                Add-Failure "校验 .7z 需要 7-Zip（未找到 7z.exe）：$archivePath"
                return $results
            }
            & $sevenZip x -y ("-o" + $tempDir) $archivePath "ModbusMaster.exe" "ModbusSlave.exe" -bso0 -bsp0 | Out-Null
            foreach ($name in @("ModbusMaster.exe", "ModbusSlave.exe")) {
                $target = Join-Path $tempDir $name
                if (Test-Path -LiteralPath $target) {
                    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($target)
                    $results += [pscustomobject]@{ Name = $name; ProductVersion = $info.ProductVersion }
                }
            }
            return $results
        }
    }
    finally {
        if (Test-Path -LiteralPath $tempDir) {
            Remove-Item -LiteralPath $tempDir -Recurse -Force
        }
    }
    return $results
}

Write-Host "校验发布目录：$publish"
Write-Host "期望版本：$Version"

# 0. git 基线（正式发布必须干净且 released 已预登记）
$headSha = ""
if (-not $SkipGitChecks) {
    try {
        $headSha = ((& git -C $root rev-parse HEAD 2>$null) | Select-Object -First 1).ToString().Trim()
    }
    catch {
        $headSha = ""
    }
    Assert-True (-not [string]::IsNullOrWhiteSpace($headSha)) "无法读取 git HEAD（可使用 -SkipGitChecks 跳过）"
    $dirty = @()
    try {
        $dirty = @(& git -C $root status --porcelain 2>$null | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    }
    catch {
        $dirty = @("git status 失败")
    }
    Assert-True ($dirty.Count -eq 0) "git 工作区不干净，存在未提交改动：$($dirty -join '; ')"

    $repoState = Get-Content -LiteralPath (Join-Path $root "version.json") -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ($repoState.current -eq $Version) "仓库 version.json current 为 $($repoState.current)，期望 $Version"
    $repoReleased = @($repoState.released | ForEach-Object { $_.version })
    Assert-True ($repoReleased -contains $Version) "仓库 version.json.released 未登记 $Version（两阶段发布要求先提交 released 记录）"
}

# 1. 必需产物
$setupNet8 = Join-Path $publish "Setup\ModbusTool-v$Version-Setup-net8.exe"
$setupNet6 = Join-Path $publish "Setup\ModbusTool-v$Version-Setup-net6.exe"
Assert-True (Test-Path -LiteralPath $setupNet8) "缺少安装包：Setup/ModbusTool-v$Version-Setup-net8.exe"
Assert-True (Test-Path -LiteralPath $setupNet6) "缺少安装包：Setup/ModbusTool-v$Version-Setup-net6.exe"

$portableFiles = @{}
foreach ($variant in @("net8", "net6")) {
    foreach ($mode in @("fd", "sc")) {
        $base = Join-Path $publish "Portable\ModbusTool-v$Version-Portable-$variant-$mode"
        $found = @(@("$base.zip", "$base.7z") | Where-Object { Test-Path -LiteralPath $_ })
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
$uploadAssetsPath = Join-Path $publish "UPLOAD-ASSETS.txt"
Assert-True (Test-Path -LiteralPath $sourceZip) "缺少源码包：ModbusTool-v$Version-Source.zip"
Assert-True (Test-Path -LiteralPath $manifestPath) "缺少更新清单：update-manifest.json"
Assert-True (Test-Path -LiteralPath $hashPath) "缺少校验文件：SHA256SUMS.txt"
Assert-True (Test-Path -LiteralPath $releaseCopyPath) "缺少 Release 文案：RELEASE-COPY.txt"
Assert-True (Test-Path -LiteralPath $uploadAssetsPath) "缺少内部上传清单：UPLOAD-ASSETS.txt"

# 2. 版本一致性：禁止历史产物与临时文件混入
$allowedRootFiles = @(
    "SHA256SUMS.txt", "RELEASE-COPY.txt", "UPLOAD-ASSETS.txt", "update-manifest.json", "ModbusTool-v$Version-Source.zip"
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

# 3. SHA256SUMS.txt：扁平文件名（与 GitHub Release 资产一致），重算哈希并核对清单完整性
$actualArtifacts = @()
$actualArtifacts += @(Get-ChildItem -LiteralPath (Join-Path $publish "Setup") -File -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })
$actualArtifacts += @(Get-ChildItem -LiteralPath (Join-Path $publish "Portable") -File -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })
if (Test-Path -LiteralPath $sourceZip) { $actualArtifacts += "ModbusTool-v$Version-Source.zip" }
if (Test-Path -LiteralPath $manifestPath) { $actualArtifacts += "update-manifest.json" }

$listed = @{}
if (Test-Path -LiteralPath $hashPath) {
    $rawSumsBytes = [IO.File]::ReadAllBytes($hashPath)
    Assert-True ($rawSumsBytes -notcontains [byte]13) "SHA256SUMS.txt 含 CR 换行（Linux sha256sum -c 会失败），必须使用 LF 换行"
    foreach ($line in (Get-Content -LiteralPath $hashPath -Encoding UTF8)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^([0-9a-fA-F]{64})\s+(.+)$') {
            Add-Failure "SHA256SUMS.txt 行格式无效：$line"
            continue
        }
        $expectedHash = $Matches[1].ToLowerInvariant()
        $fileName = $Matches[2].Trim()
        Assert-True ($fileName -notmatch '[\\/]') "SHA256SUMS.txt 文件名不得含目录分隔符（GitHub Release 资产为扁平文件名）：$fileName"
        if ($fileName -match '[\\/]') { continue }
        if ($listed.ContainsKey($fileName)) {
            Add-Failure "SHA256SUMS.txt 重复登记文件：$fileName"
            continue
        }
        $listed[$fileName] = $expectedHash
        $matchedFiles = @(@(Get-ChildItem -LiteralPath $publish -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq $fileName }))
        if ($matchedFiles.Count -eq 0) {
            Add-Failure "SHA256SUMS.txt 列出的文件不存在：$fileName"
            continue
        }
        Assert-True ($matchedFiles.Count -eq 1) "SHA256SUMS.txt 文件名在发布目录中不唯一（匹配 $($matchedFiles.Count) 个）：$fileName"
        if ($matchedFiles.Count -ne 1) { continue }
        $actualHash = Get-Sha256 $matchedFiles[0].FullName
        Assert-True ($actualHash -eq $expectedHash) "SHA256 不一致：$fileName（清单 $expectedHash，实际 $actualHash）"
    }
}

foreach ($fileName in ($actualArtifacts | Sort-Object -Unique)) {
    Assert-True ($listed.ContainsKey($fileName)) "SHA256SUMS.txt 未登记产物：$fileName"
}
foreach ($fileName in ($listed.Keys | Sort-Object)) {
    Assert-True ($actualArtifacts -contains $fileName) "SHA256SUMS.txt 登记了不存在的交付物：$fileName"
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
        if ($packageNames -contains "win-x64") {
            $fileNameX64 = Split-Path -Leaf ([string]$manifest.packages."win-x64".url)
            Assert-True ($fileNameX64 -match "^ModbusTool-v$([regex]::Escape($Version))-(Setup-net8\.exe|Portable-net8-fd\.zip)$") "win-x64 通道应指向 Setup-net8.exe 或 Portable-net8-fd.zip：$fileNameX64"
        }
        if ($packageNames -contains "win-x64-net6") {
            $fileNameNet6 = Split-Path -Leaf ([string]$manifest.packages."win-x64-net6".url)
            Assert-True ($fileNameNet6 -match "^ModbusTool-v$([regex]::Escape($Version))-(Setup-net6\.exe|Portable-net6-fd\.zip)$") "win-x64-net6 通道应指向 Setup-net6.exe 或 Portable-net6-fd.zip：$fileNameNet6"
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
    foreach ($variant in @("net8", "net6")) {
        foreach ($mode in @("fd", "sc")) {
            $base = "ModbusTool-v$Version-Portable-$variant-$mode"
            $listedAny = $releaseText.Contains("$base.7z") -or $releaseText.Contains("$base.zip")
            Assert-True $listedAny "RELEASE-COPY.txt 未列出免安装包：Portable/$base.zip（或 .7z）"
        }
    }
    Assert-True ($releaseText.Contains("SHA256SUMS.txt")) "RELEASE-COPY.txt 未提示校验文件 SHA256SUMS.txt"
    Assert-True (-not $releaseText.Contains("上传资产清单")) "RELEASE-COPY.txt 为公开 Release Notes，不得包含内部「上传资产清单」段落"
    Assert-True ($releaseText.Contains("扁平文件名")) "RELEASE-COPY.txt 缺少 GitHub Release 扁平文件名说明"
    Assert-True (-not $releaseText.Contains("Setup/ModbusTool")) "RELEASE-COPY.txt 不得使用 Setup/ 目录前缀引用附件"
    Assert-True (-not $releaseText.Contains("Portable/ModbusTool")) "RELEASE-COPY.txt 不得使用 Portable/ 目录前缀引用附件"
    foreach ($match in [regex]::Matches($releaseText, 'ModbusTool-v([0-9][0-9A-Za-z.\-]*?)-(Setup|Portable|Source)')) {
        Assert-True ($match.Groups[1].Value -eq $Version) "RELEASE-COPY.txt 含有非当前版本文本：$($match.Value)"
    }
}

# 5.1 UPLOAD-ASSETS.txt：内部上传清单覆盖全部扁平产物 + SHA256SUMS.txt
if (Test-Path -LiteralPath $uploadAssetsPath) {
    $uploadLines = @(Get-Content -LiteralPath $uploadAssetsPath -Encoding UTF8 | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and -not $_.TrimStart().StartsWith('#') } | ForEach-Object { $_.Trim() })
    foreach ($fileName in ($actualArtifacts | Sort-Object -Unique)) {
        Assert-True ($uploadLines -contains $fileName) "UPLOAD-ASSETS.txt 缺少上传资产：$fileName"
    }
    Assert-True ($uploadLines -contains "SHA256SUMS.txt") "UPLOAD-ASSETS.txt 缺少上传资产：SHA256SUMS.txt"
    foreach ($line in $uploadLines) {
        Assert-True ($line -notmatch '[\\/]') "UPLOAD-ASSETS.txt 不得包含目录前缀：$line"
        Assert-True ($line -ne "RELEASE-COPY.txt" -and $line -ne "UPLOAD-ASSETS.txt") "UPLOAD-ASSETS.txt 不得包含内部文件：$line"
    }
}

# 6. Setup 与 Portable 内主程序 ProductVersion 提交号 == git HEAD
if (-not $SkipGitChecks -and -not [string]::IsNullOrWhiteSpace($headSha)) {
    $expectedProductVersion = "$Version+$headSha"
    foreach ($setupPath in @($setupNet8, $setupNet6)) {
        if (Test-Path -LiteralPath $setupPath) {
            $actualVersion = ([Diagnostics.FileVersionInfo]::GetVersionInfo($setupPath).ProductVersion).Trim()
            Assert-True ($actualVersion -eq $expectedProductVersion) "Setup ProductVersion 与 HEAD 不一致：$(Split-Path -Leaf $setupPath)（实际 $actualVersion，期望 $expectedProductVersion）"
        }
    }
    foreach ($key in ($portableFiles.Keys | Sort-Object)) {
        $portablePath = $portableFiles[$key]
        $versions = @(Get-PortableProductVersions $portablePath)
        Assert-True ($versions.Count -ge 1) "未能从免安装包读取主程序版本：$(Split-Path -Leaf $portablePath)"
        foreach ($item in $versions) {
            Assert-True ($item.ProductVersion.Trim() -eq $expectedProductVersion) "免安装包 $key 内 $($item.Name) ProductVersion 与 HEAD 不一致（实际 $($item.ProductVersion.Trim())，期望 $expectedProductVersion）"
        }
    }
}

# 7. Source.zip：禁止内容、与 git archive HEAD 共有文件子集（排除 docs/archive）清单/哈希一致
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

        if (-not $SkipGitChecks) {
            # 与 git archive HEAD 的原始字节比对（不受工作区 CRLF/LF 转换影响）；排除 Source.zip 按约定不包含的 docs/archive。
            $headZip = Join-Path ([IO.Path]::GetTempPath()) ("mbverify-head-" + [Guid]::NewGuid().ToString("N") + ".zip")
            try {
                & git -C $root archive --format=zip --output=$headZip HEAD 2>$null
                if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $headZip)) {
                    Add-Failure "无法生成 git archive HEAD 用于 Source.zip 一致性比对"
                }
                else {
                    $headArchive = [System.IO.Compression.ZipFile]::OpenRead($headZip)
                    try {
                        $expectedHashes = @{}
                        foreach ($headEntry in $headArchive.Entries) {
                            $relative = $headEntry.FullName.Replace('\', '/')
                            if ($relative -match '/$' -or $relative -like "docs/archive/*") { continue }
                            $stream = $headEntry.Open()
                            try {
                                $expectedHashes[$relative] = Get-StreamSha256 $stream
                            }
                            finally {
                                $stream.Dispose()
                            }
                        }

                        $actualHashes = @{}
                        foreach ($entry in $archive.Entries) {
                            $relative = $entry.FullName.Replace('\', '/')
                            if ($relative -match '/$') { continue }
                            $stream = $entry.Open()
                            try {
                                $actualHashes[$relative] = Get-StreamSha256 $stream
                            }
                            finally {
                                $stream.Dispose()
                            }
                        }

                        $expectedWithoutVersion = @($expectedHashes.Keys | Where-Object { $_ -ne "version.json" } | Sort-Object)
                        $actualWithoutVersion = @($actualHashes.Keys | Where-Object { $_ -ne "version.json" } | Sort-Object)
                        $missing = @($expectedWithoutVersion | Where-Object { $actualWithoutVersion -notcontains $_ })
                        $extra = @($actualWithoutVersion | Where-Object { $expectedWithoutVersion -notcontains $_ })
                        Assert-True ($missing.Count -eq 0) "Source.zip 缺少 HEAD 已跟踪文件 $($missing.Count) 个：$(($missing | Select-Object -First 5) -join ', ')"
                        Assert-True ($extra.Count -eq 0) "Source.zip 含非 HEAD 已跟踪文件 $($extra.Count) 个：$(($extra | Select-Object -First 5) -join ', ')"

                        $hashMismatches = New-Object System.Collections.Generic.List[string]
                        foreach ($relative in $expectedWithoutVersion) {
                            if ($actualWithoutVersion -contains $relative -and $actualHashes[$relative] -ne $expectedHashes[$relative]) {
                                $hashMismatches.Add($relative) | Out-Null
                            }
                        }
                        Assert-True ($hashMismatches.Count -eq 0) "Source.zip 与 HEAD 文件内容不一致 $($hashMismatches.Count) 个：$(($hashMismatches | Select-Object -First 5) -join ', ')"

                        $repoStateForZip = Get-Content -LiteralPath (Join-Path $root "version.json") -Raw -Encoding UTF8 | ConvertFrom-Json
                        $repoHasRelease = @($repoStateForZip.released | Where-Object { $_.version -eq $Version }).Count -gt 0
                        if ($repoHasRelease) {
                            Assert-True ($actualHashes.ContainsKey("version.json") -and $expectedHashes.ContainsKey("version.json") -and $actualHashes["version.json"] -eq $expectedHashes["version.json"]) "Source.zip 内 version.json 与 HEAD 不一致（预登记发布提交应完全一致）"
                        }
                    }
                    finally {
                        $headArchive.Dispose()
                    }
                }
            }
            finally {
                if (Test-Path -LiteralPath $headZip) {
                    Remove-Item -LiteralPath $headZip -Force
                }
            }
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
