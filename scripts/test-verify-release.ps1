# © 2026 工控菜鸡刘 · ModbusTool · MIT License
<#
.SYNOPSIS
    verify-release.ps1 的变异测试：人为破坏产物副本，断言校验脚本必须失败。

.DESCRIPTION
    复制一份 publish/ 到临时目录，先确认未变异的基线校验通过，再逐项注入故障：
    1. 篡改 SHA256SUMS.txt 中的一个哈希；
    2. 删除一个必需产物；
    3. 篡改 update-manifest.json 版本号；
    4. 移除 update-manifest.json 的 win-x64-net6 通道；
    5. 向 Source.zip 注入禁止路径文件；
    6. 修改 Source.zip 内一个已跟踪文件内容；
    7. 在发布根目录放置非预期文件；
    8. SHA256SUMS.txt 首行路径加 Setup/ 目录前缀（模拟旧版与 GitHub 扁平资产不一致）；
    9. SHA256SUMS.txt 全部行尾改为 CRLF（Linux sha256sum -c 会全部失败）。
    每一项都必须使 verify-release.ps1 返回非零退出码，否则说明该断言是恒真检查。

.PARAMETER PublishDirectory
    待测试的发布目录，默认仓库根目录下的 publish/。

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
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = (Get-Content -LiteralPath (Join-Path $root "version.json") -Raw -Encoding UTF8 | ConvertFrom-Json).current
}
$sourcePublish = (Resolve-Path -LiteralPath $PublishDirectory).Path
$verifyScript = Join-Path $PSScriptRoot "verify-release.ps1"
$psExe = Join-Path $env:WINDIR "System32\WindowsPowerShell\v1.0\powershell.exe"
if (-not (Test-Path -LiteralPath $psExe)) {
    $psExe = (Get-Process -Id $PID).Path
}

Add-Type -AssemblyName System.IO.Compression.FileSystem

function Invoke-Verify([string]$directory) {
    $output = & $psExe -NoProfile -ExecutionPolicy Bypass -File $verifyScript -PublishDirectory $directory -Version $Version 2>&1
    return [pscustomobject]@{
        ExitCode = $LASTEXITCODE
        Output = ($output | Out-String)
    }
}

