# 当前接口全景：使用流程、边界条件与实现逻辑

> 依据当前仓库**工作区代码**（包含未提交改动：旧版无校前缀控制器已删除，仅保留 `/v2/...` 接口）整理，时间 2026-12-30。
> [V2 合同第 8 节](multi-school/m3-api-contract.md) 记录旧入口下线和运维边界。当前业务入口为 `/v2/s/{slug}/...`、`/v2/account`、`/v2/auth`、`/v2/schools`、`/v2/platform/...`。

---

## 一、整体链路与通用约定

### 1.1 请求管线（`Program.cs`）

1. `UseForwardedHeaders()`：信任 `X-Forwarded-For/Proto`（清空 KnownProxies/KnownNetworks）。\
2. `GlobalExceptionMiddleware`：统一异常 → `ApiResponse` + `X-Request-ID`；只记录查询参数名，不记录值。\
3. `RateLimitMiddleware`（**仅非 Development 生效**）：IP 黑名单 → 返回 429 + `ApiResponse`（`IpBlacklisted`）；限流 → `X-RateLimit-*` 头，超限返回 429 + `ApiResponse`，带 `Retry-After`。\
4. 安全响应头（CSP、X-Frame-Options、nosniff 等；非开发环境加 HSTS）。\
5. 启动时 `SchoolSchema.EnsureReadyAsync`：仅空数据库自动安装；已有库结构/迁移不符则拒绝启动。空库会为 xauat 播种初始管理员（仅 `USER=用户名,密码` 或 Development 默认 `root/123456`）和 6 个默认标签。\
6. `UseResponseCompression()`、`UseStaticFiles()`、`UseSession()`、`UseRouting()`、`UseCors()`。\
7. `UseSchoolResolution()`：**在认证之前**按路由 slug 解析学校（见 1.2）。\
8. `UseAuthentication()` / `UseAuthorization()`：JWT 验签后再由 `SchoolSessionAuthentication.ValidateAsync` 核对 Redis 会话 + 数据库状态，并重建 Claims（不信任令牌内身份/角色）。\
9. `DataMaskingMiddleware`、`RequestMetricsMiddleware`、`UseHttpMetrics()`，最后 `MapControllers()`。\
10. 非控制器端点：`/api/health`、`/api/metrics`；开发环境 `/openapi`、`/scalar`。

### 1.2 路由与学校上下文

- 校内接口统一前缀：`/v2/s/{slug}/...`，控制器标 `[SchoolRoute]`；`/v2/s/{slug}/admin-invitations/*` 额外标 `[SchoolRoute(AllowDraft = true)]`。\
- `SchoolResolutionMiddleware`：
  - 只从路由 `slug` 查 `schools`（`SchoolDirectory`），请求头/体/查询参数中的学校一概忽略，无默认校。
  - `Pilot` / `Active`：绑定 `SchoolContext`，再做校级配额检查（默认 6000 次/分钟，可由学校 `RequestLimitPerMinute` 覆盖；超限 429 `TooManyRequests` + `Retry-After: 60`）。\
  - `Draft` 且 `AllowDraft=true`：放行（目前仅管理员邀请接口）。\
  - `Suspended`：`403 / 5101 SchoolSuspended`。\
  - 未知 / `Draft`(非 AllowDraft) / `Archived`：统一 `404 / 5100 SchoolNotFound`。\
  - 成功解析后会按学校/控制器动作/状态码记录流量指标（含 5 分钟内存告警计数）。\
- 平台路由：`[PlatformRoute]`（`/v2/schools`、`/v2/auth/*`、`/v2/account`、`/v2/platform/*`），不绑定学校。\
- 所有校内数据查询由 `MarketContext` 全局过滤器强制带 `SchoolId`，无学校上下文直接抛错，不会退化为全库查询。

### 1.3 三种会话（互不继承）

| 会话种类 | 获取方式 | 可用范围 |
|---|---|---|
| `School` | `/v2/s/{slug}/Auth/*`（登录/验证码/OAuth 兑换/入校确认） | 仅该校业务接口；`/v2/account/*` 也接受学校会话办本人账号事务 |
| `Account` | `POST /v2/account/login` | 本人账号、转校、申诉 |
| `Platform` | `POST /v2/platform/auth/login` | 平台管理接口；不包含任何校内读取权限 |

- JWT 验签：RSA 密钥按 `kid` 动态解析（支持轮换）、校验 issuer/audience/lifetime（ClockSkew 1 分钟）。\
- **每次请求都复核**：
  - 从 Redis 读取 `mo:v2:session:{sid}` 的会话快照，令牌中的 `acv` 不得大于服务端快照代次；除 `acv` 外其余描述符必须与 Redis 中完全一致（随后以 Redis 的 `acv` 为准，以支持“改密保留当前会话”）。\
  - `School` 会话还要求：数据库里账号 Active、学校 `Active/Pilot`、成员 `Active` 且 `MemberId` 一致、`AccountVersion`/`AccessVersion`/`SchoolEpoch` 全部一致。\
  - `Account` 会话：账号 Active 且 `AccountVersion` 一致。\
  - `Platform` 会话：账号 Active、`AccountVersion` 一致且当前仍有平台角色。\
  - Redis 不可用或异常：该请求视为未认证（需认证处返回 401/403 等）；绝不降级为“只验签名”。\
- 会话刷新：`refreshToken = "{sessionId}.{64位hex}"`，Redis 中存其 SHA-256；必须同会话种类、同学校、同 `deviceType`（Web/Mobile/Desktop，默认 Web），且数据库当前状态仍有效；Lua 脚本原子校验刷新令牌摘要 + 账号代次后轮换，**同一刷新令牌最多成功一次**。失败 401 `RefreshTokenInvalid`；Redis 故障 503 `CacheUnavailable`。\
- 设备类型影响刷新有效期：默认 Web 72h、Mobile/Desktop 720h（环境变量可覆盖）；访问令牌默认 20 分钟。\
- 登出：删除 Redis 会话键；Redis 删除失败返回 503 而非假装成功。

### 1.4 响应与错误

- 统一响应体：`{ code, errorCode, errorName, message, detail, data, requestId, timestamp }`。\
- 模型绑定/DataAnnotations 失败：`400 / 1003 ParameterValidationFailed`，`message` 取第一条错误，`detail` 多条用 `；` 拼接。\
- 业务异常由 `GlobalExceptionMiddleware` 按异常类映射 HTTP 状态与 `errorCode`；`SchoolFailure` 统一由 `SchoolFailureMapper` 映射（如 `SlugTaken→409 ResourceAlreadyExists`、`VersionConflict/IdempotencyConflict→409 5107`、`InvalidTransition→409 5108`、`LastAdmin→409 5109`、`PreconditionFailed→409 5110`、`BoundElsewhere→409 5104`、`ContactUnclaimed→409 2013` 等）。\
- 受保护接口的 JWT 质询返回 401 和 `WWW-Authenticate` 头，授权不足返回 403，均使用 `ApiResponse`。\
- 时间统一 UTC；新版分页 `{ items, total, page, pageSize }`，旧 Service 返回的分页在控制器里转换成 `SchoolPage`。\
- 常见枚举约定：学校/成员/转校/申诉/事件等为字符串；`NotificationType`、`ReportTargetType/Reason/Status` 为数字。

### 1.5 访问身份模型（`SchoolViewerResolver` / `SchoolAccess`）

- 身份从数据库计算，不采信令牌内角色：
  - 未登录 / 无学校声明 / 账号成员记录失效 → `Guest`
  - 已登录但 `school_id` 是另一所学校 → `ForeignMember`
  - 本校 Active 成员且账号 Active → `Member`（角色 Member / Moderator / SchoolAdmin；`CanModerate = Moderator|SchoolAdmin`）
- 表“未登录或会话失效”访问所需权限接口 → 401；“已登录其他学校” → 403 `5102`；具体对象不可见 → 404。
- 可读策略：`CanRead(school, viewer) = viewer.IsMember || (学校为 Active/Pilot 且 ReadPolicy=Public)`；外校成员等同游客。\
- 内容可见性：
  - `ListedPosts`：仅 `IsReview=true`；当前为本校成员时排除与该成员任一方向存在屏蔽关系的作者；游客/外校不过滤屏蔽。
  - `VisiblePosts`：不可读学校则空；Moderator 可见本校全部；成员可见已审 + 自己的待审；游客/外校仅已审。
  - `VisibleComments`：不可读学校则空；Moderator 全部；成员可见 `(评论已审 || 自己发的) && (所属帖已审 || 自己发的帖)`；游客仅评论与所属帖都过审。
- `BeginGuardedWriteAsync()`：所有校内写入/关键批量更新在事务内对学校（共享锁）、账号、成员行加锁并复核学校仍运营、学校代次、账号 Active/代次、成员 Active/访问代次；与停校、撤权、转校串行裁决，旧请求提交失败。SQLite 下依赖写事务串行。

### 1.6 限流与配额（非 Development）

- 路由策略（`RateLimitConfig`）：全局默认令牌桶（突发 100，稳态 120/分）；`/v2/s/*/auth/*`、`/v2/auth/*`、`/v2/account/*`、`/v2/platform/auth/*`、`/v2/s/*/admin-invitations/*` 滑动窗口 30/分；`/v2/s/*/auth/register` 固定窗口 10/4 分钟；`/v2/s/*/file/upload*` 10/分。
- 校级配额：每校每分钟请求数（默认 6000）；上传另算：每成员每小时默认 60 次、每校每日默认 5000 张（平台可按校配置 `RequestLimitPerMinute` / `UploadLimitPerDay`，0 表示恢复默认）；Redis 不可用时降级到本实例计数。
- 验证码/密码尝试：验证码发送 60 秒节流（同 scope+scene+收件人摘要）；验证码最多错 5 次即销毁流程；登录态改密尝试 5 分钟内超过 5 次返回 429。

