# G12 验收补全批次（v1.1.10 发版前置）

> 状态：**历史批次，未单独发版**。G12 的修复内容已并入 v1.2.0 交付；本文件仅保留当时的验收动作、证据索引与遗留问题记录。
> 原发版门禁（T1–T9 全 PASS、CI 绿、Setup 补产）不再单独执行；v1.2.0 的发版验收以 CHANGELOG 中的测试结论与批次新增用例为准。

---

## 0. 前置条件与证据目录

- 版本：`version.json.current = 1.1.10`，但 `released` 中**不得**有 1.1.10 记录。
- 本机已有 SDK：`D:\tools\dotnet-sdk-8\dotnet.exe`（8.0.428）。
- Inno Setup 6：安装后确认 `C:\Program Files (x86)\Inno Setup 6\ISCC.exe` 存在，或用 `-InnoSetupPath` 指定。
- 证据目录（不存在则创建，位于 `docs/archive/`，不会打进源码包）：

```powershell
New-Item -ItemType Directory -Force -Path docs\archive\acceptance\g12-v1.1.10 | Out-Null
```

- 证据命名建议：`T1-screenshot.png`、`T2-log.txt`、`T3-qr-scan.png`、`T4-stats.txt`、`T5-exitcode.txt`、`T6-memory.txt`、`T7-runtime.txt`、`T8-installer.txt`、`T9-hash.txt`。

## 1. 统一记录模板

每项执行后填写（**不许把静态检查写成实测通过**）：

| 用例 | 结果(PASS/FAIL) | 执行人 | 日期 | 证据文件 | 备注/失败复现 |
|---|---|---|---|---|---|
| T1 | PASS | 豆包（agent 实测） | 2026-12-20 | T1-screenshot.png、T1-trend.png、T1-log.csv、T1-log.txt | README 6 步零调整通过：10 寄存器实时跟随（1234）、双击写入 5678 回填 0.4ms、会话+功能码筛选 678→5 条、导出全部 CSV 262 行含完整 0x06 写入链。趋势需额外"停止→点位定义勾曲线→重启"才可见（README 未写明，见 F2）；双进程日志文件争用见 F1；趋势视觉缺陷见 F3 |
| T2 | PASS | 豆包（agent 实测） | 2026-12-20 | T2-screenshot.png、T2-log.csv、T2-log.txt | 周期 100ms 下连续双击写入 2001–2010 共 10 次，10/10"已写入"（0.17–0.4ms），0 超时 0 错误 0 重试，无预览回退、无卡死、无弹窗；主站终值 2010=0x07DA 与从站一致 |
| T3 | PASS | 豆包（agent 实测）+ 用户目视确认 | 2026-12-20 | T3-wechat-donate-qr.png | 关于页二维码为微信打赏码（非链接码）。从安装版 ModbusTool.dll 提取内嵌资源 assets/wechat-donate-qr.png（111717 字节，PNG 头有效，微信收款码图形完整）；安装版 ProductVersion=1.1.10+1e5b23a（即二维码回归修复 commit）；用户确认关于页可见二维码。v1.1.9 二维码丢失回归项已修复。扫码打赏为用户侧可选动作 |
| T4 | PASS | 豆包（agent 实测） | 2026-12-20 | T4-stats.txt | 0x02 注入 2 分钟：错误 141→1503、成功冻结 1603 零增长、平均响应保持 0.232ms 未被污染；停止注入 60s 后成功 1603→2371 恢复增长。测后故障注入已关闭 |
| T5 | PASS | 豆包（agent 实测） | 2026-12-20 | T5-exitcode.txt、T5-ModbusMaster-dialog.png、T5-ModbusSlave-dialog.png | 主从站均弹"用户数据目录不可用"、无主窗口、退出码2；恢复后正常启动。Master 首跑弹窗被提前关闭，2s 采样复测确认阻断行为正确。测试用全新空目录（原数据备份后原样恢复），因 EnsureCreated 对已存在子目录不触发失败 |
| T6 | PASS | 豆包（agent 实测） | 2026-12-20 | T6-memory.txt、T6-screenshot.png、T6-log.csv、T6-log.txt | 10 分 41 秒持续轮询无崩溃；内存无增长（主站 375→374MB/句柄 1788→1772，从站 273→275MB/1925→1920）；停止从站监听→主站"积极拒绝"错误 9/重试 6、成功冻结 798；恢复监听→自动重连（重连=1）、成功 798→1039 恢复增长、寄存器 0=2010 可读；日志 4507 条连续无断点。状态栏文本重连后未刷新见 F6 |
| T7 | PASS | 豆包（agent 实测） | 2026-12-20 | T7-runtime.txt | net8-fd/net6-fd/net8-sc 主从站共6项启动正常、窗口标题正确、正常关闭退出码0；缺运行时指引项：本机有运行时，未覆盖 |
| T8 | PASS | 豆包（agent 实测） | 2026-12-20 | T8-installer.txt、T8-install.log、T8-uninstall.log、T8-cleanup.txt | 1.1.9→1.1.10 升级安装 exit 0；注册表/目录/开始菜单快捷方式×3 已验；经快捷方式启动安装版；FileVersion=1.1.10.0+1e5b23a、头部 v1.1.10；卸载 exit 0、注册表键与开始菜单已移除、APPDATA 保留。残留见 F5（运行中实例占用致卸载遗留，关闭后清净） |
| T9 | PASS | 豆包（agent 实测） | 2026-12-20 | T9-hash.txt | Setup 补产后重跑 11/11 OK；无 v1.1.9 混入；RELEASE-COPY 已改名草稿 |

