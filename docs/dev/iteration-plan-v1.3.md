# ModbusTool 后续阶段迭代规划（2026-12-27 修订版 v2）

- 依据：`docs/dev/v1.2.1-quality-report.md`（含 §9–§14 增量修订）、`docs/ModbusTool优化计划评审与迭代摘要.md`（G15–G17）、`docs/dev/update-signing-design.md`
- 当前基线：`version.json.current = 1.2.1`（未发版，`released` 最新 `1.1.9`）；本地已提交 3 个基线 commit（`7125f26`、`a3de18f`、`5a3ecf7`），本轮质量修复在后续提交中；双目标测试 346 项通过；`publish/` 已重打 1.2.1 并通过 `verify-release.ps1`（`-NoRegister`）。
- 节奏原则：A/B 合并为“收口 + 热修”窗口；C 拆 C1/C2 两个可独立发布批次；C 之后按门禁顺延、不按日历硬赶；每批次必须走完固定验收门禁。

## 1. 优先级排序

| 优先级 | 事项 | 来源 | 目标批次 | 状态 / 理由 |
|---|---|---|---|---|
| P0-1 | 推送本地提交并确认双目标 CI 绿；按 prerelease 顺序完成 U3/U4 与安装卸载；转正式并登记 `released` | Q-18/Q-26 | v1.2.1 收口 | 本地 commit/重打/校验已完成；**当前网络重置且 `gh` 未登录，push/上传受阻** |
| P0-2 | 配置损坏安全加载统一管线 + 校验左移（Q-01～Q-05、Q-07、Q-08、Q-13、Q-15、Q-19、Q-20） | 质量报告/增量评审 | v1.2.1 | **已完成并复测**：SafeConfigLoader、AtomicFile、346 项测试、安装器 `[UninstallRun]` |
| P0-3 | 产物校验与发布 SOP：`verify-release.ps1`、`RELEASE-COPY`、累积 Release Notes | Q-26 | v1.2.1 | 脚本已完成并 2494 项检查通过；SOP 见 §4 |
| P0-4 | 崩溃兜底（Q-21）：同步 Flush → 中文对话框 → 可选 minidump | 增量评审 | v1.2.2 | 硬崩溃丢最后日志、无用户提示 |
| P0-5 | 从站 `data.bin` 滚动备份（Q-24） | 增量评审 | v1.2.2 | 断电/损坏丢全部寄存器现值 |
| P0-6 | 从站错误引导 + USB-485 排查清单 + 时间约定收口（Q-06/Q-25）；Q-09～Q-16 低项清理 | 质量报告 | v1.2.2 | 与主站引导表对齐；清单文档成本低 |
| P0-7 | 测试证据补齐：W7 2h 浸泡脚本化、G12 T1/T2/T6 复验、Win10/高 DPI 实机冒烟、GUI 冒烟脚本 `qa-smoke.ps1` | Q-17/增量评审 | v1.2.2 | 关闭历史证据缺口，减少重复人工 |
| P1-1 | C1：多会话四件套（趋势 `PointId` 重映射含 Q-11、主题持久化、全会话布局、串口租约加锁）+ `CancelAll` 竞态 + `ConnectionState` 状态机 | 原计划 G15/增量评审 | v1.3.0 | 多会话隔离与生命周期是主站核心卖点 |
| P1-2 | C1 安全前置：更新清单 Ed25519 签名实现（客户端验签失败拒绝更新）+ Authenticode 流程脚本化 | Q-22 | v1.3.0 | 静默更新（G17）前的硬门禁 |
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
- **v1.2.1 收口**：推送本地 commit → CI 绿 → 最终提交上重打 `publish.ps1 -Installer` → `verify-release.ps1` → 上传 prerelease（含 `update-manifest.json`）→ 实测 U3/U4 与安装/卸载 → 转 latest → 登记 `version.json.released` 与 CHANGELOG 日期 → 合并 1.1.10/1.2.0/1.2.1 累积 Release Notes。
- **v1.2.2 热修**：Q-21 崩溃兜底、Q-24 `data.bin` 滚动备份、Q-06 从站错误引导、Q-25 时间收口、Q-09～Q-16 低项；USB-485 排查清单进帮助；`qa-smoke.ps1` 与浸泡脚本落地并跑完 W7 2h；G12 T1/T2/T6 复验；Win10/高 DPI（125%/150%）实机截图归档。
- 验收：346+ 新增测试全绿；双目标 0 警告 0 错误；U1–U8 全 PASS（含 prerelease 实测）；安装/卸载/升级干净；W7 2h 无单调增长；`verify-release.ps1` 0 失败；CI 绿。