---

## 二、典型使用流程

1. **进入学校**：`GET /v2/schools`（仅 Active）或直接深链 `/v2/s/{slug}/info`（Pilot 也可读取非敏感说明，用于菜单显隐）。\
2. **身份验证（三种方式）**
   - 密码注册：`POST /v2/s/{slug}/Auth/register`（发验证码）→ `register/verify` → 得到 `AuthOutcome`。
   - 密码/验证码登录：`login` 或 `send-login-code` → `login-by-code` → `AuthOutcome`。
   - OAuth：`GET /v2/s/{slug}/Auth/external-login?provider&returnUrl&deviceType&codeChallenge` → 第三方 → 回调跳回携带 `school` + `authCode`（或 `error/errorCode`）→ `POST /v2/s/{slug}/Auth/exchange`（提交 `codeVerifier`）→ `AuthOutcome`。
   - 平台能力接口（匿名）：`/v2/auth/captcha-challenge`、`/v2/auth/verify-captcha`、`/v2/auth/external-providers`。
3. **入校判定（`AuthOutcome.status`）**
   - 已有本校有效成员：返回 `Authenticated` + 学校会话 `tokens` + `memberId`。
   - 账号当前绑定其他学校：返回 `BoundElsewhere`，仅带 `currentSchool {slug,name}`，无 token；用户需走转校流程。
   - 尚未有成员：返回 `EnrollmentRequired` + 15 分钟 `ticket` + `joinPolicy`；再调用 `POST /v2/s/{slug}/memberships/confirm { ticket, inviteCode?, reason?, deviceType }`。直接准入成功后签发会话。已有待审或被拒申请时，登录返回 `ReviewPending` 或 `ReviewRejected` 和新 ticket。
4. **校内使用**：携带 `Authorization: Bearer <accessToken>`；个人资料/标签/成员/搜索/发帖 → 待审（先审后发时）→ AI/敏感词/人工审核 → 通过后公开 → 评论/点赞点踩/关注/屏蔽/举报 → 通知/推送。\
5. **附件**：`File/upload/ticket`（10 分钟、最多 9 张）→ `File/upload`（`X-Upload-Ticket` 头）或 `upload/presign` + `upload/confirm` → 2 小时内在帖子/评论/头像中引用；读取 `GET /v2/s/{slug}/File/{id}`（可选 `?variant=thumbnail`）；未引用可 `DELETE /File/{id}` 提前放弃。\
6. **账号与跨校**：`/v2/account` 统一管理密码、联系方式、第三方绑定、转校申请、离校、申诉；即使学校停用/成员被冻结仍可登录平台账号入口办理。\
7. **平台运营**：`/v2/platform/auth/login` → `/v2/platform/schools` 建校 → `initialize`（模板+存储探针）→ `admin-invitations` 发邀请 → 首位管理员 `/v2/s/{slug}/admin-invitations/accept` → `pilot` → `activate`；运行期可暂停/恢复/归档学校、暂停投递、重排失败事件、查看运行报告与审计。\
8. **后台任务**：持久事件（`school_events`）驱动 AI 审核、互动最终态落库（点赞/点踩）、评论回复通知、每日热榜、推送/邮件外发；附件清理后台任务回收过期临时/孤儿附件。每条事件在独立学校作用域执行并复核目标归属、可见性、成员状态与功能开关，跨校/非法载荷进入隔离（Quarantined）。

---

## 三、接口逐项说明与边界条件

> 标记说明：`成员`=本校 Active 成员；`审核员`=Moderator/SchoolAdmin；`管理员`=SchoolAdmin；`账号会话`=Account 或 School 会话；`平台管理员`=PlatformAdmin；`平台只读`=PlatformAdmin/PlatformAuditor。

### 3.1 公共与认证

#### `GET /v2/schools`（匿名）
- 返回仅 `Status=Active` 的学校列表，字段：`slug,name,description,region,logoUrl,joinPolicy,readPolicy`；按名称排序。Draft/Pilot/Suspended/Archived 不出现。

#### 学校内认证（前缀 `/v2/s/{slug}/Auth`，受学校解析中间件约束：Pilot/Active 可进入，Suspended 403，其他 404）

| 接口 | 请求 | 身份 | 逻辑与边界 |
|---|---|---|---|
| `POST register` | `{account,password(6-128),name, captchaToken?}` | 匿名 | 收件人必须是合法邮箱或 6–20 位纯数字/加号手机号（`ParameterFormatError` 400）；LuckyVerify 场景直接走外部发码，否则必须通过滑块/验证码；同校同场景同收件人 60 秒内重复发码 429；发送 6 位码（15 分钟有效，错 5 次销毁流程）；`name`/密码摘要暂存流程；邮件/短信发送失败且非静默时 503 `ExternalServiceFailed`；返回 `{flowId}`。 |
| `POST register/verify` | `{flowId,account,code,deviceType?}` | 匿名 | 按学校+场景+收件人核对并原子销毁流程；失败 401 `VerificationCodeInvalid`；成功后按“已验证邮箱/手机号”匹配账号并生成 `AuthOutcome`。密码注册不会直接签发会话（未入校则返回 ticket）。 |
| `POST send-login-code` | `{account, captchaToken?}` | 匿名 | 同上发码流程，仅存场景为 login。 |
| `POST login-by-code` | 同上 verify | 匿名 | 成功按已验证邮箱/手机号走 `ResolveAsync`。 |
| `POST login` | `{account,password,deviceType?}` | 匿名 | 平台范围内按联系方式找账号（已验证持有人优先，多个持有人按无结果处理）；恒定执行一次哈希比较；账号不存在/密码错 401 `InvalidCredentials`；被禁用 403 `AccountDisabled`；成功后 `ResolveAsync`。 |
| `POST exchange` | `{code,codeVerifier,deviceType?}` | 匿名 | 取出学校作用域内一次性 OAuth 结果（2 分钟）；不存在/已用/学校不符/缺少 proof → 401 `OAuthCodeInvalid`；PKCE S256 校验失败一次即作废；若第三方身份不匹配、但“未验证邮箱”落到已有账号 → 409 `OAuthAccountNotLinked`（不按邮箱合并）；否则 `ResolveAsync`。 |
| `POST refresh` | `{refreshToken(≤256), deviceType?}` | 匿名 | 必须为该校 `School` 会话、同设备；校验失败 401；Redis 故障 503。 |
| `POST logout` | 无 | 本校成员 | 先要求本校有效成员，再删除当前 `sid` 会话。 |
| `GET me` | — | 本校成员 | 返回 `{schoolSlug,memberId,role}`。 |
| `GET external-login` | 查询 `provider, codeChallenge, returnUrl=/, deviceType=Web` | 匿名 | 学校中间件已放行 Pilot/Active；provider 别名标准化且必须已启用（否则 400 `OAuthProviderNotSupported`）；`returnUrl` 必须在允许来源（同源相对路径、`marketours://`、或 `OAUTH_RETURN_ORIGINS` 配置来源；拒绝 `//`、控制字符、反斜杠）；`codeChallenge` 必须是 base64url 43 位；清理 OAuth cookie 后写 15 分钟一次性 state（含学校、用途 login、provider、returnUrl、device、codeChallenge）并 Challenge 对应 scheme。 |

**`AuthOutcome` 规则（`ResolveAsync`）**
- 账户匹配优先级：已验证邮箱/手机号 / 第三方（命名空间+Subject） / 账号 ID（密码、已登录）；若匹配到的账号 `IsActive=false` → 403 `AccountDisabled`。
- 有当前学校（非 Left 成员）：
  - 是本校 → 签发 School 会话并返回 `Authenticated + memberId`；`IssueSchoolAsync` 还会校验成员状态（冻结 403 `MemberSuspended`）、学校运营状态、各代次。
  - 是其他学校 → `BoundElsewhere`（只返回原学校 slug/name）。
- 无当前绑定/非成员 → 生成 15 分钟一次性 ticket（绑定学校、场景、proof、账号代次；不存明文凭据），返回 `EnrollmentRequired + ticket + joinPolicy`。ticket 不能访问业务。

#### 外部回调（`/v2/auth`，PlatformRoute）

- `GET /v2/auth/external-bind?intent=`\
  - 一次性取出 `BindIntent` 状态（15 分钟，含 AccountId、SessionId、Provider、ReturnUrl、CodeChallenge）；无效/已用 401 `OAuthCodeInvalid`；写入新 `Bind` 状态并 Challenge，不暴露新插件。
- `GET /v2/auth/external-callback`\
  - 读取 Cookie 认证结果后立刻 SignOut；state 一次性消费；要求认证成功、state 用途为 Login/Bind、provider 与 state 一致，否则 401 `OAuthCodeInvalid`。\
  - **Bind 分支**：复核发起会话仍有效（`IsActiveAsync`，Redis 异常 503）；生成 5 分钟一次性 `bindCode`（不写绑定，不落明文）；重定向 `returnUrl?bindCode=...&provider=...`。\
  - **Login 分支**：按 state 学校查目录（不存在 404/5100）；写 2 分钟一次性 OAuth 结果并计算邮箱是否已验证（GitHub 视为已验证；其他平台须 `email_verified=true`）；重定向 `returnUrl?school={slug}&authCode=...`。\
  - 业务/流程异常被捕获并重定向 `returnUrl?error=...&errorCode=...`（不抛 JSON）；state 已被消费，重试需重新发起。