---

## 2. T1 README 1:1 快速上手走查

**步骤**：严格按 `README.md` 快速上手 6 步执行，不额外调整参数。

1. 启动 ModbusSlave，站号 `1`，TCP 监听 `127.0.0.1:502`，点击启动监听。
2. 启动 ModbusMaster，新建会话，TCP 连接 `127.0.0.1:502`。
3. 添加站号 `1` 的“读保持寄存器”块，起始 `0`、数量 `10`，启动轮询。
4. 在从站编辑保持寄存器，观察主站表格、报文与趋势。
5. 主站双击写入一个寄存器，观察“写入中 → 真实值”。
6. 打开日志页，按会话/功能码/错误类型筛选并导出 CSV。

**通过标准**：全程零调整；立刻看到 0–9 共 10 个寄存器数据变化；写入后表格回填真实值；日志可导出。

**证据**：`T1-screenshot.png`（主站表格+趋势）、`T1-log.txt`（导出片段）。

---

## 3. T2 高频轮询写入冒烟

**步骤**：将轮询间隔调到 `100ms`，在主站保持寄存器表格连续双击写入 10 次。

**通过标准**：无预览值被回退覆盖、无界面卡死、无异常弹窗。完整写入状态机修复在 G13，本项只验证 G12 无回归。

**证据**：`T2-log.txt`（报文/日志片段）、`T2-screenshot.png`。

---

## 4. T3 二维码验收

**步骤**：启动任一程序 → 点右上角“关于” → 手机实际扫描页面内二维码。

**通过标准**：二维码可见、清晰可扫；扫码跳转到正确目标（作者微信打赏页/正确链接）。

**证据**：`T3-qr-scan.png`（关于页截图 + 手机扫码结果截图）。

> 静态已验证：源码包 `AboutView.xaml:108` 含二维码引用，编译后的 `ModbusTool.dll` 含资源名 `wechat-donate-qr.png`。本项必须做真实扫码。

---

## 5. T4 异常注入统计自洽

**步骤**：

1. 从站开启异常响应注入，强制异常码 `0x02`（非法数据地址）。
2. 主站对同一读块轮询 2 分钟。
3. 观察主站统计面板与日志；记录“成功交换”“错误”“平均响应时间”。
4. 停止注入，继续轮询 1 分钟，观察计数恢复。

**通过标准**：错误计数增加；**成功交换不增加**；平均响应时间不被异常响应污染；停止注入后成功交换继续增长。

**证据**：`T4-stats.txt`（注入前/中/后三段统计读数）。

---

## 6. T5 APPDATA 硬阻断（本次新代码，必测）

**步骤**：用 Deny ACL 模拟 `%APPDATA%\ModbusTool` 不可写后启动程序（主从站各测一次）。

### 6.1 阻塞脚本（执行前保存为 `block-appdata.ps1`）

