# M3 · 公共 API 合同（供 M4 只读使用）

状态：**已冻结**（2026-12-27，T11–T15）。对应 [design.md](design.md) 第四至七节；账号与会话规则见 [m2-accounts.md](m2-accounts.md)。字段名为实际 JSON 名（camelCase）。需要变更时先改本文和对应测试，再改客户端。

## 1. 通用约定

- 校内接口前缀 `/v2/s/{slug}/`。学校只由 slug 决定，请求体、查询参数和请求头中的学校、作者、角色一律忽略。
- 统一响应：`{ code, errorCode, errorName, message, detail, data, requestId, timestamp }`。HTTP 状态与 `code` 一致；程序判断用 `errorCode`，不解析 `message`。文件读取成功时直接返回内容。
- 新版分页：`page`（从 1 起）、`pageSize`（1–100，默认 20）；响应 `{ items, total, page, pageSize }`。
- 时间为 UTC。来自 SQLite 的时间可能不带 `Z`，按 UTC 解析。
- 枚举：学校、成员、转校、申诉、事件类枚举为**字符串**；以下三个沿用旧接口的**数字**：
  - `NotificationType`：0 CommentReply，1 PostReply，2 HotList，3 System，4 Review
  - `ReportTargetType`：0 Post，1 Comment，2 User；`ReportReason`：0 SpamOrAdvertising，1 FraudOrTransactionRisk，2 SexualOrInappropriate，3 HateOrHarassment，4 Other
  - `ReportStatus`：0 Pending，1 Resolved，2 Rejected
- `id` / `memberId` 都是**校内成员 ID**。平台账号 ID 不出现在任何校内响应中，客户端不得假定二者相等。

### 1.1 会话

| 会话 | 取得 | 可用范围 |
| --- | --- | --- |
| School | `/v2/s/{slug}/Auth/*` | 仅该校 |
| Account | `POST /v2/account/login` | 本人账号、转校、申诉 |
| Platform | `POST /v2/platform/auth/login` | 平台管理；不含任何校内读取权 |

`Authorization: Bearer <accessToken>`。不要把一校的令牌发给另一校：对方按游客或外校处理，不会报“令牌错误”。刷新必须使用同一学校、同一 `deviceType`；同一刷新令牌只成功一次，客户端须合并并发刷新。会话无法确认（含 Redis 中断）时，要求登录的接口返回 401。

### 1.2 访问结果

| 情形 | 列表、管理与写操作 | 具体对象 |
| --- | --- | --- |
| 未登录、会话失效 | 401 | 404 |
| 已登录其他学校 | 403 `5102` | 404 |
| 本校成员但角色不足 | 403 | 404（待审）或 403（无权修改可见对象） |
| 不存在或属于他校 | – | 404 |
| 学校未知、筹备、归档 | 404 `5100` | 404 |
| 学校暂停 | 403 `5101` | 403 |
| 功能关闭 | 404 `5111` | 404 |

公开学校（`readPolicy=Public`）的已审核帖子、评论、标签与作者卡片对所有人可读；外校管理员等同游客。

### 1.3 常用错误码

`1105` 上传凭证无效或已用（403）、`5100` 学校不存在或未开放、`5101` 学校暂停、`5102` 需本校身份、`5103` 成员被冻结、`5104` 已绑定外校、`5105` 不满足准入、`5106` 邀请无效、`5107` 版本或幂等冲突（409）、`5108` 状态不允许（409）、`5109` 最后一位管理员（409）、`5110` 前提未满足（409）、`5111` 功能关闭、`6000` 文件不存在、`6001` 图片格式无效、`6003` 图片过大、`8002` 会话或上传服务不可用（503）、`9000` 限流或配额用尽（429，可带 `Retry-After` 秒数）。

## 2. 学校与入校