#### 平台认证能力（`/v2/auth`，匿名）

- `GET /v2/auth/captcha-challenge?scene&channel=`：若配置 LuckyVerify 且 `scene/channel` 命中外部场景则返回外部挑战，否则本地图形/滑块挑战；`Cache-Control: no-store`。\
- `POST /v2/auth/verify-captcha`：`{scene?,channel?, token(必填), x(0-300)}` → 返回验证通过后的 captcha token（用于注册等接口）；失败 401 `VerificationCodeInvalid`。\
- `GET /v2/auth/external-providers`：已启用配置与已注册认证 scheme 的交集，按默认顺序 `[Ours, Google, GitHub, Weixin]`。

#### 入校确认与管理员邀请

- 平台新建学校可选「直接进入」`Open`、「审核或邀请」`InviteOrReview`、「只能邀请」`Invite`（默认）。原有其他策略的学校可保留原设置。内测期仅凭邀请加入，关闭准入时仍拒绝普通入校。
- `POST /v2/s/{slug}/memberships/confirm`（匿名+入校凭证）：`{ticket, inviteCode?, reason?, deviceType?}`。\
  - ticket 不存在/非 ticket 场景/学校不符 → 401 `RegistrationSessionExpired`；ticket 记录账号代次与当前账号代次不符 → 401 同码。\
  - `EnrollAsync` 事务+锁：请求幂等键为 `enroll:{ticket}`（同一 ticket 重复确认返回同一成员且不重复核销邀请；同 ticket 不同邀请码/参数 → 409 `VersionConflict`）。\
  - 学校必须运营中（`Draft` 仅 `AcceptAdminInvitation` 例外）；账号禁用 403；当前绑定别校 409 `BoundToOtherSchool`；本校成员直接返回不耗邀请；被本校冻结 403 `MemberSuspended`。\
  - 准入（`AdmitAsync`）：管理员邀请只能由本次验证过的受邀邮箱使用且须定向（RecipientDigest 非空）；普通流程 `Closed` 拒绝 403；带邀请码走 Member 邀请；`Pilot` 学校（非 Active）无邀请一律 403 `SchoolEligibilityRequired`；`Open` 直接通过；`InviteOrReview` 在 Active 时允许无码申请；`VerifiedDomain` 邮箱域精确匹配；`CampusSSO` 第三方命名空间匹配；否则 403。邀请不区分失败原因统一 `InvitationInvalid`（403），条件核销 `UsedCount < MaxUses`。\
  - 建账号：`AccountId` 存在但账号不存在 → 403 `AccessRevoked`；第三方首登邮箱已属于其他账号 → 409 `OAuthAccountAlreadyLinked`；否则新建 User（名字 trim 空则 "User"，记录已验证邮箱/手机号）。\
  - `InviteOrReview` 无邀请码时只建账号和本校申请，可附 `reason`（最多 256 字）。重复提交返回原状态 `ReviewPending` 或 `ReviewRejected`，不覆盖说明、不占名额、不签发学校会话。无效邀请码直接报错。待审或拒绝后仍可凭有效邀请码加入。
  - 本校管理员通过 `GET /v2/s/{slug}/admin/join-requests?page=1` 按时间顺序查看待审申请（每页 20 条），通过 `PUT /v2/s/{slug}/admin/join-requests/{id}` 提交 `{"approve":true}` 或 `{"approve":false}`。通过时重新校验准入策略、账号、校籍和名额，在事务内建立普通成员。申请人可再次确认或重新登录取得会话。
  - 成员上限检查（非 Left 成员数 ≥ `MemberLimit` → 403 `SchoolEligibilityRequired` “名额已满”）；找回曾 Left 成员若留有处分记录且未经平台复核 → 403 `MemberSuspended`；重入默认角色按本次命令。\
  - 成功后签发 School 会话，并把 ticket 寿命缩短到 2 分钟供短窗口重放（重放同请求号返回同一成员且重新签发会话）。

- `POST /v2/s/{slug}/admin-invitations/send-code`（AllowDraft，匿名）：`{inviteCode, email}`。\
  - email 必须是合法邮箱（否则 400 `ParameterFormatError`）；不泄露邀请/邮箱是否匹配；同校同场景同收件人 60 秒节流 429；发 6 位码（15 分钟）；流程记录邀请码摘要（不落明文）。\
- `POST /v2/s/{slug}/admin-invitations/accept`（AllowDraft，匿名）：`{flowId, inviteCode, email, code, name?, password?}`。\
  - 验证码流程核对并消费；`inviteCode` 摘要必须等于流程中记录值；`name` 缺省为邮箱 @ 前部分；`password` 缺省随机；调用 `EnrollAsync(AcceptAdminInvitation=true)`：要求邀请为 SchoolAdmin 且 RecipientDigest 等于已验证邮箱非空、学校状态可准入（Draft 例外）、无其他学校绑定等；成功后成员角色 `SchoolAdmin`、来源 `AdminInvite`。\
  - **不签发会话**（Draft 未开放登录）；返回 `{memberId, role, schoolStatus}`。

### 3.2 账号中心（`/v2/account`，默认要求 `Account` 策略：Account 或 School 会话；下述标注匿名的除外）

| 接口 | 边界与逻辑 |
|---|---|
| `POST login`（匿名） | 同密码校验逻辑（平台级查联系方式，含已验证优先），签发 `Account` 会话；账号禁用 403。 |
| `POST refresh`（匿名） | `SessionKind.Account`，无学校；同设备 & 原子轮换；失败 401。 |
| `POST logout` | 撤销当前会话。 |
| `POST password/forgot`（匿名） | `{account, captchaToken?}`：先验证 captcha（必须），60 秒节流；账号可找回时静默发码（发送失败不报错但仍返回 flowId）；账号不存在也返回同形 flowId（随机 hash，永远过不了验证）；返回 `{flowId}`。 |
| `POST password/reset`（匿名） | `{flowId, account, code, newPassword(6-128)}`：消费验证码流程；需 proof 且 `RecoverAsync` 成功（联系方式归属：已验证持有人优先；无则唯一未验证持有人且无另一个已验证联系方式；歧义返回 409 `ContactUnclaimed`）。发码时记录账号代次，期间改密/停用/并发找回使旧码失效（失败统一 401 `VerificationCodeInvalid`）。成功后改密、递增账号代次（撤销全部会话）、清推送；若原为未验证占用则顺带验证该联系方式并清除原有第三方绑定与设备绑定；不改学校绑定。 |
| `PUT password` | `{oldPassword, newPassword}`：新密码 6-128 且必须含大小写字母和数字（正则，400 参数验证失败）；账号必须 Active、令牌 `acv` 等于库中 `SessionVersion`（否则 401 请重新登录）；5 分钟内尝试超 5 次 429；旧密码错 400 `OldPasswordMismatch`；改密递增库中账号代次；仅当前 `sid` 会话被保留（Redis 脚本把该会话快照 `acv+1`，其他所有会话失效）；Redis 失败只告警（库已提交，仍返回成功）。School 会话也可调用。 |
| `GET /v2/account` | 返回 `{currentSchool? {slug,name}, memberStatus?, identities[], maskedEmail?, maskedPhone?}`；currentSchool 取非 Left 当前校籍（含 Suspended）；邮箱掩码保留前 0–2 位 + `****@domain`，手机 ≤4 位全星，<8 保留首尾各 1，否则前 3 + `****` + 后 4；不返回明文。 |
| `POST contact/send-code` | `{contact}`：格式必须合法，60 秒节流；向新联系方式发码；**不在此处判断是否被占用**（避免探测），返回 `{flowId}`。 |
| `POST contact` | `{flowId, contact, code}`：先校验 flow 属于当前账号，再消费验证码并要求账号一致；`SetVerifiedContactAsync`：账号 Active、若已被其他账号验证 → 409 `EmailAlreadyRegistered`；若被其他未验证账号占用且不是本人已验证的同一值 → 409 `ContactUnclaimed`；保存为已验证；联系方式锁串行。 |
| `POST identities/bind` | `{provider, returnUrl?, codeChallenge?}`：provider 已启用、returnUrl 合法、codeChallenge 合法；写 15 分钟 `BindIntent`（含当前账号和当前会话）返回相对地址 `/v2/auth/external-bind?intent=...`。 |
| `POST identities/bind/confirm` | `{code, codeVerifier}`：先 GET 校验流程属于当前账号且 `SessionId` 等于当前会话（否则 400 `OAuthCodeInvalid`，注意这是 400 不是 401），再一次性取出并校验 PKCE（错一次即作废）；`BindIdentityAsync`：账号 Active；目标第三方身份已属同一账号则幂等；属其他账号 409 `OAuthAccountAlreadyLinked`；本账号同命名空间已有其他绑定 → 409；写 ExternalIdentities + 兼容列。 |
| `POST identities/unbind-code` | 必须至少有一个已验证邮箱或手机号（优先邮箱），否则 409 `PreconditionNotMet`；60 秒节流发码。 |
| `POST identities/unbind` | `{provider, flowId, code}`：先校验 flow 属于当前账号再消费；provider 不支持 400；未绑定 409 `InvalidStateTransition`；若账号无已验证联系方式且将没有剩余第三方登录方式 → 409 `PreconditionNotMet`；删除绑定。 |
| `POST transfers` | `{targetSlug, inviteCode?, reason?, confirmed}`：`confirmed` 必须 true（否则 400）；目标 slug 不存在 404 `SchoolNotFound`；账号须 Active；必须已有当前校籍（否则 409 `InvalidStateTransition` “直接加入”）；目标=当前校 409；先做过期清理（把该账号 Pending 且已过期申请置 Expired）；走目标准入（管理员邀请码匹配且目标为 Draft/Pilot/Active 且账号已验证邮箱时走 admin 邀请，否则目标须运营中，再按 Closed/Invite/Pilot/Open/VerifiedDomain/CampusSSO 判定；无目标权限失败 403/404/409）；有效期取 `min(invite到期, now+14天)`；同一账号已有 Pending 时数据库唯一冲突 → 409 `InvalidStateTransition`；返回 Pending，**不影响原校**。 |
| `GET transfers` | 只列本人最近 50 条（固定 page=1,size=50）；不返回其他账号。 |
| `POST transfers/{id}/cancel` | 仅本人申请，否则 404；必须 Pending 否则 409；置 Cancelled；不触碰成员与邀请；已过期仍可被本人取消（不会自动改 Expired）。 |
| `POST leave` | `{reason(必填), confirmed}`：confirmed 必须 true；按当前账号查学校并独占锁校、锁账号；无校籍 404；成员 Suspended 403 `MemberSuspended`；若是最后一位有效管理员 409 `LastSchoolAdmin`；存在 Pending 转校申请 409 `InvalidStateTransition`；执行 `Close`：Status=Left、Role=Member、LeftAt、AccessVersion++、Version++、账号 SessionVersion++ 并清旧 PushToken/PushProvider（撤销全部会话）；历史帖子/评论/处分保留。`reason` 业务层不校验空白（仅 DataAnnotations）。 |
| `POST appeals` | `{kind, schoolSlug, targetType?, targetId?, statement(1-1024)}`：statement 空白/超长 400；学校 slug 不存在 404；账号在该校必须有成员记录（含 Left）否则 404；`Suspension` 要求该成员 `SuspendedAt != null`；`HistoricalContent` 要求 targetType 为 Post/Comment 且对象由该成员作者发布，否则 404；同账号/学校/类型（内容申诉按 targetId）已有 Pending → 409；写入申诉并审计。 |
| `GET appeals` | 本人最近 50 条，无状态筛选。 |

