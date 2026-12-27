$ev = 'D:\Desktop\ModbusTest\docs\archive\acceptance\g12-v1.1.10'
Remove-Item 'C:\Program Files\ModbusTool' -Recurse -Force -ErrorAction SilentlyContinue
"InstallDirExists=$(Test-Path 'C:\Program Files\ModbusTool')" | Set-Content "$ev\T8-cleanup.txt"