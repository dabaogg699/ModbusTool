# 更新清单签名方案设计（v1.3.x 落地，G17 静默更新前置硬门禁）

- 关联：`docs/dev/v1.2.1-quality-report.md` Q-22、`docs/dev/iteration-plan-v1.3.md` 阶段 C1
- 状态：方案设计（本轮不实现代码）；实现排在 v1.3.0，先于 v1.4.0 静默下载替换
- 目标：即使 GitHub 账号、Release 资产、CDN 或 HTTPS CA 任一失陷，客户端也能识别被替换的 `update-manifest.json` 并拒绝更新
- 算法决策：**ECDSA P-256 + SHA-256**（BCL 内置，零第三方依赖）

## 1. 威胁模型与现状缺口

当前 `UpdateService` 只做：HTTPS 强制 → 清单 JSON 校验 → 下载包 SHA256 与清单比对。哈希与清单走同一通道，攻击者若能改写 Release 资产（账号被盗、CDN 投毒、企业代理替换证书），可以同时替换安装包与清单中的 SHA256，校验形同虚设。

需要独立信任根：**签名私钥不进入发布通道与 CI**，客户端只内置公钥；清单被篡改、签名缺失或签名者不受信任时一律拒绝更新。

## 2. 方案选型

| 方案 | 结论 | 说明 |
|---|---|---|
| 清单内嵌 `signature` 字段，对“去掉 signature 后的规范化 JSON”签名 | 不推荐 | PowerShell（发布端）与 C#（客户端）的 JSON 规范化（属性顺序、转义、数字格式、换行）很难逐字节一致，易出现“签名端能签、客户端验不过”的隐蔽故障 |
| **分离签名资产 `update-manifest.json.sig`，对清单原始字节签名** | **采用** | 签名覆盖 `update-manifest.json` 的完整字节，无规范化歧义；客户端先取清单字节与 `.sig`，验签通过后再反序列化；发布端一条 `Sign` 命令即可 |
| 只签包哈希（清单不签） | 不推荐 | 包列表、下载 URL、版本号仍可被篡改（如替换成旧版本或恶意 URL） |
| 算法：Ed25519 | 不采用 | .NET 6/8 BCL 无内置支持（需 .NET 9+），引入 NSec/libsodium 会新增原生依赖与供应链审计成本；工业软件优先零依赖 |
| 算法：**ECDSA P-256 + SHA-256** | **选定** | `System.Security.Cryptography.ECDsa` 在 net6/net8 原生可用，零第三方依赖；私钥/公钥格式、签名格式与密钥派生全部由 BCL 提供，便于离线保管与审计 |

### 2.1 落地必须锁定的 6 个细节

1. **签名格式固定 IEEE P1363 `r||s`（64 字节）**：签名端使用 `DSASignatureFormat.IeeeP1363FixedFieldConcatenation`（`ECDsa.SignData(..., HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)`），验签端同样指定该格式，避免 DER 编码长度差异导致跨端验签失败。Base64 解码后必须恰好 64 字节，否则直接拒绝。
2. **算法与 keyId 严格白名单**：`.sig` 的 `algorithm` 只接受 `"ECDSA-P256-SHA256"`；未知算法、未知 `keyId`、非 Base64、长度不是 64 字节、JSON 多字段/缺字段一律拒绝（fail closed）。
3. **私钥口令保护 PKCS#8 离线保存**：私钥用 `ExportEncryptedPkcs8PrivateKey` 导出为口令保护的 PKCS#8（PBKDF2 + AES-256-CBC，BCL 默认参数），文件位于仓库外受限目录；口令通过交互输入或环境变量 `MODBUS_UPDATE_SIGNING_KEY_PASSWORD` 注入，**不写入仓库、不放进 CI Secret 明文**。公钥用 SubjectPublicKeyInfo（SPKI）Base64 编译进客户端。
4. **信任锚引导写入 SOP**：v1.3.0 是第一个验签版本，它自身仍由旧通道分发，无法自证。发布 v1.3.0 时必须带外分发（HTTPS 下载 + 在 Release Notes 与 README 公布 `SHA256SUMS.txt` 的 SHA256 供人工核对，条件允许时配合 Authenticode 代码签名）；从 v1.3.1 起才能通过已验签的更新链路建立信任传递。
5. **补“旧版本合法签名清单重放降级”测试**：攻击者用旧版本私钥签出的历史清单重放时，客户端因 `latest <= current` 不更新（`UpdateService` 现有严格大于判断）；必须用固定签名测试向量锁定该行为，避免未来重构成 `>=` 或允许降级。
6. **签名范围同时覆盖 `SHA256SUMS.txt`**：`update-manifest.json.sig` 只保护清单内的 4 个包，Source.zip 等其余资产的哈希仍在未签名的 `SHA256SUMS.txt` 里；发布端同时生成 `SHA256SUMS.txt.sig`（同一算法与私钥），`verify-release.ps1` 用内置公钥同时验签两份文件，客户端或人工校验下载资产时以签名后的 SUMS 为准。