### 3.3 校内基础与社区（前缀 `/v2/s/{slug}`）

- `GET /info`（匿名；学校中间件已过滤状态）：返回 `slug,name,description,region,logoUrl,status,joinPolicy,readPolicy,features{teacherReviews,postReviewRequired,hotList}`。Pilot 可读取；Suspended 在此前已被 403；Draft/归档 404。

#### 成员 `/members`

| 接口 | 身份 | 边界与逻辑 |
|---|---|---|
| `GET /members/{id}` | 可见范围内 | 不可读学校或无此成员统一 404 `UserNotFound`；游客/外校只返回 `id,name,avatar`；本校成员额外 `info,role,joinedAt,postCount(仅已审),followerCount,followingCount`；看自己无关系布尔值；看他人有 `isFollowing,isFollowedBy,isBlocked`。 |
| `PUT /members/me` | 成员 | 支持局部更新：`name` 传了空白 → 400；`info` 传了则 trim；`avatar` 为 null 或与现值相同保留，空字符串移除，否则必须是本人在本校上传、未使用、未过期的附件（最多 1 张，经 Attach 校验格式/归属）；递增成员 Version/UpdatedAt；受守卫写入；返回最新 profile。 |
| `GET /members/{id}/posts` | 可见范围内 | 列表访问权限（公开校允许游客）；目标成员须存在于本校（含 Left）否则 404；仅返回 `ListedPosts`（已审、成员视角屏蔽过滤），不包含其待审/仅本人可见投稿；分页 clamp。 |
| `GET /members/{id}/followers`、`following` | 成员 | 即使公开校，游客/外校也必须登录本校（401/403）；目标成员须存在否则 404；分页 clamp 1..100k / 1..100；排序按成员 `JoinedAt` 倒序 + Id（非关系建立时间）。 |
| `POST /members/{id}/follow` | 成员 | 不能关注自己（400 `CannotFollowSelf`）；目标须存在且 Status != Left 否则 404；若任一方向存在屏蔽关系 → 403 `CannotFollowBlockedUser`；分布式锁（5 秒）失败 429 `FollowTooFrequent`；切换关注并写库；失效双方关系缓存与统计缓存；返回 `{isFollowing, followerCount, followingCount}`。 |
| `GET /members/me/blocks` | 成员 | 固定查看本人；分页 clamp；返回被屏蔽作者卡片。 |
| `PUT /members/{id}/block` | 成员 | 不能屏蔽自己（400）；目标须 Active/Suspended（非 Left）否则 404；加分布式锁（429 `BlockTooFrequent`）；添加屏蔽并**解除双向关注**；失效双方关系缓存。 |
| `DELETE /members/{id}/block` | 成员 | 不能屏蔽自己 400；目标成员须存在（含 Left？服务只查成员记录，不要求非 Left）否则 404；若存在屏蔽则移除；失效被屏蔽列表缓存；重复取消仍成功。 |

#### 标签 `/PostTag`

- `GET /PostTag`：`RequireList`（公开校匿名可读，MembersOnly 需成员）；仅 active，有 5 分钟内存缓存。\
- `GET /PostTag/all`：审核员；含停用；同缓存。\
- `POST /PostTag`（管理员）：body `{name(必填≤32), isActive}`，但创建时 `isActive` 被忽略，固定 true；名称 trim 后非空（否则 400 `ParameterEmpty`），同校规范化重名 → 409 `ResourceAlreadyExists`；失效缓存。\
- `PUT /PostTag/{id}`（管理员）：同名校验排除自身；标签不存在 → 404（`ResourceAccessException(ErrorCode.OperationFailed)`，HTTP 404）；更新名称/启用状态；失效缓存。\
- `DELETE /PostTag/{id}`（管理员）：事务内先把本校帖子 `TagId` 置空再删除；不存在 → 404；失效缓存。

#### 敏感词 `/admin/sensitive-words`（跨域默认仅本校：全局过滤器）

- `GET`（审核员）：返回本校全部词（按 word 排序）`{id,word,isEnabled}`。\
- `POST`（管理员）：`{word(必填≤128)}`；trim 后空 400 `ParameterEmpty`；已存在则重新启用并更新时间，不存在则新建（Category="school"）；失效敏感词缓存。\
- `DELETE /{id}`（管理员）：id 必须为 GUID 且存在，否则 404 `OperationFailed`；删除并失效缓存。

#### 通知 `/Notification`

- `GET`（成员）：page clamp 1..100000，pageSize clamp 1..100；按创建时间倒序；返回新版分页。\
- `GET unread-count`（成员）：本人未读数。\
- `POST read`（成员）：`{ids(必填, 1..100 个)}`；先去重，任一条不属于本人（或不存在）则整体 404 `NotificationNotFound` 且事务不产生部分更新；仅更新未读为已读，返回更新条数。\
- `POST read-all`（成员）：把本人全部未读置已读，返回更新条数。\
- `GET settings`（成员）：读成员 `PushSettings` JSON；为空/坏 JSON 返回默认 `{enableEmailNotifications:true, enableHotListPush:true, enableCommentReplyPush:true}`。\
- `PUT settings`（成员）：整体覆盖为传入 JSON 对象；递增成员版本/更新时间；无字段级校验（按 DTO 默认）。\
- `PUT device`（成员）：`{provider(必填≤32), token(必填≤512)}`；provider lower 后仅允许 `jpush`/`firebase`，否则 400；token 空白 400；受守卫写入：删除相同 token 哈希（换号/换校/其他会话）与当前会话旧绑定后新增绑定，绑定记录账号/成员/会话/各代次；返回成功。\
- `DELETE device`（成员）：仅要求成员（不要求当前会话仍有设备绑定），删除当前会话的全部设备绑定；幂等成功。

#### 举报 `/Report`

- `POST`（成员）：`{targetType(枚举), targetId(必填≤64), reason, description≤500}`。\
  - `Reason=Other` 且 description 空白 → 400 `ParameterValidationFailed`；同一举报人对同目标已有举报（不论状态）→ 409 `ReportAlreadySubmitted`（并发由唯一约束/Repo 捕获）；\
  - 目标必须在**本校**：Post/Comment 必须存在且已过审，否则 404 `PostNotFound/CommentNotFound`；User 按成员 ID 查且账号 Active，不存在/被禁用 → 404/400 `ReportTargetNotAllowed`；不能举报自己的内容或账号 → 400 `ReportTargetNotAllowed`；\
  - 自动生成 `TargetSummary`（帖子标题 / 评论前 120 字 / 成员昵称）和 ReporterName（当前成员名）；写入举报。\
- `GET`（审核员）：`status/targetType` 可选过滤；page clamp 1..100000，pageSize clamp 1..100；按创建时间倒序。\
- `PUT /{id}/status`（审核员）：`{status, resolutionNote≤500}`；只允许 `Resolved(1)` / `Rejected(2)`，其他值 400 `InvalidStatusForOperation`；举报不存在 404；非 Pending 400（服务层检查）；Repo 用条件更新 `Where(Id && Status==Pending)` 裁决并发，输的一方 400；记录审核人（成员 ID）、时间、说明；同事务写审计 `report.decide`；若举报人有成员记录，写入 `notification.requested` 事件（Type=System，标题“举报处理结果”，Resolved/Rejected 对应文案）；返回 DTO。

#### 教师评价 `/TeacherComment`（**类级功能开关**：`teacherReviews=false` 时全部接口 404 `5111 SchoolFeatureDisabled`）