### 阶段 C1：v1.3.0 多会话收口 + 安全前置
- 多会话四件套：克隆工作区时重映射 `PointId` 与 `TrendSeriesStyles`（Q-11）；主题选择持久化；全会话布局/列宽保存；串口租约加锁与跨会话冲突提示。
- `MasterCommandQueue.CancelAll` 竞态修复与停止/重启压力测试；引入显式 `ConnectionState` 枚举作为状态栏/健康面板唯一数据源。
- 更新清单 Ed25519 签名实现：`UpdateManifest`/`UpdateService` 验签失败拒绝更新；`publish.ps1` 签名步骤；公钥内置；`verify-release.ps1` 校验签名。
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
| A+B | v1.2.1 → v1.2.2 | 2026-12-28 ～ 2027-01-10 | 12-29 前推送并 CI 绿；12-30 重打+prerelease+U3/U4；12-31 转正式并登记 released；01-08 完成 Q-21/24/06/25 与 W7 2h；01-10 发 v1.2.2 | U1–U8 全 PASS；安装卸载干净；W7 2h 通过；`verify-release` 0 失败 |
| C1 | v1.3.0 | 2027-01-11 ～ 2027-01-24 | 01-17 多会话四件套 + ConnectionState；01-21 清单签名实现；01-23 审计日志与写入确认；01-24 发版 | 四件套回归全绿；验签/审计用例通过 |
| C2 | v1.3.1 | 2027-01-25 ～ 2027-02-07 | 01-30 一键环回；02-03 首启向导；02-06 RTU mock + 可选虚拟串口 job；02-07 发版 | 一键环回实测通过；RTU 主 CI 稳定 |
| D | v1.3.2 | 2027-02-08 ～ 2027-02-21 | 02-14 取证包；02-18 趋势标注/游标；02-20 健康指标；02-21 发版 | 跨机还原通过；标注对齐；长时内存平稳 |
| E | v1.4.0 | 2027-02-22 ～ 2027-03-15 | 03-01 三通道更新演练；03-08 模板中心/向导/广播写 UI；03-12 Release 自动化；03-15 发版 | 三通道演练通过；自动化产出可上传草稿 |

> 每个批次若验收未过，优先顺延该批次，不把未验收内容并入下一批次。

## 4. 发布 SOP（阶段 A 起固定执行）

1. 提交（按主题拆分）→ 推送 → 确认 GitHub Actions 双目标 build + test 绿；检查安装版 `ProductVersion` 的 commit sha 指向最终提交。
2. 在最终提交上执行 `scripts\publish.ps1 -Installer`（清空 `publish/`、生成 Setup×2、Portable zip/7z、Source.zip、`update-manifest.json`、`SHA256SUMS.txt`、`RELEASE-COPY.txt`、登记 `released`）。
3. 执行 `scripts\verify-release.ps1`，必须 0 失败。
4. 创建 `v<版本>` prerelease，上传全部产物与 `update-manifest.json`、`SHA256SUMS.txt`、`RELEASE-COPY.txt`。
5. 用 prerelease 资产实测 U3/U4 与安装/卸载（含运行中实例关闭），复验 README 1:1 走查。
6. 转 latest 正式 Release；回填 `version.json.released`、CHANGELOG 日期与验收记录；Release Notes 合并自上次发布以来的全部版本条目。
7. 归档证据到 `docs/archive/acceptance/<批次>/`。

## 5. 固定质量门禁

