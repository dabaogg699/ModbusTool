# ModbusTool 后续阶段迭代规划（2026-12-27 修订版 v2）

- 依据：`docs/dev/v1.2.1-quality-report.md`（含 §9–§14 增量修订）、`docs/ModbusTool优化计划评审与迭代摘要.md`（G15–G17）、`docs/dev/update-signing-design.md`
- 当前基线：`version.json.current = 1.2.1`（两阶段发布提交已预登记 `released`，尚未打 tag/上传）；本地提交至发布提交；双目标测试 **368 项通过（每目标 184）**；`publish/` 在干净发布提交上重打并通过增强 `verify-release.ps1` 与 `test-verify-release.ps1` 变异测试（详见质量报告 §15/§16）。
- 节奏原则：A/B 合并为“收口 + 热修”窗口；C 拆 C1/C2 两个可独立发布批次；C 之后按门禁顺延、不按日历硬赶；每批次必须走完固定验收门禁。

## 1. 优先级排序

| 优先级 | 事项 | 来源 | 目标批次 | 状态 / 理由 |
|---|---|---|---|---|
| P0-1 | 推送本地提交并确认双目标 CI 绿；按 prerelease 顺序完成 U3/U4（net8+net6）与安装卸载；转正式并打 tag | Q-18/Q-26 | v1.2.1 收口 | 本地发布提交/预登记/重打/校验已完成，main 已推送且 CI 全绿（`ce2af18` run `52105073768`）；**待人工上传 prerelease 资产、实测 U3/U4 与打 tag** |
| P0-2 | 配置损坏安全加载统一管线 + 校验左移 + 语义异常分离（Q-01～Q-05、Q-07、Q-08、Q-13、Q-15、Q-19、Q-20；独立核验问题见质量报告 §15/§16） | 质量报告/增量评审 | v1.2.1 | **已完成并复测**：SafeConfigLoader/ConfigValidationException、AtomicFile、368 项测试、安装器卸载优雅关闭与双变体互斥、TcpTransport 并发修复、主站保存闸门与从站保存守卫 |
| P0-3 | 产物校验与发布 SOP：`verify-release.ps1`（PS5.1 兼容 + 产物=提交硬检查 + SUMS 扁平唯一匹配）、变异测试（8 项注入）、`RELEASE-COPY` 公开稿与 `UPLOAD-ASSETS` 内部清单拆分、两阶段发布 | Q-26/P2-A | v1.2.1 | 脚本已完成并通过变异测试（9/9）；SOP 见 §4 |
| P0-4 | 崩溃兜底（Q-21）：同步 Flush → 中文对话框 → 可选 minidump | 增量评审 | v1.2.2 | 硬崩溃丢最后日志、无用户提示 |
| P0-5 | 从站 `data.bin` 滚动备份（Q-24） | 增量评审 | v1.2.2 | 断电/损坏丢全部寄存器现值 |
| P0-6 | 从站错误引导 + USB-485 排查清单 + 时间约定收口（Q-06/Q-25）；Q-09～Q-16 低项清理 | 质量报告 | v1.2.2 | 与主站引导表对齐；清单文档成本低 |
| P0-7 | 测试证据补齐：W7 2h 浸泡脚本化、G12 T1/T2/T6 复验、Win10/高 DPI 实机冒烟、GUI 冒烟脚本 `qa-smoke.ps1` | Q-17/增量评审 | v1.2.2 | 关闭历史证据缺口，减少重复人工 |
| P1-1 | C1：多会话四件套（趋势 `PointId` 重映射含 Q-11、主题持久化、全会话布局、串口租约加锁）+ `CancelAll` 竞态 + `ConnectionState` 状态机 | 原计划 G15/增量评审 | v1.3.0 | 多会话隔离与生命周期是主站核心卖点 |
| P1-2 | C1 安全前置：更新清单/SUMS 的 ECDSA P-256 签名实现（P1363 64 字节、BCL 零依赖，客户端验签失败拒绝更新）+ Authenticode 流程脚本化 | Q-22 | v1.3.0 | 静默更新（G17）前的硬门禁；方案已拍板见签名设计文档 |
| P1-3 | C1 写入安全：广播/批量/浮点异常值二次确认 + 操作审计日志 | Q-23 | v1.3.0 | 工业可追溯性，直接喂给 G16 取证包 |
| P1-4 | C2：一键本机环回（进程编排）+ 首启向导（选角色 → 拉起对端 → 3 步环回） | 原计划 G15/增量评审 | v1.3.1 | 首次成功率与 README 固定脚本 |
| P1-5 | C2：RTU 测试补齐——串口抽象 mock 单测为主，虚拟串口少量集成测试为可选 CI job（安装失败即 skip） | 原计划 G15/决策 4 | v1.3.1 | RTU 现场高频故障链路；规避 Win11 驱动签名拖垮 CI |
| P1-6 | D：一键取证包（配置+报文+日志+趋势 CSV，自动脱敏、时间窗裁剪、含审计日志与 minidump） | 原计划 G16 | v1.3.2 | 差异化能力 |
| P1-7 | D：趋势时间点标注（写入/断连/故障注入）+ 多曲线十字游标 + 长时降采样/环形缓冲评估 | 原计划 G16/增量评审 | v1.3.2 | 提升趋势解释力与长时运行内存可控 |
| P1-8 | D：轮询健康指标扩展（实际周期达成率、p95 周期、最大间隔、连续失败时长、最后成功时间） | 增量评审 | v1.3.2 | 现场判断扫描周期抖动比平均响应更实用 |
| P2-1 | E：G17 静默自动更新全链路（fd/sc/Setup 三通道 + 验签 + 回滚） | 原计划 G17 | v1.4.0 | 依赖 Q-22 签名与三通道演练 |
| P2-2 | E：模板中心（MBScan 保持“实验性导入”）、64 位/字节序向导、广播写 UI（带确认）、Release 自动化脚本、opt-in 匿名诊断决策 | 原计划 G17/增量评审 | v1.4.0 | 体验与工程效率增强 |
| P2-3 | E：CSV 共用列定义常量 + 导入预览/错误行报告（含 NaN 拦截）；i18n 用户可见字符串集中化 | 增量评审 | v1.4.0 | 根治字段不对称与中英混杂 |
| P3 | ARM64 仅做友好引导（Q-14），不宣称支持；Win7 实机矩阵按需补全；覆盖率阈值观察两周后再定 | 兼容性/决策 5 | v1.4.x | 受用户量与目标环境驱动 |

