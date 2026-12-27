# T8 升级安装脚本（需高完整性级别运行）
$ErrorActionPreference = 'Continue'
$ev = 'D:\Desktop\ModbusTest\docs\archive\acceptance\g12-v1.1.10'
taskkill /F /IM ModbusTool-v1.1.10-Setup-net8.tmp /T 2>$null
taskkill /F /IM ModbusTool-v1.1.10-Setup-net8.exe /T 2>$null
Start-Sleep 2
$p = Start-Process -FilePath 'D:\Desktop\ModbusTest\publish\Setup\ModbusTool-v1.1.10-Setup-net8.exe' `
    -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/LOG=$ev\T8-install.log" -PassThru -Wait
"SetupExitCode=$($p.ExitCode)" | Set-Content "$ev\T8-install-exit.txt"