| 方法与路径 | 身份 | 请求 → `data` |
| --- | --- | --- |
| `GET /v2/schools` | 匿名 | `[{ slug, name, description, region, logoUrl, joinPolicy, readPolicy }]`，仅 Active |
| `GET /v2/s/{slug}/info` | 匿名 | 上述字段加 `status`、`features { teacherReviews, postReviewRequired, hotList }`。菜单显隐以此为准；Pilot 学校只能由此取得说明 |
| `POST …/Auth/register` | 匿名 | `{ account, password, name, captchaToken }` → `{ flowId }` |
| `POST …/Auth/register/verify` | 匿名 | `{ flowId, account, code, deviceType }` → AuthOutcome |
| `POST …/Auth/send-login-code`、`login-by-code` | 匿名 | `{ account, captchaToken }` → `{ flowId }`；`{ flowId, account, code, deviceType }` → AuthOutcome |
| `POST …/Auth/login` | 匿名 | `{ account, password, deviceType }` → AuthOutcome |
| `GET …/Auth/external-login?provider&returnUrl&deviceType&codeChallenge` | 匿名 | 跳转；回跳带 `school`、`authCode`，或 `error`、`errorCode` |
| `POST …/Auth/exchange` | 匿名 | `{ code, codeVerifier, deviceType }` → AuthOutcome |
| `GET /v2/auth/captcha-challenge`、`POST /v2/auth/verify-captcha`、`GET /v2/auth/external-providers` | 匿名 | 平台能力，不受任何学校状态与配额影响 |
| `POST /v2/account/contact/send-code`、`POST /v2/account/contact` | 账号 | `{ contact }` → `{ flowId }`；`{ flowId, contact, code }`；已被占用 409 |
| `POST /v2/account/identities/bind`、`…/bind/confirm` | 账号 | `{ provider, returnUrl, codeChallenge }` → 授权地址；回跳带 `bindCode`、`provider`；`{ code, codeVerifier }` 由同一会话确认后写入，无效 400，已属他人 409 |
| `POST …/Auth/refresh` | 匿名 | `{ refreshToken, deviceType }` → `{ accessToken, refreshToken }` |
| `POST …/Auth/logout`、`GET …/Auth/me` | 成员 | 无；`{ schoolSlug, memberId, role }` |
| `POST …/memberships/confirm` | 凭证 | `{ ticket, inviteCode?, deviceType }` → AuthOutcome |
| `POST …/admin-invitations/send-code`、`accept` | 定向邀请 | `{ inviteCode, email }` → `{ flowId }`；`{ flowId, inviteCode, email, code, name?, password? }` → `{ memberId, role, schoolStatus }`，不含会话 |

`AuthOutcome { status, tokens?, memberId?, ticket?, joinPolicy?, currentSchool? { slug, name } }`。`status` 为 `Authenticated`（有 `tokens`）、`EnrollmentRequired`（用 `ticket` 确认入校）或 `BoundElsewhere`（提示转校）。`deviceType` 为 `Web`、`Mobile`、`Desktop`。

## 3. 内容

**Post** `{ id, title, content, images[], author { id, name, avatar }, tagId, tagName, likes, dislikes, watch, isReview, createdAt, updatedAt, isLiked, isDisliked, rejectionReason }`
**Comment** `{ id, postId, parentCommentId, content, images[], author, likes, dislikes, isReview, createdAt, updatedAt, isLiked, isDisliked, rejectionReason }`

`isLiked / isDisliked` 对非成员恒为 `null`。`rejectionReason` 只对作者本人和审核员有值。评论为平铺列表，按时间升序，由客户端组树。

| 方法与路径（`/v2/s/{slug}` 下） | 身份 | 说明 |
| --- | --- | --- |
| `GET /Post?page&pageSize&tagId` | 公开校匿名，否则成员 | 已审核；成员看不到与自己有任一方向屏蔽关系的作者 |
| `GET /Post/search?keyword&tagId&…` | 同上 | 关键词 ≤ 64 字，按字面匹配；空关键词返回空页 |
| `GET /Post/hot?count` | 同上 | 数组，`count` 1–50；仅本校，30 天窗口（可配置）；受热榜开关控制 |
| `GET /Post/mine` | 成员 | 本人全部投稿，含待审 |
| `GET /Post/{id}`、`/Post/{id}/comments`、`/Comment/{id}` | 可见范围内 | 待审只对作者和审核员可见；读取已审核详情计一次浏览 |
| `POST /Post`、`PUT /Post/{id}` | 成员 / 作者 | `{ title ≤128, content ≤1024, tagId?, images? }`，图片 ≤ 9 |
| `POST /Comment` | 成员 | `{ postId, parentCommentId?, content ≤512, images? }`，图片 ≤ 3 |
| `PUT /Comment/{id}` | 作者 | `{ content, images? }` |
| `DELETE /Post/{id}`、`/Comment/{id}` | 作者或审核员 | |
| `POST /Post/{id}/like`、`dislike`，`/Comment/{id}/like`、`dislike` | 成员 | 重复操作取消，赞踩互斥。与帖子或评论作者任一方向屏蔽时返回 404。成功返回 `{ isLiked, isDisliked, likeCount, dislikeCount }` |
| `GET /Post/pending`、`/Comment/pending` | 审核员 | 分页 |
| `PUT /Post/{id}/review`、`/Comment/{id}/review` | 审核员 | `{ approved, reason? }`；结果改变时通知作者一次，不含审核员身份 |
| `PUT /Post/{id}/tag` | 审核员 | `{ tagId }`，`null` 清除 |

`images` 接受附件 `id` 或其 `url`。修改时省略或 `null` 表示保留，`[]` 表示全部移除；保留原图时须一并提交。作者修改后重新待审。