## 2. 核心功能规划（按批次）

### 阶段 A+B：收口 + 热修（v1.2.1 → v1.2.2，2026-12-28 ～ 2027-01-10）
- **v1.2.1 收口（已完成，待人工上传 Release）**：发布提交 `23af0eb` 已推送且 GitHub Actions CI 全绿；干净提交重打、`verify-release.ps1`（2600 项 0 失败，pwsh 7 + PS 5.1）与变异测试 9/9 完成。剩余人工步骤：创建 `v1.2.1` prerelease 上传 `UPLOAD-ASSETS.txt` 的 9 个扁平资产（不上传 `RELEASE-COPY.txt`/`UPLOAD-ASSETS.txt`）→ 用临时高版本清单实测 net8/net6 U3/U4 → 转 latest 并打 tag `v1.2.1` 指向 `23af0eb`。
- **v1.2.2 热修（进行中）**：长期稳定版四项稳定债已落地（§2.1 崩溃日志 `TryFlush` 同步落盘、§2.2 主/从站独立单实例 Mutex + 激活窗口、§2.3 `backups/` 20 个/90 天轮转与关于页占用、§2.4 schemaVersion 兼容承诺与更高版本只读兜底）；其余项（Q-24 `data.bin` 带校验滚动备份、Q-06 从站错误引导、CSV GBK 兼容与公式注入防护、日志丢弃计数、USB-485 排查清单、`qa-smoke.ps1`/浸泡脚本、Win10 高 DPI 截图）排后续补丁。
- 验收：双目标 0 警告 0 错误、394 项测试全绿（每目标 197）；U1–U8 与 prerelease 实测待发布执行；Win7 2h 浸泡仍为已知缺口，需在 Release Notes 明示。

