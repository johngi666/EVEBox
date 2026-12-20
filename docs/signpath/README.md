# EVE BOX Glass 代码签名申请（SignPath Foundation）操作清单

SignPath Foundation 给开源项目免费做代码签名（证书签发给 SignPath Foundation，不是签给你个人）。
申请本身必须用**你的 GitHub 账号**登录并提交，别人没法代填；下面这些仓库侧的东西已经准备好了：

| 文件 | 作用 |
|---|---|
| `README.md` / `README.en.md` 的 **Code signing policy** 段 | SignPath 条款要求的项目主页声明（含指定英文句子、团队角色、隐私说明） |
| `.github/workflows/sign-glass.yml` | 构建（产物重命名为 `EVE BOX.exe`）→ 上传未签名产物 → 提交 SignPath → 校验签名 → 上传已签名产物（可选建 Release） |
| `docs/signpath/artifact-configuration.xml` | 粘贴到 SignPath 后台的 Artifact Configuration（含元数据限制） |
| `docs/signpath/apply-answers.md` | 申请表的英文答案，直接复制 |

## 一、你能做的（只差登录点几下）

1. **打开 https://signpath.org/apply**，用 GitHub 账号 `johngi666` 登录（如果要求）。
2. 按 `docs/signpath/apply-answers.md` 逐项填写 / 粘贴。
3. 提交后等 SignPath 人工审核（可能几天到几周；项目较新、星标少，也有被拒的可能，见文末）。
4. 审核期间确认 GitHub 账号已开 **2FA**（条款要求 GitHub 和 SignPath 都开）。

## 二、通过之后的 SignPath 后台配置（一次性）

登录 https://app.signpath.io ：

1. 确认 Organization（SignPath Foundation 已为开源项目建好）；在组织设置里添加/关联
   Trusted Build System **GitHub.com**。
2. 新建 Project：
   - slug 建议 `eve-box`
   - 关联仓库 `johngi666/EVEBox`
   - Trusted Build System 选 GitHub.com
3. Artifact Configurations → 新建：
   - slug 建议 `glass-exe`
   - 粘贴 `docs/signpath/artifact-configuration.xml` 的内容
   - 设为默认配置
4. Signing Policies → 新建：
   - slug 建议 `release-signing`
   - Trusted Build System 选 GitHub.com
   - 关联刚建的 artifact configuration
   - 勾选/设置为**每次签名需手动批准**（Manual approval）
   - 如需更严可加 policy 限制仓库/分支
5. 创建 API Token（权限选 submitter）→ 复制保存（只显示一次）。
6. （推荐）安装 SignPath GitHub App：https://github.com/apps/signpath ，给 EVEBox 仓库授权（审计用）。
7. 去 GitHub 仓库 **Settings → Secrets and variables → Actions**：
   - Secrets 新增 `SIGNPATH_API_TOKEN`
   - Variables 新增：
     - `SIGNPATH_ORGANIZATION_ID`（SignPath 组织 ID）
     - `SIGNPATH_PROJECT_SLUG` = `eve-box`
     - `SIGNPATH_SIGNING_POLICY_SLUG` = `release-signing`

## 三、以后每次发版签名

1. GitHub 仓库 Actions → **Sign EVE BOX Glass** → Run workflow
   - 需要建 Release 时填 `release_tag`（如 `v6.21`），不填就只产出签名 exe 的 artifact
2. 工作流跑到"提交 SignPath 签名请求"后会停在等待状态：
   打开 SignPath → Signing Requests → 找到该请求 → **Approve**
3. 工作流继续：校验签名 → 上传已签名 artifact →（填了 release_tag）自动创建/更新 GitHub Release
4. 发版页面写一句：
   `Free code signing provided by SignPath.io, certificate by SignPath Foundation.`
   并附上 `SHA256SUMS.txt`。

## 四、如果申请被拒 / 想更快

SignPath Foundation 会看项目知名度和下载量；本仓库目前星标和发布下载量不大，存在被拒的可能。
被拒的话可考虑（按性价比）：
- Certum Open Source Code Signing（约 €70/年，个人可申请，开源项目）；
- 国内 OV 代码签名证书（约 ¥1000–2000+/年，SmartScreen 信誉需累积）；
- EV 证书（约 ¥3000+/年，立即生效，最贵）。

## 五、注意事项

- 签名后仍要在发版说明里写明签名信息；不要对任何第三方程序代签。
- 每次发版都要在 SignPath 手动批准，且必须由本仓库的 workflow 构建（不能用本地 exe 提交）。
- Exe 的版本元数据（产品名、产品版本、文件版本、公司、版权）已补齐，修改版本号时
  `EVEBoxGlass.csproj` 的 `<Version>`/`<FileVersion>`/`<InformationalVersion>` 要与 artifact
  configuration 的参数一致（已通过工作流传参自动带出）。

## 进度记录

- **2026-12-20 22:33**：SignPath Foundation 申请已通过 https://signpath.org/apply 的 HubSpot 表单提交成功
  （浏览器显示 "Form submitted — Thank you, we'll be in touch soon."）。
  - 提交方式：QQ 浏览器 + reCAPTCHA 人工验证（"cars" 图片题）
  - 提交人：johngi666 / 醉晚月 / 793447240@qq.com
  - 项目：EVE BOX；仓库 https://github.com/johngi666/EVEBox（main，v6.21 玻璃版）
  - 申请类别：Gaming；Build System：GitHub Actions；Maintainer Type：Individual maintainer(s)
  - 申请渠道：AI / LLM tools（DeepSeek AI assistant 推荐）
  - 提交前已给 GitHub v6.19 Release 页面补上 SignPath 代码签名策略声明
- 等待 SignPath 人工审核（可能几天到几周；留意邮箱 793447240@qq.com 的通知；也可能要求补充信息）。
- 审核通过后要做的：
  1. 登录 https://app.signpath.io ，按本文件「二、通过之后的 SignPath 后台配置」完成：Trusted Build System GitHub.com、
     Project（slug 建议 eve-box）、Artifact Configuration（docs/signpath/artifact-configuration.xml，slug glass-exe）、
     Signing Policy（slug release-signing，手动审批）、API Token、SignPath GitHub App。
  2. GitHub 仓库 Settings → Secrets and variables → Actions：Secrets 加 SIGNPATH_API_TOKEN；Variables 加
     SIGNPATH_ORGANIZATION_ID / SIGNPATH_PROJECT_SLUG / SIGNPATH_SIGNING_POLICY_SLUG。
  3. Actions 运行 "Sign EVE BOX Glass"，在 SignPath 页面批准签名请求；工作流会产出已签名的 EVE BOX.exe 并生成 SHA256。
  4. 创建 v6.21 Release（GitHub 与 Gitee），Release 页面写明：
     "Free code signing provided by SignPath.io, certificate by SignPath Foundation."，并附 SHA256SUMS.txt。
- 2026-12-20 提交后已停用每 30 分钟的 SignPath 连通性检测定时任务（避免重复提交申请）。

## 结果

- **2026-12-21**：SignPath Foundation 申请未通过，签名计划停止；项目继续以未签名版发布。
  误报原因与处理方式见 `EVEBoxGlass/README.md` 的「杀毒软件误报与代码签名」。
  本目录与 `.github/workflows/sign-glass.yml` 仅作留档（工作流不再使用）。
