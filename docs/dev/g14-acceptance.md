# G14 验收（v1.2.1「健康可见 + 更新触达」第一步）

> 对应《ModbusTool 优化计划评审与迭代摘要》G14。自动化与 GUI 手工验收均已于 2026-12-20 执行，截图证据见 `docs/archive/acceptance/g14-v1.2.1/`。

## 1. 自动化验证（已完成）

- 双目标 Release 构建：0 警告 0 错误。
- 全量测试：**292 项通过（每目标 146 项）**：Core 67、Master 33、Slave 30、Update 16。
- 新增 8 项/目标：
  - `tests/ModbusMaster.Tests/G14GuidanceTests.cs`：全部 Modbus 异常码 0x01–0x0B 均含“可能原因 + 建议”；超时、CRC、连接被拒、链路关闭、串口占用均有可操作引导。
  - `tests/ModbusTool.Update.Tests/UpdateServiceTests.cs`：404 / 断网（SocketException）/ 证书错误（AuthenticationException）三类失败消息含“可能原因 + 建议”；清单 HTTPS 强制与 SHA256（64 位）校验；准备失败后不残留临时目录；默认清单地址为 GitHub Releases 资产且自动检查默认关闭。
- 更新清单生成：用 AST 提取 `scripts/publish.ps1` 的 `Write-UpdateManifest` 在临时目录实测，输出 `schemaVersion=1`、`win-x64` → `releases/download/v1.2.1/ModbusTool-v1.2.1-Setup-net8.exe`、`win-x64-net6` → Setup-net6，`sha256`/`size` 与文件一致。
- `scripts/publish.ps1` 语法解析通过；**未执行完整发布**（会清空 `publish/` 旧产物，留给用户发版时执行）。
- 启动冒烟：`ModbusMaster.exe`（net8，v1.2.1）正常打开主窗口，无启动崩溃。

## 2. GUI 手工验收（已完成，2026-12-20）

| # | 用例 | 结果 | 证据 / 说明 |
|---|---|---|---|
| U1 | 检查更新窗口 | PASS | 主站右上刷新图标打开【检查更新】，显示 v1.2.1；默认不勾选自动检查；勾选后 `%APPDATA%\ModbusTool\runtime-cache\update-settings.json` 写入 `"AutoCheck": true`（文件为 PascalCase，读取不区分大小写），取消勾选回落 false。`U1-U2-update-window-404.png` |
| U2 | 失败路径可读提示 | PASS | 默认清单地址（v1.2.1 尚未发布）实测 HTTP 404，窗口显示“更新清单请求失败：HTTP 404 Not Found。可能原因：更新清单地址有误…建议：核对清单地址，或前往 GitHub Releases 页面手动下载。”`U1-U2-update-window-404.png` |
| U3 | 有新版提醒 | 未执行 | 需 Release 已上传 `update-manifest.json` 才能构造真实新版本；提醒逻辑与 U2 同一条渲染路径，单测已覆盖版本比较。 |
| U4 | 启动自动检查 | 部分 | 设置落盘与启动读取已验证；有新版弹窗 / 断网静默需发版资产后复测。 |
| U5 | 错误诊断提示 | PASS | 停止从站监听后，状态栏与展开的“实时健康统计”面板同时出现“连接被拒绝。可能原因：从站未启动监听、IP/端口不一致或被防火墙拦截；建议：确认从站监听地址与端口（默认 127.0.0.1:502）并放行防火墙。”恢复后诊断行清空。`U5-master-diagnosis.png`、`U8-U5-recovered.png` |
| U6 | F3 趋势坐标轴 | PASS | 单点位短数据：横轴为 HH:mm:ss、约 2 分钟窗口（不再是 24 小时）；纵轴窄量程标签互不重复；图例显隐后重新缩放。`U6-trend-axis.png` |
| U7 | F4 从站远程写入状态 | PASS | 主站双击写入地址 2 = 4321，主站行状态“已写入”、状态栏“已写入地址 2 = 4321（0.5 ms）”；从站表格地址 2 = 4321 且状态列显示“远程写入”。`U7-master-write.png`、`U7-slave-remote-write.png` |
| U8 | F6 重连恢复提示 | PASS | 恢复监听后状态栏显示“轮询通信已恢复（站号 1，0.3 ms）”，不再停留在旧错误文本。`U8-U5-recovered.png` |

### 验收期间修复

1. 诊断行不随恢复清空：原实现只在“通信错误 → 恢复”路径清空 `DiagnosisText`，写入异常（0x01–0x0B）后诊断行会长期残留。改为**收到任意正常应答即清空**（`MasterViewModel.ProcessResponse`）。
2. 状态栏错误文案重复标点：异常消息自带句号再拼“，将重试。”会生成“无法连接。，将重试。”，现统一去掉句尾“。”后用“。”衔接重试后缀与排查建议。

## 3. 未覆盖 / 已知限制

- `update-manifest.json` 的下载 URL 依赖发布标签约定 `v<版本>`，发布时需按 `.github/RELEASE_TEMPLATE.md` 上传清单资产。
- 更新第一步只做“检查 + 提醒 + 跳转下载”，静默下载替换链路（PrepareAsync / UpdaterEngine）保留待 G17 接入。
- U3 / U4 的有新版分支需 `v1.2.1` Release 资产就绪后复测。
- 趋势纵轴：最小刻度间距 30 px 生效、标签不重复，但观测到一次刻度量约 15 条，与 `MaxTickCount = 7` 的预期不符，列为待观察项（不影响可读性）。