### 阶段 C1：v1.3.0 多会话收口 + 安全前置
- 多会话四件套：克隆工作区时重映射 `PointId` 与 `TrendSeriesStyles`（Q-11）；主题选择持久化；全会话布局/列宽保存；串口租约加锁与跨会话冲突提示。
- `MasterCommandQueue.CancelAll` 竞态修复与停止/重启压力测试；引入显式 `ConnectionState` 枚举作为状态栏/健康面板唯一数据源。
- 更新清单 ECDSA P-256 + SHA-256 签名实现：固定 IEEE P1363 64 字节；`algorithm`/`keyId` 白名单；口令保护 PKCS#8 私钥离线保存；`UpdateManifest`/`UpdateService` 验签失败拒绝更新；`publish.ps1` 同时签名 `update-manifest.json` 与 `SHA256SUMS.txt`；公钥内置；`verify-release.ps1` 校验两份签名；补旧版本合法签名重放降级测试与 v1.3.0 信任锚带外核对说明。
- 写入安全：广播/批量/浮点异常值二次确认；操作审计日志（时间、会话、站号、功能码、地址、值、结果、来源）。
- 验收：复制会话样式不丢；重启主题/布局恢复；双开主站抢串口有会话名提示；验签失败/缺失/篡改用例全绿；审计日志字段完整。

### 阶段 C2：v1.3.1 一键环回 + RTU 测试
- 一键本机环回（进程编排，不内嵌协议栈）+ 首启向导；拉起失败给手动回退步骤。
- RTU 测试：串口抽象 mock 单测覆盖帧层/重连/错误；com0com 虚拟串口少量集成测试作为可选 CI job（安装失败即 skip，不阻塞）；本机 COM 冒烟。
- 验收：一键环回 1 步通信成功；首启向导 3 步完成环回；RTU mock 测试进主 CI，虚拟串口 job 可选；CI 主流程稳定。

### 阶段 D：v1.3.2 G16 取证与解释能力
- 一键取证包：工作区、`slave-config.json`、日志（时间窗裁剪）、报文、趋势 CSV、审计日志、可选 minidump；自动脱敏；`manifest.json` + 校验和。
- 趋势时间点标注、多曲线十字游标、长时降采样/环形缓冲评估。
- 轮询健康指标扩展：实际周期达成率、p95 周期、最大间隔、连续失败时长、最后成功时间。
- 验收：取证包跨机还原；标注与日志时间轴对齐；长时运行内存平稳；健康指标与日志一致。

### 阶段 E：v1.4.0 G17 生态扩展
- 静默自动更新全链路：三通道（Setup/Portable-fd/Portable-sc）选择、验签、下载校验、替换、失败回滚、重启、灰度开关。
- 模板中心（MBScan 保持“实验性导入”）；64 位/字节序向导；广播写 UI（带确认）；Release 自动化脚本；CSV 共用列定义 + 导入预览/错误行报告；i18n 字符串集中化；opt-in 匿名诊断决策。
- 验收：三通道更新演练通过；Release 自动化一键产出并上传草稿；CSV 导入预览与错误行报告可用。

## 3. 时间节点安排（建议）

| 阶段 | 目标版本 | 建议时间窗口 | 关键里程碑 | 退出条件 |
|---|---|---|---|---|
| A+B | v1.2.1 → v1.2.2 | 2026-12-28 ～ 2027-01-10 | 12-29 前推送并 CI 绿；12-30 重打+prerelease+U3/U4；12-31 转正式并打 tag（released 已预登记）；01-08 完成 Q-21/24/06/25 与 W7 2h；01-10 发 v1.2.2 | U1–U8 全 PASS；安装卸载干净；W7 2h 通过；`verify-release` 0 失败 |
| C1 | v1.3.0 | 2027-01-11 ～ 2027-01-24 | 01-17 多会话四件套 + ConnectionState；01-21 清单签名实现；01-23 审计日志与写入确认；01-24 发版 | 四件套回归全绿；验签/审计用例通过 |
| C2 | v1.3.1 | 2027-01-25 ～ 2027-02-07 | 01-30 一键环回；02-03 首启向导；02-06 RTU mock + 可选虚拟串口 job；02-07 发版 | 一键环回实测通过；RTU 主 CI 稳定 |
| D | v1.3.2 | 2027-02-08 ～ 2027-02-21 | 02-14 取证包；02-18 趋势标注/游标；02-20 健康指标；02-21 发版 | 跨机还原通过；标注对齐；长时内存平稳 |
| E | v1.4.0 | 2027-02-22 ～ 2027-03-15 | 03-01 三通道更新演练；03-08 模板中心/向导/广播写 UI；03-12 Release 自动化；03-15 发版 | 三通道演练通过；自动化产出可上传草稿 |