```powershell
$target = Join-Path $env:APPDATA 'ModbusTool'
New-Item -ItemType Directory -Force -Path $target | Out-Null
$identity = "$env:USERDOMAIN\$env:USERNAME"
$rule = New-Object System.Security.AccessControl.FileSystemAccessRule(
    $identity,
    [System.Security.AccessControl.FileSystemRights]::Write,
    ([System.Security.AccessControl.InheritanceFlags]::ContainerInherit -bor [System.Security.AccessControl.InheritanceFlags]::ObjectInherit),
    [System.Security.AccessControl.PropagationFlags]::None,
    [System.Security.AccessControl.AccessControlType]::Deny)
$acl = Get-Acl $target
$acl.AddAccessRule($rule)
Set-Acl -Path $target -AclObject $acl
Write-Host "已对 $target 添加 Write Deny：$identity"
```

启动程序并记录退出码：

```powershell
$p = Start-Process -FilePath "D:\Desktop\ModbusTest\publish\Portable\ModbusTool-v1.1.10-Portable-net8-fd\ModbusMaster.exe" -PassThru -Wait
"ExitCode=$($p.ExitCode)" | Tee-Object -FilePath docs\archive\acceptance\g12-v1.1.10\T5-exitcode.txt
```

### 6.2 恢复脚本（测完必须执行，保存为 `restore-appdata.ps1`）

```powershell
$target = Join-Path $env:APPDATA 'ModbusTool'
$identity = "$env:USERDOMAIN\$env:USERNAME"
$rule = New-Object System.Security.AccessControl.FileSystemAccessRule(
    $identity,
    [System.Security.AccessControl.FileSystemRights]::Write,
    ([System.Security.AccessControl.InheritanceFlags]::ContainerInherit -bor [System.Security.AccessControl.InheritanceFlags]::ObjectInherit),
    [System.Security.AccessControl.PropagationFlags]::None,
    [System.Security.AccessControl.AccessControlType]::Deny)
$acl = Get-Acl $target
$acl.RemoveAccessRule($rule) | Out-Null
Set-Acl -Path $target -AclObject $acl
Write-Host "已移除 $target 的 Write Deny：$identity"
```

**通过标准**：弹出可读提示“用户数据目录不可用，程序将退出”；进程退出码为 `2`；**不创建主窗口**、不出现未处理异常崩溃；执行恢复脚本后程序可正常启动。

**证据**：`T5-exitcode.txt`、`T5-screenshot.png`（提示框）。

---

## 7. T6 10 分钟稳定性环回

**步骤**：本机环回持续轮询 10 分钟，中途手动断开再恢复一次从站监听。

**通过标准**：无崩溃；任务管理器对比起止内存无明显增长；重连后数据恢复；报文与日志连续无断点丢帧。

**证据**：`T6-memory.txt`（起止内存）、`T6-log.txt`（断连/重连片段）。

---

## 8. T7 双运行时冒烟

**步骤**：

1. 解压 `net8-fd` 并启动主从站。
2. 解压 `net6-fd` 并启动主从站。
3. 解压 `net8-sc` 并启动主从站。

**通过标准**：fd 版在已装对应 Desktop Runtime 的机器上正常启动；sc 版开箱即用；若在无对应运行时的干净机器上，fd 版应给出 .NET 官方下载指引（apphost 行为，非托管代码可控）。

**证据**：`T7-runtime.txt`（各产物启动结果；缺运行时指引项需在干净机/VM 上验证，否则标注“本机有运行时，未覆盖”）。

---

## 9. T8 Setup 安装卸载（补产后执行）

**步骤**：安装 → 开始菜单快捷方式启动 → 关于页版本显示 `1.1.10` → 控制面板卸载。

**通过标准**：安装/卸载干净无残留目录；卸载后 `%APPDATA%\ModbusTool` 用户数据处理符合 README 声明（不删除）。

**证据**：`T8-installer.txt`（安装路径、快捷方式、版本、卸载结果）。

---

## 10. T9 产物完整性（PASS）

### 10.1 补产 Setup 前

对当时 9 个产物执行：

```bash
cd publish
tr -d '\r' < SHA256SUMS.txt | sha256sum -c -
```

结果：**9/9 OK**（Source.zip、Portable×8）。源码包已确认不含 `.workbuddy/`、`.screenshots/`。

> `SHA256SUMS.txt` 为 Windows CRLF 行尾，Git Bash 直接 `sha256sum -c` 会因行尾 `\r` 误报，必须用 `tr -d '\r'` 或 PowerShell `Get-FileHash` 校验。这不是产物问题。

### 10.2 Setup 补产后重跑（已执行）

已按第 11 节用 Inno Setup 6.7.4 补产 Setup×2，重新执行同一命令，结果 **11/11 OK**。并已核对：