- 读取权限 `CanReadTeacherReviews`：本校成员总是可读；非成员仅当 `schoolId == xauat && CanRead(school, viewer)`（即 xauat 公开校游客可读；其他公开校游客仍 401/403）。写操作需成员。\
- `GET search?keyword&page&pageSize`：只查已审；keyword（trim）匹配教师姓名或课程名（PostgreSQL 用 ParadeDB BM25，异常/无扩展回退 Contains；SQLite Contains）；按创建时间倒序；分页 clamp 1..100k / 1..100。\
- `GET courses?keyword&page&pageSize`：对已审评价按课程名 trim 分组聚合（总数、平均分保留 1 位、最近评价时间、1–5 星分布）；keyword 命中教师或课程时，筛选的是**课程集合**（保留该课程全部教师评价）；按最近评价时间倒序；分页 clamp。\
- `GET course/summary?courseName`：courseName 空白 400 `ParameterEmpty`；仅已审、按 trim 精确匹配；无数据返回 `{courseName, 0, 0, null, 全 0 分布}`。\
- `GET course/comments?courseName&page&pageSize`：同上精确匹配已审；按创建时间倒序；分页 clamp。\
- `GET teacher/summary?teacherName`：teacherName 空白 400；只统计已审且教师名包含该关键词（Contains）；返回总数、平均分（1 位小数）、涉及课程去重列表；空结果 0。\
- `GET member/{memberId}`：成员记录必须存在于本校否则 404；本人或审核员返回该成员全部评价（含待审），其他成员仅已审；RejectionReason 仅作者/审核员可见；不分页。\
- `GET mine`（成员）：本人全部评价（含待审）。\
- `GET pending`（审核员）：待审分页，按创建时间倒序。\
- `POST`（成员）：`{teacherName, courseName, comment?, star(1-5)}`。\
  - 名称长度 >64 → 400 `ParameterOutOfRange`（空字符串在 Service 校验为 400 `ParameterEmpty`；若 JSON 显式传 `null` 会在此处空引用异常风险）；star 不在 1..5 → 400；comment 非空且 >2000 → 400；全部 trim；\
  - 创建时固定 `IsReview=false, RequestReview=true`，写库同事务写入 AI 审核事件 `teacher_comment.review_requested`（并兼容进程内 ReviewMessageQueue 入队）；返回本人视角 DTO（RejectionReason 此时为 null，AI 原因待后台写）。\
- `PUT /{id}`（成员）：先校验对象存在且可见（已审或自己的待审），否则 404 `CommentNotFound`；非作者（审核员走 review 接口）→ 403；校验同上；更新后重置 `IsReview=false, RequestReview=true`，清空 ReviewedOn/ReviewedBy 并重新入队审核；返回。（作者改动一律重新审核。）\
- `DELETE /{id}`（成员）：可见性检查同 PUT；`TeacherCommentService.DeleteAsync` 要求作者本人，否则 403 `InsufficientPermission`；删除。\
- `PUT /{id}/review`（审核员）：`{approved, reason?}`；不存在 404；直接设置 IsReview=approved、ReviewedOn/ReviewedBy=当前审核员成员 ID；`ReviewNote` 仅进日志（不落库）；Repo 更新时：若同事务 actor 为审核员且 ReviewedBy 当前人，会调用 `AddManualReview` 产生审核结果通知（结果未变化且非首次拒绝不通知；拒绝理由截断 300 字；通知不含审核员身份），并写审计 `teacher-comment.review`；AI 拒绝原因字段更新规则与帖子一致（通过则清空；拒绝时按条件写入理由）。注意此接口无“只有待审才能审”的状态限制。

#### 文件 `/File`

| 接口 | 身份 | 逻辑与边界 |
|---|---|---|
| `POST upload/ticket` | 成员 | 生成 24 字节 hex 凭证，Redis `mo:v2:s:{schoolId}:upload-ticket:{sha256(ticket)} = memberId`，TTL 600 秒；返回 `{ticket, expiresIn:600, maxFiles:9}`；Redis 故障 503 `CacheUnavailable`。 |
| `POST upload` | 成员 | `multipart/form-data`，字段名 `file` 可多个；请求头 `X-Upload-Ticket`；请求体上限 `9*10MB+1MB`。\
- 文件数必须 1–9，否则 400 `ParameterOutOfRange`（控制器先查 >9，服务再查 0 或 >9）；单文件 0 字节或 >10MB → 400 `FileSizeExceeded`；\
- 逐文件（并发 4）：按魔数 + 扩展名识别 jpg/jpeg/png/gif/webp，不一致/不支持/损坏 → 400 `UnsupportedFileType`；像素数（宽×高×帧数）>5000 万 → 400 `UnsupportedFileType`；GIF 尝试转 WebP（体积不减少或失败则保留原 GIF）；生成 480px 内缩略图 WebP（质量 75，去 EXIF）；\
- **全文件校验通过后才原子消费凭证**（Lua 比较值==memberId 后 DEL）；无效/已用/过期 → 403 `ResourceExpired`；\
- 随后检查配额：成员每小时 60 张、学校每日 5000 张（超限 429）；**配额失败时凭证已消耗**；\
- 写对象到私有存储前缀 `schools/{schoolId}/images/{id}{ext}` + `_thumb.webp`；写入失败回滚已写对象；登记 `Attachment` 状态 Temporary，2 小时后过期；返回 `[{id, url, thumbnailUrl, contentType, size, expiresAt}]`，URL 为 `/v2/s/{slug}/File/{id}`（缩略图加 `?variant=thumbnail`）；GIF 转换后 content-type/扩展按实际结果（webp）。 |
| `POST upload/presign` | 成员 | `{files:[{fileName, contentType, size}]}`；1–9 个，size 1..10MB（否则 400 `FileSizeExceeded`）；扩展名仅 jpg/jpeg/png/webp（否则 400 `UnsupportedFileType`），含 `.gif` 直接返回 `{supported:false, items:[]}` **且不消耗凭证**（客户端应改走服务端 upload 做转码）；先探测存储是否支持预签名 PUT，不支持返回 `{supported:false}` **且不消耗凭证**；随后消费凭证（规则同上）、检查配额（同上，配额失败也消耗）；生成各文件预签名 URL（后续生成失败 500 `FileUploadFailed`）；返回 `{supported:true, confirmToken, items:[{id, uploadUrl, contentType}]}`；在 Redis 存 15 分钟 manifest（绑定 memberId、对象键、文件名、类型），key 用 `upload-ticket:{sha256("presign:"+confirmToken)}`。 |
| `POST upload/confirm` | 成员 | `{confirmToken}`；空/无效/已用/过期 → 403 `ResourceExpired`；`GETDEL` 取出 manifest（**先消耗**），归属不匹配或为空 → 403；逐个从存储读回（缺失 → 400 `FileNotFound`；读取超 10MB → 400 `FileSizeExceeded`；空 → 400 `FileSizeExceeded`），按实际内容+扩展名识别格式（不支持 → 400 `UnsupportedFileType`），像素上限 5000 万，生成并存储缩略图；任一失败会删除 manifest 中全部原对象与已创建缩略图；成功登记 Temporary（2 小时过期）并返回同上传 DTO。 |
| `GET /File/{id}?variant=thumbnail` | 可见范围内（学校已解析，可游客/外校） | 只查本校非 LegacyPublic、非 External 附件；不存在或状态 `Deleting` → 404 `FileNotFound`。可见规则：\
  - 先判断 `guest`：附件 Published 且引用它的内容对 `Guest` 可见（`CanRead` 基础 + Post/Comment 对游客可见，或被任何成员的 Avatar 引用）；\
  - 若 `guest` 不成立：允许上传者本人查看（`MemberId == viewer.MemberId`，含临时未引用附件），或附件 Published 且引用它的内容对当前 viewer 可见（同样的 VisiblePosts/VisibleComments/Avatar 规则）；\
  - 否则 404（无权与不存在不区分）。缩略图从 `_thumb.webp` 读取，content-type `image/webp`；否则原类型。响应头：`Cache-Control: private, max-age=60`（GuestVisible）或 `private, no-store`；`Vary: Authorization`；`X-Content-Type-Options: nosniff`；`Content-Security-Policy: default-src 'none'; sandbox`。 |
| `DELETE /File/{id}` | 成员 | 受守卫写入；仅当附件属于当前成员且状态为 Temporary 时可把 `ExpiresAt` 置为当前时间（进入清理队列）；否则 404；已发布附件不能在此外删除（随内容删除或清理）；实际对象由后台清理任务删除。 |

#### 帖子 `/Post`

DTO `SchoolPostRequest { title(必填≤128), content(≤1024, 可空字符), tagId?(≤64), images? }`；`SchoolPostDto` 含 `id,title,content,images,author,tagId,tagName,likes,dislikes,watch,isReview,createdAt,updatedAt,isLiked?,isDisliked?,rejectionReason?`。