> 每个批次若验收未过，优先顺延该批次，不把未验收内容并入下一批次。

## 4. 发布 SOP（两阶段，阶段 A 起固定执行）

1. **发布提交**：提交代码与测试；在 `version.json.released` 预登记当前版本、补 CHANGELOG 日期（须为实际发布日，跨天先改日期）与验收记录；确认 `git status --porcelain` 为空；推送并确认 GitHub Actions 双目标 build + test + PowerShell 双解析绿。
2. **构建**：在干净发布提交上执行 `scripts\publish.ps1 -Installer`（默认仅 `.zip`，需要 `.7z` 才加 `-SevenZip`；默认不修改 `version.json`；源码包取自 `git archive HEAD` 并排除 `docs/archive`）。`-InstallerOnly` 有意跳过预登记门禁，仅限补产安装包。
3. **校验**：执行 `scripts\verify-release.ps1`（PS 5.1 与 pwsh 7 均须可运行），必须 0 失败；执行 `scripts\test-verify-release.ps1`，基线通过且全部 8 项变异均被拦截（9 项结果）。检查项含工作区干净、`version.json.released` 已登记、Setup/Portable 主程序 `ProductVersion=<版本>+<HEAD>`、Source.zip 与 HEAD 共有文件子集逐文件一致（排除 docs/archive）、`SHA256SUMS.txt` 扁平文件名（禁止目录分隔符且发布目录唯一匹配）、`UPLOAD-ASSETS.txt` 与实际上传集合一致、`RELEASE-COPY.txt` 公开稿不含内部清单。
4. **上传集合**：严格按 `UPLOAD-ASSETS.txt` 上传（与 `SHA256SUMS.txt` 完全一致：Setup×2、Portable zip×4、Source.zip、`update-manifest.json`、`SHA256SUMS.txt`；可选 7z；签名落地后含两份 `.sig`）。GitHub Release 附件为扁平文件名，无 `Setup/`/`Portable/` 前缀。`RELEASE-COPY.txt`（公开 Release Notes）与 `UPLOAD-ASSETS.txt`（内部清单）均不上传。
5. **prerelease 实测**：创建 `v<版本>` prerelease 上传扁平资产，实测 **net8 与 net6 两套 U3/U4**（net6 必须验证选到 `win-x64-net6`）、安装/卸载（含运行中实例优雅关闭）与双变体互斥（先装 net8 再装 net6 应被阻止），复验 README 1:1 走查。U3/U4 用临时高版本清单（如 1.2.2，经 `update-settings.json` 的 `ManifestUrl` 指向 raw HTTPS）避免“版本相等不提示”；prerelease 期间弹窗跳转 `releases/latest` 会指向旧版，手动打开 `releases/tag/v<版本>` 核对。Win7 SP1 条件允许时做真机冒烟（KB4474419/KB4490628、net6 sc 解压运行、WPF 渲染），否则 Release Notes 明示未实机验证。prerelease 失败需撤回 `version.json.released` 预登记并恢复 CHANGELOG 日期后重走流程。
6. **转正式**：转 latest；打 tag `v<版本>` 指向已绿 CI 的最终提交（`released` 已在提交内，无需回填）；Release Notes 合并自上次发布以来的全部版本条目；转 latest 后不得替换资产；随后 `version.ps1 bump` 进入下一版本。
7. 归档证据到 `docs/archive/acceptance/<批次>/`。

## 5. 固定质量门禁

1. 双目标 Release 构建 0 警告 0 错误；全量测试通过；缺陷关闭必须带回归用例（注释标注 Q 编号）。
2. README 快速上手 1:1 走查（net8/net6 各一次）；U 系列/新增 GUI 用例有截图或日志证据；Q 编号在 CHANGELOG/Release Notes 留痕，记录新增/重开/逃逸缺陷数。
3. 10 分钟高频环回 + 发版前 2 小时浸泡脚本无人值守跑完并输出单调性结论。
4. `version.ps1 validate` 通过；`publish.ps1 -Installer` 在干净发布提交上执行；`verify-release.ps1` 0 失败且 `test-verify-release.ps1` 变异测试全拦截；Source.zip 不含 `.workbuddy`/`.box-agent`/`publish`/`bin`/`obj`/`docs/archive` 且与 HEAD 一致。
5. 安装包在干净环境安装/升级/卸载（含运行中实例优雅关闭、双变体互斥）；`SHA256SUMS.txt`、`RELEASE-COPY.txt` 上传清单与实际上传资产一致，`update-manifest.json` 校验一致且 net8/net6 通道分别指向正确产物。
6. 证据归档并回填验收文档；`docs/dev/compatibility.md` 实机矩阵随批次更新。