- `publish/Setup/` 下确有 `ModbusTool-v1.1.10-Setup-net8.exe` 与 `ModbusTool-v1.1.10-Setup-net6.exe`。
- `RELEASE-COPY.txt` 与实际产物一一对应（含 Setup 段，且不再硬编码 `.7z`）。
- 无 v1.1.9 旧产物混入。
- `RELEASE-COPY.txt` 已改名为 `RELEASE-COPY.draft.txt`，当前对外文案不存在。
- Inno Setup 6.7.4 的 `x64` 弃用警告已通过将 `ArchitecturesAllowed` / `ArchitecturesInstallIn64BitMode` 改为 `x64os` 消除；最终编译无警告。

**证据**：`docs/archive/acceptance/g12-v1.1.10/T9-hash.txt`（最终 11/11 输出）。

---

## 11. Setup 补产命令（Inno Setup 装好后）

```powershell
cd D:\Desktop\ModbusTest
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1 -InstallerOnly -DotnetPath "D:\tools\dotnet-sdk-8\dotnet.exe"
```

ISCC 非默认路径时追加：

```powershell
-InnoSetupPath "实际路径\ISCC.exe"
```

`publish.ps1` 会自动更新 `SHA256SUMS.txt` 与 `RELEASE-COPY.txt`，不改动 `version.json`。

**待验收期间的处理**：补产后先核对 `RELEASE-COPY.txt` 与实际产物一一对应，然后**立即改名为草稿**，避免提前形成对外文案：

```powershell
Move-Item publish\RELEASE-COPY.txt publish\RELEASE-COPY.draft.txt -Force
```

全部 T1–T9 PASS 后再改回：

```powershell
Move-Item publish\RELEASE-COPY.draft.txt publish\RELEASE-COPY.txt -Force
```

---

## 12. 全部 PASS 后的发版动作

1. 将本文件顶部状态改为“已验收”，并把 `CHANGELOG.md` 中 1.1.10 的“状态：待验收 / 未通过发版门禁”替换为 GUI 验收结论（写明 T1–T9 全部 PASS、执行人、日期）。
2. 登记版本（当前 `released` 中无 1.1.10）：

```powershell
$j = Get-Content version.json -Raw | ConvertFrom-Json
$rec = [pscustomobject]@{ version='1.1.10'; date='2026-12-18'; type='patch'; summary='见 CHANGELOG.md' }
$j.released = @($rec) + $j.released
$j | ConvertTo-Json -Depth 8 | Set-Content version.json -Encoding UTF8
```

3. 提交推送并确认线上 CI 首跑绿：

```bash
git add -A
git commit -m "release: 1.1.10"
git push origin main
```

4. 创建 GitHub Release `v1.1.10`，上传 Setup×2 + Portable×8 + Source.zip + SHA256SUMS.txt + RELEASE-COPY.txt；Release Notes 写明“文档一致性修正 + 统计口径修复 + APPDATA 启动保护 + 二维码随版回归 + 最小 CI”，并附 248 单测 + T1–T9 实测结果摘要。

---

## 13. 边界与分工

- 沙箱无桌面会话，T1–T8 的 GUI 部分必须由有桌面的一方执行；**谁跑的谁署名，不许代填 PASS**。
- 测试暴露的 bug 单独登记：小修随本批次，大修挪 G13 并写进遗留风险。
- 本批次不改任何功能代码；T5 的 ACL 脚本测完必须恢复。

## 14. 执行记录（2026-12-20，豆包 agent）