1. 双目标 Release 构建 0 警告 0 错误；全量测试通过；缺陷关闭必须带回归用例（注释标注 Q 编号）。
2. README 快速上手 1:1 走查（net8/net6 各一次）；U 系列/新增 GUI 用例有截图或日志证据；Q 编号在 CHANGELOG/Release Notes 留痕，记录新增/重开/逃逸缺陷数。
3. 10 分钟高频环回 + 发版前 2 小时浸泡脚本无人值守跑完并输出单调性结论。
4. `version.ps1 validate` 通过；`publish.ps1 -Installer` 在最终提交上执行；`verify-release.ps1` 0 失败；Source.zip 不含 `.workbuddy`/`.box-agent`/`publish`/`bin`/`obj`/`docs/archive`。
5. 安装包在干净环境安装/升级/卸载（含运行中实例）；`SHA256SUMS.txt` 与 `update-manifest.json` 校验一致。
6. 证据归档并回填验收文档；`docs/dev/compatibility.md` 实机矩阵随批次更新。

## 6. 关键交付物说明

| 交付物 | 内容 | 产生阶段 |
|---|---|---|
| 源码与测试 | `src/`、`tests/`（含参数化回归用例）；CI 配置与 trx 归档 | 每批 |
| 发布产物 | `Setup/ModbusTool-v<版本>-Setup-net8.exe`、`Setup-...-net6.exe`；`Portable/...-fd|sc.zip|7z`；`Source.zip` | 每次发版 |
| 更新资产 | `update-manifest.json`（v1.3.0 起附签名）、`SHA256SUMS.txt`、`RELEASE-COPY.txt` | 每次发版 |
| 校验与发布脚本 | `scripts/verify-release.ps1`（已完成）、`scripts/qa-smoke.ps1`、`scripts/soak-test.ps1`、Release 自动化脚本（E） | A/B、E |
| 质量与验收 | `docs/dev/v1.2.1-quality-report.md`、`docs/dev/g1x-acceptance.md`、`docs/archive/acceptance/<批次>/` | 每批 |
| 设计文档 | `docs/dev/update-signing-design.md`（已完成）；审计日志/连接状态机设计随 C1 补充 | A、C1 |
| 用户文档 | `README.md`、`docs/user/manual.md`、`docs/help/*`、`docs/dev/build.md`、`docs/dev/compatibility.md`（含 USB-485 排查清单） | 随功能同步 |

## 7. 风险与应对

| 风险 | 等级 | 应对 |
|---|---|---|
| 网络/凭据不可用导致无法推送、CI 不绿、Release 资产无法上传 | 高 | 先本地 commit + `verify-release.ps1`；恢复网络后按 §4 顺序执行；U3/U4 以 prerelease 实测 |
| 脏工作树构建导致 `ProductVersion` 的 commit sha 指向旧提交 | 中 | 发布 SOP 第 1 步强制“最终提交后再重打”；`verify-release.ps1` 可后续加 sha 一致性检查 |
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
6. **Release 自动化**：A 阶段先完整演练发布 SOP 并写成 checklist，E 阶段再做脚本自动化。
7. **Q 编号留痕**：CHANGELOG/Release Notes 用 `(Q-xx)` 映射修复版本，每批次记录新增/重开/逃逸缺陷数。

## 9. “如果只做 5 件事”落实进度

| # | 事项 | 状态 |
|---|---|---|
| 1 | 提交未提交改动 + `ci.yml`，推送确认 CI 绿 | **部分完成**：已拆 3 个本地 commit（含 CI）；push 因网络重置失败，CI 未运行 |
| 2 | 统一 `SafeConfigLoader` 收口 Q-01/02/07/08 + 修 Q-03/04/05 + harness 转参数化测试 | **已完成**：新增 27 项/目标，346 项通过，运行实测通过 |
| 3 | 补 F2/Q-19 README 趋势前置步骤 | **已完成**：README 第 4 步内联，补充 `backups` 目录 |
| 4 | 用本机 ISCC 重打 1.2.1 全套 + `verify-release.ps1` + prerelease 顺序完成 U3/U4/安装卸载 | **部分完成**：全套已重打并校验通过；安装/卸载（含 Q-20 修复）实测通过；prerelease 上传与 U3/U4 因网络/认证受阻 |
| 5 | 为更新 manifest 签名做方案设计 | **已完成**：`docs/dev/update-signing-design.md` |