| 接口 | 身份 | 边界与逻辑 |
|---|---|---|
| `GET /Post?page&pageSize&tagId` | 列表权限 | `RequireList`（公开校匿名可读，否则成员）；标签过滤为字符串精确匹配（不校验存在）；`ListedPosts`（已审 + 成员视角双向屏蔽过滤）；分页 clamp 1..100k / 1..100；按创建时间倒序 + Id；点赞/点踩数取 Redis 缓存否则数据库兜底；成员附带个人点赞状态，游客/外校 `isLiked/isDisliked=null`；`rejectionReason` 仅作者/审核员。 |
| `GET /Post/pending` | 审核员 | 本校全部 `!IsReview` 帖子分页（含所有作者）；排序同列表；审核员可见 RejectionReason；带互动状态。 |
| `GET /Post/mine` | 成员 | 本人全部投稿（含待审），分页。 |
| `GET /Post/search?keyword&page&pageSize&tagId` | 列表权限 | 分页 clamp；keyword trim 后为空 → 直接返回空页；长度 >64 → 400 `ParameterOutOfRange`；PostgreSQL：ParadeDB BM25 按相关性排序，出错回退 ILIKE（转义 `% _ \`，按字面匹配）；SQLite：Title/Content Contains，按创建时间倒序；成员查询在排名/计数前排除双向屏蔽；只含已审；回表再按当前可见性/屏蔽复核顺序加载，并合并互动状态。 |
| `GET /Post/hot?count` | 列表权限 + 功能开关 `hotList` | 功能关闭由 `[RequireSchoolFeature]` 在读取前返回 404 `5111`；count clamp 1..50（内部向上取缓存档位 5/10/15/20/50）；排名来自 `PostService.GetHotAsync`（Redis 5 分钟 + 本地 30 秒，公式 `(watch + 3*likes - 2*dislikes) / (days+2)^1.3`，仅已审且在 `hotListConfig.MaxPostAge` 窗口内）；按排名 ID 再从数据库按当前 `ListedPosts`（可见性/屏蔽/已审）重取；不可见项直接缺失；返回数组（无分页）。 |
| `POST /Post/{id}/like`、`dislike` | 成员 | 目标必须在当前视角的 `ListedPosts` 中（已审且无双向屏蔽），否则 404 `PostNotFound`；`LikeManager`：先取分布式锁（5 秒）失败 429 `LikeTooFrequent`；有 Redis 时 Lua 原子切换：已点赞再点 like 取消；点 like 会移除 dislike 再加入 like；返回 `{isLiked,isDisliked,likeCount,dislikeCount}`（计数来自 Redis 集合基数）；最终态度通过 `SchoolOutbox.RecordReactionAsync` 生成/覆盖持久事件（同目标同成员只保留最新状态），写入被守卫拒绝时回滚 Redis 集合变更并报错；未配置 Redis 时在数据库事务中切换关系并更新计数。Redis 脚本超时不自动重放切换。 |
| `PUT /Post/{id}/tag` | 审核员 | `{tagId?}`：帖子不存在（本校）404；空白 tagId 清除；否则标签必须存在于本校（**不要求 active**），不存在 400 `ParameterValidationFailed`；写审计 `post.tag`（前后值）；更新 `UpdatedAt`；失效帖子/热榜缓存；返回帖子 DTO（不按可见性过滤，仍裁剪 rejectionReason）。 |
| `GET /Post/{id}` | 可见范围内 | 在 `VisiblePosts` 中查找（不可读学校/无助/待审只对作者和审核员）；不存在 404 `PostNotFound`；**已审详情**通过守卫写入 `Watch+1`（返回的 watch 已 +1）；待审不计数；合并互动计数与个人状态；RejectionReason 仅作者/审核员。 |
| `GET /Post/{id}/comments` | 可见范围内 | 帖子不可见 → 404 `PostNotFound`；返回 `VisibleComments` 中该帖评论，平铺按创建时间升序 + Id；包含成员可见的自己待审评论/自己帖下评论；审核员可见全部；带互动状态；RejectionReason 裁剪。 |
| `POST /Post` | 成员 | 内容为空（trim 后）且无图片 → 400 `ParameterValidationFailed`；DTO 校验 title 必填≤128、content≤1024、tagId≤64；受守卫写入；附件 `AttachAsync`：值必须匹配 `(?:/v2/s/{当前slug}/File/)?<32位hex>`，重复去重，最多 9 张，新附件必须是本人 Temporary 未过期附件否则 400；将附件置 Published 并建立引用；标题 trim（DataAnnotations 已拒绝纯空白）；tagId 非空时必须存在且 `IsActive`，否则 400；`IsReview = !PostReviewRequired`（策略缺省按需要审核）；需要审核时同事务写入 `post.review_requested` 事件并尝试入队进程内审核队列；返回创建 DTO（含当前审核状态/拒绝原因）。 |
| `PUT /Post/{id}` | 成员/作者 | 须在 `VisiblePosts` 内（作者可改自己待审/已审）；不存在 404；非作者即使审核员也 403 `PostEditDenied`；受守卫写入；`images == null` 保留原图；`[]` 清空；提供列表时：与当前值相同且非 `/v2/s/` 开头的旧格式字符串原样保留（legacy），其余经 `AttachAsync` 校验/认领（已在当前帖引用中的也视为合法），总图数不得超过 9（含旧图，否则 400）；正文与最终图片同时为空 → 400；标题/内容/tag 规则同创建；重置 `IsReview`、`ReviewedOn/By`、`AiReason/AiReviewedOn`，更新 `UpdatedAt`；需要审核时重新写审核事件并入队；失效缓存。 |
| `DELETE /Post/{id}` | 作者或审核员 | 须在 `VisiblePosts` 内否则 404；作者或审核员之外 403 `PostDeleteDenied`；受守卫写入；先解除该帖所有评论及帖子附件引用（进入孤儿状态，24 小时后清理）；删除帖子（数据库级联删除评论）；写审计 `post.delete`；失效缓存。 |
| `PUT /Post/{id}/review` | 审核员 | `{approved, reason?}`；受守卫写入；先执行一次 no-op 条件 UPDATE 锁定目标行（并发审核串行，保证只有真正改变结果的请求通知作者）；帖子不存在 404；`AddManualReview` 规则：同结果且已通过或此前人工审核过则不重复通知；首次拒绝/通过与否变化时生成 Review 通知（标题“审核信息”，理由截断 300，不含审核员）；审核通过时清空 `AiReason`；写审计 `post.review`（前后 Pending/Approved）；更新 `IsReview, ReviewedOn, UpdatedAt, ReviewedBy`；失效缓存；返回帖子 DTO。 |

#### 评论 `/Comment`

DTO：`SchoolCommentRequest { postId(必填≤64), parentCommentId?(≤64), content(≤512), images? }`；`SchoolCommentUpdateRequest { content(≤512), images? }`。

| 接口 | 身份 | 边界与逻辑 |
|---|---|---|
| `GET /Comment/pending` | 审核员 | 本校全部 `!IsReview` 评论分页，按创建时间倒序 + Id；审核员可见 RejectionReason；带互动状态。 |
| `POST /Comment/{id}/like`、`dislike` | 成员 | 评论和所属帖子均须已审，且当前成员与两位作者均无任一方向的屏蔽关系，否则 404 `CommentNotFound`；后续同帖子 LikeManager。 |
| `GET /Comment/{id}` | 可见范围内 | 在 `VisibleComments` 中查找，不存在 404 `CommentNotFound`；合并互动状态。 |
| `POST /Comment` | 成员 | 内容与图片同时为空 → 400；`postId` 必须存在且**已审**（帖子待审不可评论），否则 404 `PostNotFound`；`parentCommentId` 非空时必须存在、属于同一帖子且已审，否则 404 `ParentCommentNotFound`；受守卫写入；附件最多 3 张；需要审核时 `IsReview=false` 并写 `comment.review_requested`；无需审核时直接 `IsReview=true` 并同事务写 `comment.published` 事件（用于通知被回复者）；返回评论 DTO。 |
| `PUT /Comment/{id}` | 成员/作者 | 须在 `VisibleComments` 内否则 404；非作者（含审核员）403 `CommentEditDenied`；受守卫写入；图片规则同帖子（null 保留、[] 清空、legacy 保留、新附件校验、总数 ≤3）；内容与最终图片同时空 → 400；重置审核字段；需要审核则写审核事件，否则写 `comment.published`（去重键保证同一评论只通知一次，编辑后再过审不重复通知）；失效缓存。 |
| `DELETE /Comment/{id}` | 作者或审核员 | 须在 `VisibleComments` 内否则 404；作者/审核员之外 403 `CommentDeleteDenied`；受守卫写入；计算该评论及全部下级回复（同帖递归）并解除其附件引用；删除评论（数据库级联子回复）；写审计 `comment.delete`；失效缓存。 |
| `PUT /Comment/{id}/review` | 审核员 | 同帖子审核：守卫+no-op 锁定+`AddManualReview`（改变结果才通知）；`IsReview=approved, ReviewedOn=UpdatedAt=now, ReviewedBy`；审核通过时额外写 `comment.published` 事件（回复通知，dedupe 保证评论历史只首次公开时通知一次）；写审计 `comment.review`；失效缓存。 |

**审核结果与待审/通知通用规则**
- 待审内容仅作者本人与审核员可见；`isReview=true` 表示审核通过；`rejectionReason` 仅在 `!isReview` 且观者为主作者或审核员时返回。
- 审核事件由 `SchoolEventHandler` 消费：先复核对象未被删除/未被更新（发帖后修改会使旧审核结论作废）/未被人工审核/作者仍 Active；用敏感词（学校词库，xauat 首次空库播种默认词）+ AI（`AIConfig.ReviewFailOpen` 控制失败放行/拒绝）；状态与事件完成同事务提交；结果改变时写入作者 `Review` 通知（内容标题/理由，不含审核员）。
- 评论首次公开（人工/AI/免审创建）生成 `comment.published` 事件：通知帖子作者（顶级评论 → `PostReply`）或父评论作者（回复 → `CommentReply`），作者自己评论自己不通知；发送前复核评论/帖仍公开且双方无屏蔽；`PushSettings` 的回复开关可关闭站内信。

### 3.4 平台与管理

#### 平台认证 `/v2/platform/auth`

- `POST login`（匿名）：密码登录（平台级查账号），签发 `Platform` 会话；需要账号 Active 且有未撤销的平台角色（PlatformAdmin 或 PlatformAuditor），否则 403 `InsufficientPermission`。\
- `POST refresh`（匿名）：`SessionKind.Platform`，无学校、同设备；复核仍持有平台角色；失败 401。\
- `POST logout`：需 `PlatformRead`（管理员/审计员），撤销当前会话。

#### 平台学校 `/v2/platform/schools`（全部要求 `PlatformAdmin`；所有写命令需请求头 `Idempotency-Key`（1–128 字符），修改已有学校还需 body `expectedVersion`）

**幂等/并发通用机制（`RunAsync`）**：事务内按 `(actor, command, target, idempotencyKey)` advisory lock → 重新核对平台管理员有效 → 对比 `(actor, command, target, key)` 历史操作的载荷哈希：相同载荷返回历史结果（不重复执行），不同载荷 409 `VersionConflict`；命令失败事务回滚不留记录，可用同 key 重试；唯一约束冲突转 409。所有写命令写审计事件。

| 接口 | 边界与逻辑 |
|---|---|
| `GET /` | 可选 `status` 过滤；page 取 max(1)，pageSize clamp 1..100；按创建时间+Id 排序；每项含成员数（Active）、帖子数（全部）、管理员数（Active）、缺项列表、`deliveryPaused`、配额覆盖值等。 |
| `GET /{id}` | 不存在 404 `SchoolNotFound`。 |
| `POST /` | 部署开关 `SCHOOL_CREATION_APPROVAL` trim 后须 ≥8 字符，否则 409 `PreconditionNotMet`；`name` trim 后 1..128；`slug` 正则 `^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])$` 且不在保留名单（admin/api/app/auth/account/platform/schools/school/system/static/uploads/www/health/metrics/public）；`template` 仅 `campus-v1`；`readPolicy/joinPolicy` 必须为合法枚举；slug 在本校含归档校范围内唯一（加 `slug:{slug}` 锁）；创建 `Draft` 学校，`ApprovalReference` 写审计 Reason；返回 **201**。 |
| `PATCH /{id}` | 请求体可空字段局部更新：`name` 非空且 ≤128；`description≤1024`、`region≤128`；`logoUrl` 必须为绝对 https 且 ≤512（`""` 清除）；`memberLimit` ≥0（0 清除限制）；`requestLimitPerMinute/uploadLimitPerDay` ≥0（0 恢复部署默认）；`verifiedDomains` 规范化小写去重 + 域名正则；`campusNamespaces` 只能取 `GitHub/Google/Weixin/Ours`；独占锁学校并核对版本（不符 409 `VersionConflict`）；Archived 不可修改（409 `InvalidStateTransition`）；Pilot（或从 Pilot 暂停）不可设 Public（409 `PreconditionNotMet`）；MembersOnly→Public 时若本校已有任何帖子（含 IgnoreQueryFilters）拒绝（409 `PreconditionNotMet`）；策略字段变化使 `PolicyVersion++`；`Version++`；返回最新 view。 |
| `POST /{id}/initialize` | `template` 必须合法（否则 400 `ParameterValidationFailed`）；学校须为 Draft 且未 Ready（否则 409）；若曾执行过模板，重试必须使用原模板/版本（否则 409）；若存在 Running 且 `UpdatedAt` 小于 5 分钟前 → 409 “初始化正在进行”；否则把陈旧 Running 操作标 Failed 并新建 Running 操作（step=template），学校置 Running/TemplateId/Version，写审计；幂等重放且操作非进行中/已完成直接返回进度；执行：模板 apply（补齐缺失模板标签，已有同模板键跳过保留人工配置，同名旧标签挂上 TemplateKey，步骤到 storage）→ `PrivateStorageProvisioner.PrepareAsync` 写入/删除探针；失败只记录 `{step}: {异常类型}` 并置 Failed（学校保持 Draft，不能开放）；成功置 Ready；返回 **202**。 |
| `GET /{id}/operations/{operationId}` | operation 必须属于该校，否则 404 `OperationFailed`。 |
| `POST /{id}/admin-invitations` | `{email(必填≤128), expiresAt(必填)}`：邮箱规范化并用 MailAddress 精确校验（否则 400 `ParameterFormatError`）；过期时间须在 now 之后且 30 天内；幂等命令（重放不重发邮件）；锁学校共享；学校 Suspended/Archived 不可发（409）；生成 24 字节码（明文仅进邮件），存 Purpose=SchoolAdmin 的邀请（记录收件人摘要、邀请码摘要）；新建时发邮件（模板含学校名和码）；邮件失败 502 `EmailSendFailed`（**邀请记录已存在**，平台需重新签发，未送达邀请到期自动失效）；响应 `InvitationView` 不含明文码；`maxUses` 固定 1。 |
| `POST /{id}/pilot` | `reason` 非空（验收记录号）；先核验私有存储（写探针→应用读回校验内容→检查无公开直链暴露→删除，任一失败记录 NotReady）；转换仅允许 `Draft→Pilot`；独占锁+版本；上线条件缺项（Provisioning 非 Ready、无 Active 管理员、Draft/Pilot 非 MembersOnly、私有存储未就绪）任一不满足 → 409 `PreconditionNotMet`（列出缺项）；成功后 Status=Pilot，写审计。 |
| `POST /{id}/activate` | 同上，仅允许 `Pilot→Active`，同样执行上线条件检查（含私有存储复检）。 |
| `POST /{id}/suspend` | `reason` 非空；仅允许 `Pilot/Active → Suspended`；记录 `StatusBeforeSuspension`；`SessionEpoch++`（使该校所有旧会话永久失效）；写审计。 |
| `POST /{id}/resume` | `reason` 非空；仅允许从 `Suspended` 恢复到 `StatusBeforeSuspension`（缺失则 409）；清除 `StatusBeforeSuspension`；**不重新执行上线条件/存储检查**；不清 `SessionEpoch`（旧会话不会复活；用户需重新登录）。 |
| `POST /{id}/archive` | `reason` 非空；仅允许 `Suspended→Archived`；`SessionEpoch++`；slug 仍被占用不可复用；写审计。 |
| `GET /{id}/status-report` | 学校不存在 404；返回 `{operations {schoolId,slug,status,deliveryPaused,membersJoinedLastDay,postsLastDay,pendingReviews(待审帖子+评论+教师评价),events{各状态计数},oldestPendingEventAt,failedByType{}}, alerts[]}`；告警规则：`events-failed/quarantined` ≥1；`events-backlog`（非投递暂停、运营中、最早待处理事件超过 10 分钟）；`quota-exhausted` 最近 5 分钟 429 ≥1；`denied-spike` 401/403 ≥200；`error-spike` 5xx ≥20；无正文/成员明细。 |
| `POST /{id}/delivery/pause`、`resume` | `expectedVersion, reason` + Idempotency-Key；reason 非空；独占锁+版本；若当前已是目标状态 → 409 `InvalidStateTransition`；只切换 `DeliveryPaused`（暂停后台事件消费/外发，不影响校内业务）；写审计；返回 view。 |
| `POST /{id}/events/requeue` | 仅需 `reason`（不要求 expectedVersion）；reason 非空；把该校 `HandedOffAt == null` 且状态为 `Failed/Quarantined` 的事件重置为 `Pending`（Attempts=0、NextAttemptAt=null、ProcessedAt=null、Version++）；**已交接外部服务（HandedOffAt 非空）的事件不重排**，避免重复投递；写审计；返回重排数量。 |
| `GET /{id}/audit` | 分页：page 取 max(1)，pageSize clamp 1..200；按创建时间倒序+Id；返回该校审计。 |

#### 平台治理 `/v2/platform`（全部 `PlatformAdmin`，`GET audit` 使用 `PlatformRead`）

- `GET /v2/platform/transfers?status&page&pageSize`：page 未显式 clamp（store 取 max(1)），pageSize 控制器 clamp 1..100；返回转校申请（含 `sourceSuspended` 标记）。\
- `POST /v2/platform/transfers/{id}/approve`：`{reason, reviewedSanction?, reviewedSuspendedSchool?}`。\
  - reason 空白 400；申请不存在 404；独占锁原校/目标校（按学校 Id 字典序避免死锁）+ 锁账号 + 锁申请；重新核对平台管理员；必须 Pending 否则 409；账号须 Active；原成员已 Left → 409 `InvalidStateTransition`；原校不运营且未 `reviewedSuspendedSchool` → 409 `PreconditionNotMet`；原成员 Suspended 且未 `reviewedSanction` → 403 `MemberSuspended`；原成员若是最后一位有效管理员 → 409 `LastSchoolAdmin`；\
  - 邀请有效性复核：存在 InviteId 时若过期/撤销/用尽视为无效；若申请过期或绑定邀请失效 → 置 Expired、写审计、提交，控制器返回 **409 `InvalidStateTransition`**（原学校不变）；\
  - 目标校须运营中（例外：有效 SchoolAdmin 邀请 + 目标 Draft）；若没有邀请则重新走 `AdmitAsync` 准入（未满足 → 403/409）；\
  - 事务内关闭原成员（Left、Role=Member、LeftAt、AccessVersion++、Version++、撤销账号全部会话与旧推送），带版本条件更新原成员行；目标校 `JoinAsync` 建立/找回成员（邀请为 SchoolAdmin 则 SchoolAdmin，否则 Member；来源 Transfer；被冻结过的原成员需 `ReviewedSanction` 才可重入，否则 403 `MemberSuspended`）；核销邀请并写使用记录（账号重用同一邀请触发唯一冲突 → 409 `InvitationInvalid`）；写 transfer Approved、双向审计；账号代次递增使旧会话立即失效。\
- `POST /v2/platform/transfers/{id}/reject`：reason 非空；仅 Pending，否则 409；若平台处理时申请已过期则实际状态记为 Expired；不触碰成员与邀请；写审计。\
- `GET /v2/platform/appeals?status&page&pageSize`：pageSize clamp 1..100；按时间倒序。\
- `POST /v2/platform/appeals/{id}/decide`：`{approve(必填), reason(非空≤512)}`；申诉不存在 404；独占锁学校 + 核对平台管理员；必须 Pending 否则 409；`approve=true`：\
  - `Suspension`：成员若仍 Suspended 则恢复 Active，清 `SuspendedAt/SuspensionReason`，`AccessVersion++/Version++/UpdatedAt`；\
  - `HistoricalContent`：按 TargetType 将 Post/Comment 的 `IsReview` 置 false（下架回到未公开状态，仍留原校）；\
  - 拒绝不改动业务数据；写决定人、理由（截断 512）、时间、Version++、审计。\
- `PUT /v2/platform/accounts/{id}/status`：`{isActive(必填), reason(非空), acknowledgeLastAdmin?}`；不能操作自己（409 `InvalidStateTransition`）；锁账号 + 平台管理员复核；状态相同直接返回成功（无变更/无审计）；停用时若未 `acknowledgeLastAdmin` 且该账号是当前绑定学校最后一位 Active 校管理员 → 409 `LastSchoolAdmin`；设置 `IsActive` 并撤销账号全部会话/旧推送；写审计。\
- `PUT /v2/platform/accounts/{id}/password`：`{newPassword(6-128必填), reason(非空)}` + 平台管理员；重置密码并撤销该账号全部会话/旧推送；不改绑定、角色、启用状态；写审计；不校验复杂度。\
- `GET /v2/platform/audit?page&pageSize`（PlatformRead）：全部平台审计，page max(1)，size clamp 1..200。

#### 平台运维接口（均为 `PlatformAdmin`）

- **日志 `/v2/platform/logs`**（读取 `logs/log.db` 的 Serilog SQLite）：
  - Development：4 个接口都直接返回成功 + 空数据（不做查询）。\
  - `GET /`：`pageIndex<1→1`；`pageSize` 不在 1..100 → 重置 10（非 clamp）；`searchTerm` 超过 100 截断后 trim，按 `RenderedMessage LIKE` 或 `Properties LIKE` 匹配；`levelFilter` trim 后精确匹配 `Level`；`timeRange` 支持 `today` 或正整数天数（无效则忽略）；按时间倒序分页；异常时返回 HTTP 500 和失败响应。\
  - `GET /statistics`：返回总日志数与各级别计数；异常返回 HTTP 500 和失败响应。\
  - `POST /cleanup?days=7`：days ≤0 → HTTP 400；生产环境删除 `CurrentDirectory/logs/log.db` 中早于 now-days 的记录（非 Production 用相对 `logs/log.db`）。\
  - `GET /distribution?timeRange=today`：today 或正整数天数（无效回落 today）；按小时（today）或按天（多天）分组统计 Total/Error/Info/Warning；异常返回 HTTP 500 和失败响应。\
- **IP 黑名单 `/v2/platform/ip-blacklist`**（`IpBlacklistCacheService`）：\
  - `GET stats`：返回黑名单统计；服务异常返回 500。\
  - `POST add`：`{ip, reason?}`，ip 空白 → 400 `ParameterEmpty`；服务校验 IP/CIDR（ArgumentException → 400）；成功后写日志。\
  - `POST remove`：同上；`refresh`：刷新缓存；`GET check/{ip}`：返回 `{ip,isBlacklisted,checkTime}`；各接口异常均返回 500 `ApiResponse.Fail`。\
  - 生效位置：非 Development 的 `RateLimitMiddleware` 对每个请求按客户端 IP 检查，命中返回 HTTP 429 和 `IpBlacklisted` 错误。\
- **缓存清理 `GET /v2/platform/cache/clean`** 仅限平台管理员。按 `mo:v2:s:*` 游标扫描，分批删除可重建的读取缓存，只返回数量。未配置 Redis 返回 503，清理异常返回 500。会话清理需要单独调用 `POST /v2/platform/cache/clean-sessions?confirmed=true`，包括当前管理员会话。

### 3.5 其它基础设施端点

- `GET /api/health`：ASP.NET HealthChecks 默认文本响应。\
- `GET /api/metrics`：Prometheus HTTP 指标与业务自定义指标。\
- 开发环境 `/openapi`、`/scalar`。

---

## 四、关键后台流程补充

1. **互动最终态（点赞/点踩）**：请求时先在 Redis 集合作原子切换并返回实时计数，同时把“该成员对该目标的最新终态”写入/覆盖 `school_events(Reaction)`（同一成员+目标只有一行，后来的覆盖未处理的旧值，Payload 只含终态 Like/Dislike/null）；消费端按学校绑定事务复核目标存在、成员存在（被冻结/离校后仅允许撤销 old state，不再接受新互动），对 DB 关系表做幂等增删并更新帖子/评论 `Likes/Dislikes` 列（按差值），再把最终状态写回已加载的 Redis 集合。\
2. **通知与推送**：事件处理器为仍 Active 的成员生成确定性 ID 的站内信（同事件重复处理不重复建）；按推送开关决定是否跳过（HotList 看 `EnableHotListPush`，回复类看 `EnableCommentReplyPush`，Review/System 始终）；为每个有效设备写入 `delivery.push` 事件（按通知+设备去重），若开启邮件且有已验证邮箱则写 `delivery.email`。\
   - 外发两步：先净权/复核（通知仍属于该成员、成员 Active、开关仍开、类型相关目标仍公开、设备会话仍有效——失效则删设备绑定），在守卫事务内写 `HandedOffAt` 后再调用外部服务；已交接结果不明（超时/服务器错误）标记 Failed `handoff-outcome-unknown`，**不自动重试也不允许平台重排**；明确未接收的失败才可重试；非法 token 删除绑定并标记 Delivered `token-invalid`。\
   - 推送字段 `type` 为枚举名、`schoolSlug`、`deepLink`（回复/热榜为 `/s/{slug}/post/{id}`，其余 `/s/{slug}/notifications`）、`targetId`、`notificationId`、`params`；仅公开学校且类型为热榜/回复时带原文标题正文/params，其余（私有校、审核、系统）固定通用文案和 `{}`。\
3. **每日热榜**：后台定时为每个运营学校写 `hot_list.daily` 事件（同校同日去重）；处理器取排名前 3，按成员 Id 游标每页 500 分页生成通知（游标与进度同事务保存，可断点续跑），开关关闭则跳过；生成后再为每个成员触发推送（仅公开校带正文）。\
4. **附件清理**：后台任务定期（1）删除失去归属的引用（帖子/评论/成员不存在）；（2）把已 Published 但已无引用的非旧/非外链附件转为 Temporary（24 小时过期）；（3）最多取 200 条过期 Temporary 或 Deleting 超 10 分钟的重试项，在守卫写入中条件抢占为 Deleting 并确认仍无引用后删对象（缩略图+原图）并删记录；对象键必须在本校 `schools/{SchoolId}/` 前缀否则拒绝删除。\
5. **学校监控**：`SchoolMonitorService` 每分钟对所有 `Active/Pilot` 学校检查一次告警并打日志。

---

## 五、注意与已知风险/不一致点

1. **举报并发与通知**：`ReportService.UpdateStatusAsync` 通知走 `ReportRepo.UpdateAsync` 同事务 outbox（`ISchoolOutbox` 为 null 的旧路径才用进程内队列）；创建时重复举报并发依赖 Repo/唯一约束捕获，若目标帖/评论在他校因全局过滤自动查不到 → 404。\
2. **教师评价 review 的更新逻辑**：`TeacherCommentRepo.UpdateAsync` 先 no-op update 锁行，再判断 `comment.ReviewedBy == reviewer.MemberId` 才写人工审核通知/审计；`TeacherCommentService.ReviewAsync` 未限制只能审待审对象；`Comment/Post review` 使用 `AddManualReview` 去重，同结果重复提交/重复拒绝（已有 ReviewedOn）不重复通知。\
3. **会话/单点**：改密后仅当前会话保留（需 Redis 脚本成功；失败只告警，客户端可能被踢下线需重新登录）；离校/转校/平台停用会递增账号 `SessionVersion` 从而一并撤销该账号的 Account/Platform 会话；学校 suspend/archive 递增 `SessionEpoch`，resume 不恢复旧会话。\
4. **OAuth 边界**：`returnUrl` 默认只允许 `https://lumalis.luckyfishes.site` 与 `http://localhost:5173`（可用 `OAUTH_RETURN_ORIGINS` 覆盖），相对路径允许但拒绝 `//`；`external-bind` 本身无认证依赖一次性 intent；回调错误是 302 重定向带 error/errorCode，不是 JSON；`bind/confirm` 校验失败返回 400 而非 401（会话本身有效）。\
5. **字段校验边界**：教师姓名和课程名称必须为非空白字符串，长度上限均为 64，传 null 或超限返回 HTTP 400。
6. **配额与凭证顺序**：上传凭证在“文件校验完成后才消费”；但配额检查在消费之后，因此配额不足会消耗凭证；管理员邀请邮件发送失败会留下已创建的邀请（幂等键重放不会重发邮件，需要重新签发）。