## 6. 关键交付物说明

| 交付物 | 内容 | 产生阶段 |
|---|---|---|
| 源码与测试 | `src/`、`tests/`（含参数化回归用例）；CI 配置与 trx 归档 | 每批 |
| 发布产物 | `Setup/ModbusTool-v<版本>-Setup-net8.exe`、`Setup-...-net6.exe`；`Portable/...-fd|sc.zip|7z`；`Source.zip` | 每次发版 |
| 更新资产 | `update-manifest.json`（v1.3.0 起附 `.sig`）、`SHA256SUMS.txt`（扁平文件名，v1.3.0 起附 `.sig`）、`RELEASE-COPY.txt`（公开 Release Notes，不上传）、`UPLOAD-ASSETS.txt`（内部上传清单，不上传） | 每次发版 |
| 校验与发布脚本 | `scripts/verify-release.ps1`、`scripts/test-verify-release.ps1`（已完成）、`scripts/qa-smoke.ps1`、`scripts/soak-test.ps1`、Release 自动化脚本（E） | A/B、E |
| 质量与验收 | `docs/dev/v1.2.1-quality-report.md`、`docs/dev/g1x-acceptance.md`、`docs/archive/acceptance/<批次>/` | 每批 |
| 设计文档 | `docs/dev/update-signing-design.md`（已完成）；审计日志/连接状态机设计随 C1 补充 | A、C1 |
| 用户文档 | `README.md`、`docs/user/manual.md`、`docs/help/*`、`docs/dev/build.md`、`docs/dev/compatibility.md`（含 USB-485 排查清单） | 随功能同步 |

## 7. 风险与应对

| 风险 | 等级 | 应对 |
|---|---|---|
| 网络/凭据不可用导致无法推送、CI 不绿、Release 资产无法上传 | 高 | 先本地 commit + `verify-release.ps1`；恢复网络后按 §4 顺序执行；U3/U4 以 prerelease 实测 |
| 脏工作树构建导致 `ProductVersion` 的 commit sha 指向旧提交或产物≠提交 | 中 | 两阶段发布提交 + `publish.ps1` 干净工作区门禁 + `verify-release.ps1` 校验 Setup/Portable ProductVersion sha==HEAD、Source.zip==HEAD |
| 更新链签名改造影响现有更新检查 | 中 | 设计文档定义 schema 版本与过渡策略；单测覆盖验签失败/缺失/篡改；先提醒+跳转稳定后再开静默替换 |
| 一键环回拉起从站被杀软拦截或路径不一致 | 中 | 优先同目录/已安装产物；失败给出手动回退；记录日志 |
| 虚拟串口驱动在 Win11 签名受限拖垮 CI | 中 | com0com 做成可选 job，安装失败即 skip；帧层用串口抽象 mock 做单测为主 |
| 单人开发批次拖延 | 中 | A/B 合并窗口严格控制范围；C 拆 C1/C2 独立发布；未验收不并入下一批 |
| 测试证据再次滞后 | 中 | `qa-smoke.ps1` + 浸泡脚本 + 门禁强制证据归档与回填 |

## 8. 已确认决策（2026-12-27）

