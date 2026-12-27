# T8 卸载脚本（需高完整性级别运行）
$ErrorActionPreference = 'Continue'
$ev = 'D:\Desktop\ModbusTest\docs\archive\acceptance\g12-v1.1.10'
$p = Start-Process -FilePath 'C:\Program Files\ModbusTool\unins000.exe' `
    -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/LOG=$ev\T8-uninstall.log" -PassThru
$p.WaitForExit()
"UninsExitCode=$($p.ExitCode)" | Set-Content "$ev\T8-uninstall-exit.txt"
# 等待 Inno 卸载副本完成（注册表键消失为准，最多 90s）
$key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6D1B7F3E-3A5C-4C0E-9C2B-8F1D2A7E4B10}_is1'
$gone = $false
for ($i = 0; $i -lt 45; $i++) {
    Start-Sleep 2
    if (-not (Test-Path $key)) { $gone = $true; break }
}
"UninstallKeyRemoved=$gone" | Add-Content "$ev\T8-uninstall-exit.txt"