### 2.2 大小上限对齐

`UpdateService.MaximumManifestBytes` 当前为 **1 MB**（1024 × 1024 字节），`.sig` 上限 4 KB。设计文档与实现统一按 1 MB 执行，不再写 256 KB。

## 3. 签名资产格式

`update-manifest.json.sig`（UTF-8 JSON，独立上传到同一 Release）：

```json
{
  "algorithm": "ECDSA-P256-SHA256",
  "keyId": "2026-main",
  "signature": "<Base64(64 字节 IEEE P1363 r||s)>"
}
```

`SHA256SUMS.txt.sig` 使用相同结构，签名为 `SHA256SUMS.txt` 的完整原始字节。

- 清单本身保持 `schemaVersion: 1` 不变（降低对 v1.2.1 客户端的兼容影响）。
- 签名覆盖范围：目标文件的**完整原始字节**（不包含 `.sig` 自身）。
- `keyId` 用于密钥轮换与多公钥并存；客户端内置 `keyId → 公钥` 白名单。
- `.sig` 大小上限 4 KB；拒绝未知 `algorithm`、未知 `keyId`、非 Base64 或长度不是 64 字节的签名。

## 4. 客户端校验流程（`UpdateService`）

1. 强制 `ManifestUrl` 为 HTTPS（现状保留）。
2. 派生签名地址：`ManifestUrl + ".sig"`（不信任清单内自报的签名地址，避免被引导到攻击者服务器）。
3. 下载清单原始字节（限制 ≤ 1 MB）与 `.sig`（限制 ≤ 4 KB）；两者都受超时与重定向策略约束（现有“HTTPS 不得跳 HTTP”规则同样适用）。
4. 解析 `.sig`，校验 `algorithm == "ECDSA-P256-SHA256"`，按 `keyId` 查找内置公钥；使用 `ECDsa.VerifyData(manifestBytes, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)` 验签；验签失败、签名缺失、keyId 未知、算法未知、签名长度不符 → **拒绝更新**，返回可读错误：
   - 缺少签名：“更新清单缺少签名文件，无法验证来源。可能原因：发布资产不完整或清单被替换；建议：前往 GitHub Releases 手动下载并核对。”
   - 验签失败：“更新清单签名校验失败，已拒绝更新。可能原因：清单被篡改或签名密钥不匹配；建议：不要安装，前往 GitHub Releases 核对。”
5. 验签通过后，才按现有逻辑反序列化 `UpdateManifest`、校验字段、比较版本、下载包并校验 SHA256。
6. 下载包后仍保留 SHA256 校验（签名保证清单可信，SHA256 保证传输完整与本地文件一致）。
7. 失败分类接入现有 `UpdateFailureGuidance`（断网/证书/404 等），新增“签名校验失败”分类。

**强制策略**：v1.3.0 起客户端对更新检查**始终要求签名**（fail closed）；v1.2.1 及更早客户端不认识 `.sig`、仍按原逻辑工作（它们本就不验签，无法保护，但也不会被新客户端信任）。由于 v1.3.0 客户端强制验签，攻击者无法用“去掉 `.sig` 的旧清单”做降级绕过；重放旧版本合法签名清单则因版本不大于当前而不触发更新。

## 5. 公钥与私钥管理

- **公钥**：编译进 `src/ModbusTool.Update/UpdateTrust.cs`（`IReadOnlyDictionary<string, string> TrustedPublicKeys`，值为 SPKI Base64），随源码公开，可被审计。
- **私钥**：离线保存（开发机受限目录或硬件密钥），**绝不提交仓库、绝不放 CI Secret 明文**；使用口令保护的 PKCS#8 文件（`update-signing.key`，位于仓库外，路径通过环境变量 `MODBUS_UPDATE_SIGNING_KEY` 或脚本参数传入）。
- **密钥生成**：`scripts/new-signing-key.ps1` 生成 ECDSA P-256 密钥对，导出加密 PKCS#8 私钥与 SPKI 公钥 Base64；公钥由人工审核后提交到 `UpdateTrust.cs`。
- **签名命令**：新增 `scripts/sign-manifest.ps1`（或 `publish.ps1 -SigningKeyPath`）：
  - 读取 `publish/update-manifest.json` 原始字节 → P1363 签名 → 写 `publish/update-manifest.json.sig`；
  - 读取 `publish/SHA256SUMS.txt` 原始字节 → 写 `publish/SHA256SUMS.txt.sig`；
  - `publish.ps1` 在生成清单与哈希后调用；未提供私钥时**显式报错**（v1.3.0 起不再允许产出未签名清单用于正式发布）。