## 4. 成员、标签、通知、举报与评价

| 方法与路径（`/v2/s/{slug}` 下） | 身份 | 说明 |
| --- | --- | --- |
| `GET /members/{id}` | 可见范围内 | 非成员只有 `id, name, avatar`；成员另有 `info, role, joinedAt, postCount, followerCount, followingCount`，看他人时有 `isFollowing, isFollowedBy, isBlocked` |
| `PUT /members/me` | 成员 | `{ name?, info?, avatar? }，省略或传 null 保留原值，昵称不能全为空白，空字符串可清空简介`；`avatar` 为附件，`""` 移除，`null` 保留。只改本校资料 |
| `GET /members/{id}/posts`、`/followers`、`/following`；`GET /members/me/blocks` | posts 同内容范围，其余成员 | 分页；关系项为 `{ id, name, avatar }` |
| `POST /members/{id}/follow` | 成员 | 切换 → `{ isFollowing, followerCount, followingCount }` |
| `PUT`、`DELETE /members/{id}/block` | 成员 | 屏蔽会解除双向关注 |
| `GET /PostTag`；`GET /PostTag/all` | 内容范围；审核员 | `[{ id, name, isActive }]` |
| `POST /PostTag`、`PUT`、`DELETE /PostTag/{id}` | 校管理员 | `{ name ≤32, isActive }`；删除会解除帖子的标签 |
| `GET /admin/sensitive-words`；`POST`、`DELETE …/{id}` | 审核员；校管理员 | `{ word }` → `{ id, word, isEnabled }` |
| `GET /Notification`、`/unread-count` | 成员本人 | 分页；数字 |
| `POST /Notification/read`、`/read-all` | 成员本人 | `{ ids[1..100] }` → 更新条数；任一条不属于本人则整体 404 |
| `GET`、`PUT /Notification/settings` | 成员本人 | `{ enableEmailNotifications, enableHotListPush, enableCommentReplyPush }` |
| `PUT`、`DELETE /Notification/device` | 成员本人 | `{ provider: "jpush" \| "firebase", token ≤512 }`，绑定到**当前会话** |
| `POST /Report` | 成员 | `{ targetType, targetId, reason, description? }`；重复 409，自己的内容 400 |
| `GET /Report?status&targetType`、`PUT /Report/{id}/status` | 审核员 | `{ status: 1 \| 2, resolutionNote? }`；已处理 400 |
| `GET /admin/members`、`/admin/statistics`；`PUT /admin/members/{id}/role`、`/status` | 校管理员 | `{ role }`；`{ suspended, reason }` |
| `POST`、`GET /invitations`，`DELETE /invitations/{id}` | 校管理员 | `{ recipient?, maxUses, validDays }` → `{ code, invitation }`，`code` 只返回一次 |

**教师评价** `/TeacherComment`：`GET /search?keyword`、`/courses?keyword`、`/course/summary?courseName`、`/course/comments?courseName`、`/teacher/summary?teacherName`、`/member/{memberId}`，成员可读，**公开学校的游客也不可读；仅 xauat 保留原公开范围**。`GET /mine`、`POST /`、`PUT /{id}`（作者）、`DELETE /{id}`（作者）；`GET /pending`、`PUT /{id}/review { approved, reason? }`（审核员）。提交体 `{ teacherName ≤64, courseName ≤64, comment? ≤2000, star 1–5 }`；评价项 `{ id, teacherName, courseName, author, comment, star, isReview, createdAt, rejectionReason }`。

## 5. 文件

1. `POST /v2/s/{slug}/File/upload/ticket` → `{ ticket, expiresIn: 600, maxFiles: 9 }`。
2. `POST /v2/s/{slug}/File/upload`，`multipart/form-data`，字段名均为 `file`，凭证放在请求头 **`X-Upload-Ticket`**（不放地址）。每张 ≤ 10 MB；jpg、png、gif、webp，按真实内容识别，GIF 会转为 WebP。返回 `[{ id, url, thumbnailUrl, contentType, size, expiresAt }]`。
3. 2 小时内在发帖、评论或头像中引用，否则清理。`DELETE /File/{id}` 可提前放弃。

- 凭证绑定学校与成员，只能成功使用一次。格式或大小不合格不消耗凭证；配额不足会消耗。
- 附件只能由上传者本人在本校使用一次；引用外链、旧地址、他人或他校附件返回 400。
- `url` 形如 `/v2/s/{slug}/File/{id}`，缩略图加 `?variant=thumbnail`。读取权限等于引用它的帖子或评论；头像限可读该校者。无权与不存在同为 404。
- **`<img src>` 不会携带令牌。** 仅成员可见的图片须带 `Authorization` 请求后以 Blob 或内存图片显示，登出、换号、切校时释放。不得写入共享或离线缓存。
- 响应头：公开内容 `Cache-Control: private, max-age=60`，其他 `private, no-store`；均带 `Vary: Authorization` 与 `nosniff`。存储地址从不返回。
- 旧帖可能含 `/uploads/...` 或旧 CDN 地址，仍可直接打开。因此 `images` 与 `avatar` 要同时支持三种形式：以 `/v2/s/` 开头、相对的 `/uploads/`、绝对地址。