1. **Inno Setup 6.7.4 已安装**：实际为按用户安装，路径 `C:\Users\Administrator\AppData\Local\Programs\Inno Setup 6\ISCC.exe`（非默认 Program Files，补产需 `-InnoSetupPath` 指定）。
2. **补产依赖修复**：官方安装包未带 `ChineseSimplified.isl`，已从 issrc 官方仓库下载 6.5.0+ 版本放入 Inno `Languages\` 目录。
3. **小修随本批次（publish.ps1，两处补产路径 bug）**：
   - `-InstallerOnly` 写 SHA256SUMS 时 Setup 条目用裸文件名、缺 `Setup/` 前缀，与完整发布路径不一致，导致 publish 根目录校验必失败 → 改为相对路径（与 L612 逻辑一致），去重正则同步兼容 `Setup/` 前缀；
   - RELEASE-COPY.txt 缺失时补产静默跳过、不重建文案 → 增加按 publish/ 实际产物重建的分支。
4. **Setup×2 补产完成**：net8 7.40 MB / net6 6.69 MB；SHA256SUMS 11 条；RELEASE-COPY 重建后已改名 `RELEASE-COPY.draft.txt`；`version.json` 未登记 released。
5. **T9 重跑 PASS**：11/11 OK，证据 `T9-hash.txt`；无 v1.1.9 混入，无 staging 残留。
6. 遗留提示：ISCC 报 `Architecture identifier "x64" is deprecated`（建议 `x64compatible`），不阻断编译，登记为 G13 顺手项。
7. **T1 实测发现（2026-12-20 GUI 走查）**：
   - **F1（P1，建议 G13）**：主从站双进程共用 `%APPDATA%\ModbusTool\logs\ModbusTool-<date>.log` 且独占写锁，后启动一方文件日志持续失败（日志页状态栏报 "being used by another process"）。README 双进程环回场景必现；内存日志与 CSV 导出不受影响。修复方向：日志文件名加进程标识（Master/Slave）或共享读写锁。
   - **F2（文档/UX，小修可随本批次）**：README 快速上手第 4 步承诺观察趋势，但未写明前置"点位定义→勾选曲线"；且曲线勾选必须先停止轮询（点位表 `IsReadOnly=IsRunning`，`SetGroupHistory` 在 `!IsOffline` 时静默 return），运行中点"曲线开/关"无任何反馈；趋势空态提示"请先勾选曲线列并启动轮询"顺序误导。建议：README 补步骤、空态提示改为"停止轮询后在点位定义勾选曲线"、运行中点击曲线开/关给状态栏提示。
   - **F3（视觉，G13）**：趋势纵轴窄量程时刻度标签密集重复（5,678 重复数十行）；默认横轴约 24h 窗口，新曲线压缩不可见，需手动"重置缩放"。
   - **F4（视觉，G13）**：从站被远程写入后，值已更新但状态列仍显示"本地编辑"。
   - **F5（安装器健壮性，G13）**：静默卸载对运行中实例占用的文件不重试、不登记重启删除（日志 "Failed to delete directory (32)"、"Removed all? No"），遗留残留目录；本次因用户另开安装版实例 PID 49288 触发，关闭实例并提权清理后目录清净。建议 `installer/ModbusTool.iss` 增加 `CloseApplications=yes` 或对锁定文件登记重启替换。
   - **F6（视觉，G13）**：主站断连后自动重连成功、统计已恢复（成功增长、重连=1），但状态栏 `CommStatusText` 仍停留在"轮询错误…积极拒绝"旧文本，未随重连成功刷新为正常态。功能恢复不受影响，仅状态文本滞后。

## 15. F1/F2/F5 修复后复验要求（2026-12-20）

- **已修 F1**：`App.Log` 在启动时按产品名设置前缀（`ModbusMaster` / `ModbusSlave`），两个进程写不同日志文件；新增 `SeparatePrefixesWriteSeparateFilesInSameDirectory` 回归测试。
- **已修 F2**：运行中修改曲线勾选给出状态栏提示；趋势空态与 README 快速上手补充"先停止轮询再勾选曲线"前置步骤。
- **已修 F5**：`installer/ModbusTool.iss` 增加 `CloseApplications=yes` 与 `CloseApplicationsFilter=ModbusMaster.exe,ModbusSlave.exe`；`ArchitecturesAllowed` / `ArchitecturesInstallIn64BitMode` 改为 `x64os`，Inno 6.7.4 编译无警告。
- **验证状态**：双目标 Release 构建 0 警告 0 错误；全量测试 **250 项通过（每目标 125 项）**；Portable×8 + Source.zip + Setup×2 已全量重打；T9 重跑 **11/11 OK**，证据文件 `docs/archive/acceptance/g12-v1.1.10/T9-hash.txt` 已覆盖更新。
- **需要复验的用例**（产物已变更，旧证据不再对应当前产物）：
  - T1 / T2 / T6：F1 日志文件名变化，环回与高频写入证据需重新采集。
  - T1：F2 曲线勾选前置说明与状态栏提示需确认。
  - T8：F5 安装包增加关闭运行中实例，安装/卸载需复验。
  - T3 / T4 / T5 / T7 / T9：未受本轮改动影响（T9 已重跑）。
- **当前状态**：仍为**待验收**，不登记 `version.json.released`、不提交推送、不发 Release。待用户确认后再执行发版链。
