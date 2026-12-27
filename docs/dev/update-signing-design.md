# 更新清单签名方案设计（v1.3.x 落地，G17 静默更新前置硬门禁）

- 关联：`docs/dev/v1.2.1-quality-report.md` Q-22、`docs/dev/iteration-plan-v1.3.md` 阶段 C1
- 状态：方案设计（本轮不实现代码）；实现排在 v1.3.0，先于 v1.4.0 静默下载替换
- 目标：即使 GitHub 账号、Release 资产、CDN 或 HTTPS CA 任一失陷，客户端也能识别被替换的 `update-manifest.json` 并拒绝更新

## 1. 威胁模型与现状缺口

当前 `UpdateService` 只做：HTTPS 强制 → 清单 JSON 校验 → 下载包 SHA256 与清单比对。哈希与清单走同一通道，攻击者若能改写 Release 资产（账号被盗、CDN 投毒、企业代理替换证书），可以同时替换安装包与清单中的 SHA256，校验形同虚设。

需要独立信任根：**签名私钥不进入发布通道与 CI**，客户端只内置公钥；清单被篡改、签名缺失或签名者不受信任时一律拒绝更新。

## 2. 方案选型

| 方案 | 结论 | 说明 |
|---|---|---|
| 清单内嵌 `signature` 字段，对“去掉 signature 后的规范化 JSON”签名 | 不推荐 | PowerShell（发布端）与 C#（客户端）的 JSON 规范化（属性顺序、转义、数字格式、换行）很难逐字节一致，易出现“签名端能签、客户端验不过”的隐蔽故障 |
| **分离签名资产 `update-manifest.json.sig`，对清单原始字节签名** | **采用** | 签名覆盖 `update-manifest.json` 的完整字节，无规范化歧义；客户端先取清单字节与 `.sig`，验签通过后再反序列化；发布端一条 `Sign` 命令即可 |
| 只签包哈希（清单不签） | 不推荐 | 包列表、下载 URL、版本号仍可被篡改（如替换成旧版本或恶意 URL） |
| 算法：Ed25519 | **首选** | 签名短（64 字节）、实现简单、无参数选择风险；.NET 6/8 BCL 暂无内置 Ed25519，需要引入一个小型审计过的实现（如 NSec/libsodium 绑定），或改选 BCL 内置的 ECDSA P-256 |
| 算法：ECDSA P-256 + SHA256 | 备选 | .NET 6/8 内置 `ECDsa`，零第三方依赖；代价是签名更长、实现细节更多。**待用户拍板**：优先 Ed25519（接受引入签名库）还是零依赖 ECDSA P-256 |

下文以 Ed25519 为主描述，算法字段保留可扩展性。

## 3. 签名资产格式

`update-manifest.json.sig`（UTF-8 JSON，独立上传到同一 Release）：

```json
{
  "algorithm": "Ed25519",
  "keyId": "2026-main",
  "signature": "<Base64(对 update-manifest.json 原始字节的签名)>"
}
```

- 清单本身保持 `schemaVersion: 1` 不变（降低对 v1.2.1 客户端的兼容影响）。
- 签名覆盖范围：`update-manifest.json` 的**完整原始字节**（不包含 `.sig` 自身）。
- `keyId` 用于密钥轮换与多公钥并存；客户端内置 `keyId → 公钥` 白名单。
- `.sig` 大小上限建议 4 KB；拒绝未知 `algorithm`、未知 `keyId`、非 Base64 或长度不符的签名。

## 4. 客户端校验流程（`UpdateService`）

1. 强制 `ManifestUrl` 为 HTTPS（现状保留）。
2. 派生签名地址：`ManifestUrl + ".sig"`（不信任清单内自报的签名地址，避免被引导到攻击者服务器）。
3. 下载清单原始字节（限制大小，如 ≤ 256 KB）与 `.sig`（限制 ≤ 4 KB）；两者都受超时与重定向策略约束（现有“HTTPS 不得跳 HTTP”规则同样适用）。
4. 解析 `.sig`，按 `keyId` 查找内置公钥；验签失败、签名缺失、keyId 未知、算法未知 → **拒绝更新**，返回可读错误：
   - 缺少签名：“更新清单缺少签名文件，无法验证来源。可能原因：发布资产不完整或清单被替换；建议：前往 GitHub Releases 手动下载并核对。”
   - 验签失败：“更新清单签名校验失败，已拒绝更新。可能原因：清单被篡改或签名密钥不匹配；建议：不要安装，前往 GitHub Releases 核对。”
5. 验签通过后，才按现有逻辑反序列化 `UpdateManifest`、校验字段、比较版本、下载包并校验 SHA256。
6. 下载包后仍保留 SHA256 校验（签名保证清单可信，SHA256 保证传输完整与本地文件一致）。
7. 失败分类接入现有 `UpdateFailureGuidance`（断网/证书/404 等），新增“签名校验失败”分类。