## 6. 通知与推送

站内信 `{ id, userId, title, content, type, targetId, params, isRead, createdAt }`。`params` 带 `$type`：`commentReply`、`postReply` `{ commenterName, bodySnippet }`；`hotList` `{ header, posts[{ id, title }] }`；`review` `{ entityType: post|comment|teacherComment, name, approved, reason }`；`system` `{ message }`。`targetId`：回复、热榜、评论审核为帖子 ID，教师评价审核为评价 ID，其余为相关对象，可能为空。

推送 `data`（值均为字符串）：

| 键 | 内容 |
| --- | --- |
| `type` | `CommentReply`、`PostReply`、`HotList`、`System`、`Review`（名称，不是数字） |
| `schoolSlug` | 目标学校；落地时据此恢复学校并重新鉴权 |
| `deepLink` | 回复与热榜为 `/s/{slug}/post/{id}`，其余为 `/s/{slug}/notifications` |
| `targetId`、`notificationId` | 同站内信 |
| `params` | 私有学校、审核和系统消息固定为 `{}` |

私有学校的标题、正文固定为通用提示，正文须打开应用后读取。设备随会话失效：登出、改密、撤权、转校、停校后不再投递，重新登录后须再次绑定。评论通知在评论**公开后**才产生。

## 7. 平台

M2 已有接口（建校、修改、初始化、邀请、状态变更、转校、申诉、账号、审计）不变。`PATCH /v2/platform/schools/{id}` 新增 `requestLimitPerMinute`、`uploadLimitPerDay`（0 恢复默认）；学校详情新增这两个字段与 `deliveryPaused`。

| 路径（`/v2/platform/schools/{id}` 下，PlatformAdmin） | 说明 |
| --- | --- |
| `GET /status-report` | `{ operations { status, deliveryPaused, membersJoinedLastDay, postsLastDay, pendingReviews, events{}, oldestPendingEventAt, failedByType{} }, alerts[{ kind, detail }] }`，无内容与成员信息 |
| `POST /delivery/pause`、`/delivery/resume` | `{ expectedVersion, reason }` + `Idempotency-Key`；只停该校后台消费与外发 |
| `POST /events/requeue` | `{ reason }` + `Idempotency-Key` → 重排条数 |

`alerts.kind`：`events-failed`、`events-quarantined`、`events-backlog`、`quota-exhausted`、`denied-spike`、`error-spike`。

## 8. V1 下线与 V2 运维

所有学校（包括 xauat）统一使用 `/v2/s/{slug}`。第 3 至 6 节的校内相对路径须拼接该前缀。无前缀业务入口和旧运维别名返回 404，不会自动转发。无法通过 V2 刷新的旧会话需要重新登录。

- 上传使用第 5 节的一次性凭证。推送设备通过 `PUT /v2/s/{slug}/Notification/device` 绑定，Token 最多 512 字符。
- `GET /v2/account` 返回脱敏联系方式。登录态改密使用 `PUT /v2/account/password`，提交 `oldPassword` 和 `newPassword`，仅保留当前会话。
- 日志和 IP 黑名单使用 `/v2/platform/logs`、`/v2/platform/ip-blacklist`。黑名单命中返回 HTTP 429 和业务码 9001。
- 平台管理员调用 `GET /v2/platform/cache/clean` 分批清理各校可重建的 Redis 读取缓存。保留会话、验证码、配额、锁、上传凭证、点赞和浏览计数。实例内存缓存按原有策略失效。
- `POST /v2/platform/cache/clean-sessions?confirmed=true` 单独清理 Redis 会话，包含操作者自己的会话。清理按游标执行，期间新建的会话可能保留。

## 9. 与测试的对应

测试位于 `MarketOurs.Test/Integration/MultiSchoolM3/`，使用真实 JWT 与会话链、Kestrel、SQLite 与 ParadeDB、Redis。

| 合同 | 测试 |
| --- | --- |
| 1.2、3、4 的读取范围与字段 | V22；M2 V08、V13、V14 |
| 3、4 的写入 | V09、V23 |
| 搜索、分页、热榜、课程 | V24 |
| 计数、个人状态、收紧可见范围、Redis 中断 | V25 |
| 5 文件 | V26、V27 |
| 6 推送字段、设备、去重 | V28、V29 |
| 停校 | V18 |
| 7 平台与配额 | V14、V30 |