1. **阶段 A 范围**：先修 Q-01/02/04，Q-03 同批，Q-05 取最小方案（`publish.ps1` 对预发布显式报错 + 客户端清晰提示，真正 SemVer 解析待 beta 通道再引库）。
2. **节奏**：A/B 合并为 2026-12-28～2027-01-10 的“收口+热修”窗口；C 拆 C1（多会话+CancelAll，质量向）与 C2（一键环回+RTU，体验/测试向），各自独立发布；C 之后按门禁顺延。
3. **更新策略**：静默更新维持“提醒+跳转”，但 manifest 签名/代码签名提前到 v1.3.x 作为 G17 前置硬门禁。
4. **RTU/CI**：com0com 作为可选 job，安装失败即 skip；RTU 帧层以串口抽象 mock 单测为主；USB-485 排查清单提前到 v1.2.2。
5. **ARM64**：仅做 Q-14 友好引导，不宣称支持；不在 ARM64 上承诺 USB-485 驱动兼容。
6. **Release 自动化**：A 阶段先完整演练两阶段发布 SOP 并写成 checklist，E 阶段再做脚本自动化。
7. **Q 编号留痕**：CHANGELOG/Release Notes 用 `(Q-xx)` 映射修复版本，每批次记录新增/重开/逃逸缺陷数。
8. **签名算法（本轮拍板）**：选 ECDSA P-256 + SHA-256（BCL 内置零依赖），不选 Ed25519；固定 IEEE P1363 64 字节签名、算法/keyId 白名单、口令保护 PKCS#8 离线私钥、v1.3.0 信任锚带外核对、重放降级测试、同时签名 `SHA256SUMS.txt`、清单上限 1 MB。
9. **发布流程（本轮拍板）**：两阶段发布（发布提交预登记 released → 干净提交构建 → verify/变异测试 → 上传 → 打 tag）；`publish.ps1` 默认不改 `version.json`、默认仅 zip；上传集合与 `SHA256SUMS.txt`/`UPLOAD-ASSETS.txt` 同源且为扁平文件名，GitHub 附件无前缀目录；`RELEASE-COPY.txt` 为公开 Release Notes，与 `UPLOAD-ASSETS.txt` 均不上传；发布日期须为实际发布日。
10. **安装器双变体（本轮拍板）**：net6/net8 共用程序目录，安装器检测另一变体已安装则提示先卸载并中止；不做目录隔离，避免破坏旧版升级路径与快捷方式。
11. **异常分类（本轮拍板）**：物理损坏（JSON/IO/权限）→ 备份+默认回退；语义非法（`ConfigValidationException`）→ 保留原文件、不备份、中文提示引导修正。
12. **待拍板（下一轮前）**：P1-1 更新包契约（当前 `PrepareAsync`/`Updater` 未接线，与 Setup/Portable 产物不一致）；.NET 8 已 EOL，主线迁 .NET 10 LTS、net6 冻结为 Win7 遗留通道（先做 ScottPlot 等兼容 spike）；国内多镜像分发（manifest `urls: []`）。

## 9. “如果只做 5 件事”落实进度

| # | 事项 | 状态 |
|---|---|---|
| 1 | 修发布前硬伤：verify BOM、net6 更新通道、安装器双变体互斥 | **已完成**：verify PS5.1/PS7 解析通过；net6 选 `win-*-net6` 并补测试；安装器阻断双变体覆盖并实测 |
| 2 | 修异常分类：`ConfigValidationException` 保留原文件 | **已完成**：主/从站启动保留原文件、不备份、中文提示；Port=70000/ByteOrder=99/站号 0 测试通过 |
| 3 | 理顺发布顺序与产物一致性 + verify 变异测试 | **已完成**：两阶段发布（未预登记拒绝构建，已移除 `-Register`/`-NoRegister`）、默认 ZIP、Source.zip 与 HEAD 共有子集逐文件一致、SUMS 扁平文件名与 GitHub 附件兼容、RELEASE-COPY 公开稿与 UPLOAD-ASSETS 内部清单拆分、8 项变异注入（9 项结果）、停止分发废弃 about.json、日期统一 2027-01-01 |
| 4 | push → CI 绿 → prerelease → net8/net6 实测 U3/U4 + 安装卸载 | **部分完成**：`23af0eb` 已推送且 CI 全绿；重打、verify（2600/0）、变异（9/9）、安装/卸载与互斥实测已完成；待人工上传 prerelease 9 个扁平资产并按 §4 实测 U3/U4（临时高版本清单）、Win7 冒烟与打 tag `v1.2.1` |
| 5 | 长期稳定版四项稳定债（§2.1–§2.4）在 v1.2.2 补齐 | **已完成（待发版）**：`feat/v1.2.2-stability` 分支已实现崩溃日志同步落盘 + 2 秒周期刷盘、会话级单实例 Mutex + WM_COPYDATA 激活/路径传递、`backups/` 仅轮转 `*.corrupt-*`、schemaVersion 只读兜底；双目标构建 0 警告 0 错误，394 项测试通过；其余 v1.2.2 增强项（data.bin 校验滚动、CSV GBK、浸泡脚本等）排后续补丁 |