**强制策略**：v1.3.0 起客户端对更新检查**始终要求签名**（fail closed）；v1.2.1 及更早客户端不认识 `.sig`、仍按原逻辑工作（它们本就不验签，无法保护，但也不会被新客户端信任）。由于 v1.3.0 客户端强制验签，攻击者无法用“去掉 `.sig` 的旧清单”做降级绕过。

## 5. 公钥与私钥管理

- **公钥**：编译进 `src/ModbusTool.Update/UpdateTrust.cs`（`IReadOnlyDictionary<string, byte[]> TrustedKeys`），随源码公开，可被审计。
- **私钥**：离线保存（开发机受限目录或硬件密钥），**绝不提交仓库、绝不放 CI Secret 明文**；建议使用口令保护的密钥文件（`update-signing.key`，位于仓库外，路径通过环境变量 `MODBUS_UPDATE_SIGNING_KEY` 或脚本参数传入）。
- **签名命令**：新增 `scripts/sign-manifest.ps1`（或 `publish.ps1 -SigningKeyPath`）：
  - 读取 `publish/update-manifest.json` 原始字节 → 签名 → 写 `publish/update-manifest.json.sig`；
  - `publish.ps1` 在生成清单后调用；未提供私钥时**显式报错**（v1.3.0 起不再允许产出未签名清单用于正式发布）。
- **密钥轮换**：客户端同时内置当前与下一把公钥（两个 `keyId`）。轮换步骤：新密钥签一段时间 → 旧密钥仍被信任 → 新客户端版本移除旧公钥。`keyId` 格式 `YYYY-name`。
- **泄露处置**：发布安全公告 → 新版本客户端移除泄露公钥 → 更换签名密钥并重签清单；由于客户端只信任内置公钥，旧版本无法被远程吊销，因此私钥保管是最高优先级。

## 6. 发布与校验链路改动

| 环节 | 改动 |
|---|---|
| `scripts/publish.ps1` | 生成 `update-manifest.json` 后调用签名，产出 `update-manifest.json.sig`；把 `.sig` 加入 `SHA256SUMS.txt`；`RELEASE-COPY.txt` 增加“上传清单与签名文件”说明 |
| `scripts/verify-release.ps1` | 校验 `.sig` 存在、可解析、公钥验签通过、覆盖字节与 `update-manifest.json` 完全一致；将 `.sig` 纳入哈希清单与交付物清单 |
| `.github/RELEASE_TEMPLATE.md` | Release 上传清单增加 `update-manifest.json.sig`，并注明“缺少签名将导致 v1.3.0+ 客户端拒绝更新” |
| 文档 | README“检查更新”补充签名说明；`docs/dev/build.md` 增加签名密钥准备与签名步骤 |
| Setup 签名 | 同步评估 Authenticode（OV/EV 证书）：`signtool sign /fd SHA256 /tr <时间戳> /td SHA256` 签 `ModbusMaster.exe`、`ModbusSlave.exe`、Setup exe；先脚本化预留（`scripts/sign-binaries.ps1`），证书到位后启用，消除 SmartScreen“未知发布者” |

## 7. 测试计划（v1.3.0）

1. 签名/验签往返：固定测试密钥对签清单 → 客户端验签通过。
2. 篡改：改清单任一字节（版本、URL、哈希、空白）→ 验签失败并给出可读错误。
3. 错误密钥 / 未知 `keyId` / 未知算法 / 非 Base64 / 截断签名 → 全部拒绝。
4. 缺失 `.sig`（404）→ 拒绝更新，提示“缺少签名文件”，不进入下载流程。
5. 降级绕过：提供无 `.sig` 的旧版清单 → v1.3.0 客户端拒绝。
6. 密钥轮换：客户端同时信任新旧两把公钥，各自签名的清单均通过；移除旧公钥后旧签名被拒。
7. 现有检查/下载用例全部保持通过；`verify-release.ps1` 对缺失/错误签名失败。
8. 兼容性：v1.2.1 客户端面对带 `.sig` 的 Release 资产仍可正常检查更新（忽略 `.sig`）。

## 8. 实施顺序与风险

1. 引入算法实现（Ed25519 库或 ECDSA P-256）→ 2. `UpdateTrust` 与验签器 → 3. `UpdateService` 接入与错误引导 → 4. `publish.ps1`/`sign-manifest.ps1`/`verify-release.ps1` → 5. 单测与 `verify-release` 演练 → 6. 随 v1.3.0 发布并在 Release 上传 `.sig`。

| 风险 | 应对 |
|---|---|
| 私钥泄露或丢失 | 离线保存 + 受限目录 + 备份；泄露按 §5 处置 |
| 签名端与客户端实现不一致 | 签名覆盖原始字节，不做 JSON 规范化；固定测试向量入库 |
| 老版本客户端不验签 | 无法远程修复，通过 Release Notes 引导升级；v1.3.0 起强制 |
| 引入第三方签名库的供应链风险 | 选用维护活跃、体积小的库并锁定版本；或改用 BCL 内置 ECDSA P-256（待拍板） |
| 发布时漏传 `.sig` 导致更新不可用 | `verify-release.ps1` 强制校验 + Release checklist；失败提示可读并引导手动下载 |