- **密钥轮换**：客户端同时内置当前与下一把公钥（两个 `keyId`）。轮换步骤：新密钥签一段时间 → 旧密钥仍被信任 → 新客户端版本移除旧公钥。`keyId` 格式 `YYYY-name`。
- **泄露处置**：发布安全公告 → 新版本客户端移除泄露公钥 → 更换签名密钥并重签清单；由于客户端只信任内置公钥，旧版本无法被远程吊销，因此私钥保管是最高优先级。

## 6. 发布与校验链路改动

| 环节 | 改动 |
|---|---|
| `scripts/publish.ps1` | 生成 `update-manifest.json` 与 `SHA256SUMS.txt` 后调用签名，产出 `update-manifest.json.sig` 与 `SHA256SUMS.txt.sig`；把 `.sig` 加入 `SHA256SUMS.txt` 与上传资产清单；`RELEASE-COPY.txt` 明确上传集合 |
| `scripts/verify-release.ps1` | 校验两份 `.sig` 存在、可解析、算法为 `ECDSA-P256-SHA256`、64 字节 P1363、内置公钥验签通过、覆盖字节与目标文件完全一致；将 `.sig` 纳入哈希清单与交付物清单 |
| `.github/RELEASE_TEMPLATE.md` | Release 上传清单增加 `update-manifest.json.sig`、`SHA256SUMS.txt.sig`，并注明“缺少签名将导致 v1.3.0+ 客户端拒绝更新” |
| 文档 | README“检查更新”补充签名说明；`docs/dev/build.md` 增加签名密钥准备与签名步骤；v1.3.0 发布说明写明信任锚引导核对方法 |
| Setup 签名 | 同步评估 Authenticode（OV/EV 证书）：`signtool sign /fd SHA256 /tr <时间戳> /td SHA256` 签 `ModbusMaster.exe`、`ModbusSlave.exe`、Setup exe；先脚本化预留（`scripts/sign-binaries.ps1`），证书到位后启用，消除 SmartScreen“未知发布者” |

## 7. 测试计划（v1.3.0）

1. 签名/验签往返：固定测试密钥对签清单与 SUMS → 客户端/校验脚本验签通过。
2. 篡改：改清单或 SUMS 任一字节（版本、URL、哈希、空白）→ 验签失败并给出可读错误。
3. 格式与白名单：DER 编码签名（非 64 字节 P1363）、截断/加长签名、错误密钥、未知 `keyId`、未知算法、非 Base64、缺失字段 → 全部拒绝。
4. 缺失 `.sig`（404）→ 拒绝更新，提示“缺少签名文件”，不进入下载流程。
5. 降级绕过：提供无 `.sig` 的旧版清单 → v1.3.0 客户端拒绝。
6. **旧版本合法签名重放**：用测试私钥签出 `1.1.0` 清单，当前版本 `1.2.1` → 验签通过但 `UpdateAvailable=false`（锁定严格大于比较）。
7. 密钥轮换：客户端同时信任新旧两把公钥，各自签名的清单均通过；移除旧公钥后旧签名被拒。
8. 现有检查/下载用例全部保持通过；`verify-release.ps1` 对缺失/错误/非 P1363 签名失败。
9. 兼容性：v1.2.1 客户端面对带 `.sig` 的 Release 资产仍可正常检查更新（忽略 `.sig`）。

## 8. 实施顺序与风险

1. 密钥生成/导入工具（加密 PKCS#8 + SPKI）→ 2. `UpdateTrust` 与 ECDSA P-256 验签器（固定 P1363）→ 3. `UpdateService` 接入与错误引导 → 4. `publish.ps1`/`sign-manifest.ps1`/`verify-release.ps1`（清单 + SUMS 双签名）→ 5. 单测与 `verify-release` 演练 → 6. 随 v1.3.0 发布，按信任锚引导说明带外核对并在 Release 上传 `.sig`。

| 风险 | 应对 |
|---|---|
| 私钥泄露或丢失 | 离线保存 + 口令保护 PKCS#8 + 受限目录 + 备份；泄露按 §5 处置 |
| 签名端与客户端实现不一致 | 签名覆盖原始字节，不做 JSON 规范化；固定 P1363 64 字节格式；固定测试向量入库 |
| 老版本客户端不验签 | 无法远程修复，通过 Release Notes 引导升级；v1.3.0 起强制 |
| 首个验签版本被替换（信任锚引导） | v1.3.0 带外核对 SHA256SUMS 哈希 + Authenticode；v1.3.1 起走签名更新链 |
| SUMS 被替换影响非清单资产 | 同时签名 `SHA256SUMS.txt`（`SHA256SUMS.txt.sig`），verify 与人工核对均以签名 SUMS 为准 |
| 发布时漏传 `.sig` 导致更新不可用 | `verify-release.ps1` 强制校验 + Release checklist；失败提示可读并引导手动下载 |