function Copy-ZipWithMutation([string]$sourceZip, [string]$targetZip, [string]$mutateMode) {
    $source = [System.IO.Compression.ZipFile]::OpenRead($sourceZip)
    try {
        $stream = [System.IO.File]::Open($targetZip, [System.IO.FileMode]::Create)
        try {
            $target = New-Object System.IO.Compression.ZipArchive($stream, [System.IO.Compression.ZipArchiveMode]::Create, $false)
            try {
                foreach ($entry in $source.Entries) {
                    $relative = $entry.FullName.Replace('\', '/')
                    if ($mutateMode -eq "modify" -and $relative -eq "README.md") {
                        continue
                    }
                    $newEntry = $target.CreateEntry($relative)
                    $inStream = $entry.Open()
                    try {
                        $outStream = $newEntry.Open()
                        try {
                            $inStream.CopyTo($outStream)
                        }
                        finally {
                            $outStream.Dispose()
                        }
                    }
                    finally {
                        $inStream.Dispose()
                    }
                }
                if ($mutateMode -eq "add-forbidden") {
                    $evil = $target.CreateEntry("bin/evil.txt")
                    $writer = New-Object System.IO.StreamWriter($evil.Open())
                    try {
                        $writer.Write("forbidden")
                    }
                    finally {
                        $writer.Dispose()
                    }
                }
                if ($mutateMode -eq "modify") {
                    $readme = $target.CreateEntry("README.md")
                    $writer = New-Object System.IO.StreamWriter($readme.Open())
                    try {
                        $writer.Write("tampered README")
                    }
                    finally {
                        $writer.Dispose()
                    }
                }
            }
            finally {
                $target.Dispose()
            }
        }
        finally {
            $stream.Dispose()
        }
    }
    finally {
        $source.Dispose()
    }
}

$work = Join-Path ([IO.Path]::GetTempPath()) ("mbverify-mutation-" + [Guid]::NewGuid().ToString("N"))
$results = New-Object System.Collections.Generic.List[object]
function Add-Result([string]$name, [bool]$passed, [string]$detail) {
    $results.Add([pscustomobject]@{ Name = $name; Passed = $passed; Detail = $detail }) | Out-Null
}

try {
    Write-Host "复制发布目录到临时副本：$work"
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    Copy-Item -Path (Join-Path $sourcePublish "*") -Destination $work -Recurse -Force

    $baseline = Invoke-Verify $work
    Add-Result "基线（未变异）应通过" ($baseline.ExitCode -eq 0) "exit=$($baseline.ExitCode)"
    if ($baseline.ExitCode -ne 0) {
        Write-Host $baseline.Output
        Write-Host "基线校验未通过，停止变异测试。" -ForegroundColor Red
        exit 1
    }

    $sumsPath = Join-Path $work "SHA256SUMS.txt"
    $sumsBackup = [IO.File]::ReadAllText($sumsPath)
    $sumsLines = @($sumsBackup -split "`r?`n" | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    $firstLine = $sumsLines[0]
    $firstHash = $firstLine.Substring(0, 64)
    $flippedHash = if ($firstHash.StartsWith("0")) { "1" + $firstHash.Substring(1) } else { "0" + $firstHash.Substring(1) }
    $mutatedSums = $sumsBackup.Replace($firstLine, ($flippedHash + $firstLine.Substring(64)))
    [IO.File]::WriteAllText($sumsPath, $mutatedSums, (New-Object Text.UTF8Encoding($false)))
    $result = Invoke-Verify $work
    Add-Result "篡改 SHA256SUMS.txt 哈希应失败" ($result.ExitCode -ne 0) "exit=$($result.ExitCode)"
    [IO.File]::WriteAllText($sumsPath, $sumsBackup, (New-Object Text.UTF8Encoding($false)))

    $firstLeafName = Split-Path -Leaf $firstLine.Substring(64).Trim()
    $prefixedSums = $sumsBackup.Replace($firstLine, ("{0}  Setup/{1}" -f $firstHash, $firstLeafName))
    [IO.File]::WriteAllText($sumsPath, $prefixedSums, (New-Object Text.UTF8Encoding($false)))
    $result = Invoke-Verify $work
    Add-Result "SHA256SUMS.txt 路径带 Setup/ 前缀应失败" ($result.ExitCode -ne 0) "exit=$($result.ExitCode)"
    [IO.File]::WriteAllText($sumsPath, $sumsBackup, (New-Object Text.UTF8Encoding($false)))

    $crlfSums = ($sumsBackup -replace "`r?`n", "`r`n")
    [IO.File]::WriteAllText($sumsPath, $crlfSums, (New-Object Text.UTF8Encoding($false)))
    $result = Invoke-Verify $work
    Add-Result "SHA256SUMS.txt 使用 CRLF 换行应失败" ($result.ExitCode -ne 0) "exit=$($result.ExitCode)"
    [IO.File]::WriteAllText($sumsPath, $sumsBackup, (New-Object Text.UTF8Encoding($false)))

    $portableZip = Get-ChildItem -Path (Join-Path $work "Portable") -Filter "*Portable-net8-fd.zip" -File | Select-Object -First 1
    $deletedPath = $portableZip.FullName
    $deletedBackup = $deletedPath + ".mutation-bak"
    Move-Item -LiteralPath $deletedPath -Destination $deletedBackup -Force
    $result = Invoke-Verify $work
    Add-Result "删除必需产物应失败" ($result.ExitCode -ne 0) "exit=$($result.ExitCode)"
    Move-Item -LiteralPath $deletedBackup -Destination $deletedPath -Force

    $manifestPath = Join-Path $work "update-manifest.json"
    $manifestBackup = [IO.File]::ReadAllText($manifestPath)
    $manifest = $manifestBackup | ConvertFrom-Json
    $manifest.version = "9.9.9"
    [IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 8), (New-Object Text.UTF8Encoding($false)))
    $result = Invoke-Verify $work
    Add-Result "篡改 update-manifest.json 版本应失败" ($result.ExitCode -ne 0) "exit=$($result.ExitCode)"

    $manifest = $manifestBackup | ConvertFrom-Json
    $manifest.packages.PSObject.Properties.Remove("win-x64-net6")
    [IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 8), (New-Object Text.UTF8Encoding($false)))
    $result = Invoke-Verify $work
    Add-Result "移除 win-x64-net6 通道应失败" ($result.ExitCode -ne 0) "exit=$($result.ExitCode)"
    [IO.File]::WriteAllText($manifestPath, $manifestBackup, (New-Object Text.UTF8Encoding($false)))

    $sourceZip = Join-Path $work "ModbusTool-v$Version-Source.zip"
    $sourceBackup = $sourceZip + ".mutation-bak"
    Copy-Item -LiteralPath $sourceZip -Destination $sourceBackup -Force

    Copy-ZipWithMutation $sourceBackup $sourceZip "add-forbidden"
    $result = Invoke-Verify $work
    Add-Result "向 Source.zip 注入禁止文件应失败" ($result.ExitCode -ne 0) "exit=$($result.ExitCode)"

    Copy-ZipWithMutation $sourceBackup $sourceZip "modify"
    $result = Invoke-Verify $work
    Add-Result "篡改 Source.zip 内已跟踪文件应失败" ($result.ExitCode -ne 0) "exit=$($result.ExitCode)"
    Copy-Item -LiteralPath $sourceBackup -Destination $sourceZip -Force

    $unexpected = Join-Path $work "old-release.zip"
    [IO.File]::WriteAllText($unexpected, "unexpected")
    $result = Invoke-Verify $work
    Add-Result "发布根目录存在非预期文件应失败" ($result.ExitCode -ne 0) "exit=$($result.ExitCode)"
    Remove-Item -LiteralPath $unexpected -Force
}
finally {
    if (Test-Path -LiteralPath $work) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}

Write-Host ""
Write-Host "变异测试结果："
$failed = 0
foreach ($item in $results) {
    $status = if ($item.Passed) { "PASS" } else { "FAIL" }
    Write-Host ("  [{0}] {1}（{2}）" -f $status, $item.Name, $item.Detail)
    if (-not $item.Passed) { $failed++ }
}
if ($failed -gt 0) {
    Write-Host "变异测试未通过：$failed 项断言未按预期失败。" -ForegroundColor Red
    exit 1
}
Write-Host "变异测试通过：共 $($results.Count) 项结果，基线通过且全部 $($results.Count - 1) 项故障均被校验脚本拦截。" -ForegroundColor Green
exit 0
