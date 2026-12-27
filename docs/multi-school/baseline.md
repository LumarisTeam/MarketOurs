# Baseline · M0 数据、入口与多端契约盘点（T01）

> 对应任务：**M0 / T01（数据与入口盘点）** · 关联验收：**V01、V02** · 基线代码提交：`3f577205890f061a157a1fe05d954ed02dfb0e2f`
>
> 本文基于仓库实际源码与 EF Core 快照 [MarketContextModelSnapshot.cs](../../api/MarketOurs.WebAPI/MarketOurs.Data/Migrations/MarketContextModelSnapshot.cs) 盘点，不修改已批准方案需求，不降低发布门禁。

## 1. 历史归属边界与正式验收前提

1. **存量归属冻结**：切换前全部存量业务数据均属于西安建筑科技大学（`xauat`，固定内部学校 ID 记作 `A`）。
2. **正式输入状态（待授权，不可跳过）**：
   - **生产脱敏副本（PostgreSQL/存储清单）**：**正式提供待授权**（M0 阶段严禁读取本地 `.env`、`Data.db`、真实数据库、文件桶或生产凭据）。
   - **有效管理员清单（首批平台管理员账号 ID 清单 + 西建大有效校管理员清单）**：**正式提供待授权**（上线前必须确认至少一名可用平台管理员和一名西建大管理员，禁止按第一位注册用户自动授权）。
3. **合成基线定位**：本阶段提供的纯合成旧库 SQLite 基线（[SyntheticLegacyBaseline.cs](../../api/MarketOurs.WebAPI/MarketOurs.Test/MultiSchool/SyntheticLegacyBaseline.cs)）仅用于验证真实 EF 迁移建库、备份/恢复与 schema/主键/关系对账流水线，**不能代替正式生产脱敏副本与正式上线验收**。

---

## 2. 数据库 Schema 与关系盘点（EF 快照 + 24 个有效迁移）

依据 [MarketContext.cs](../../api/MarketOurs.WebAPI/MarketOurs.Data/MarketContext.cs) 与 [MarketContextModelSnapshot.cs](../../api/MarketOurs.WebAPI/MarketOurs.Data/Migrations/MarketContextModelSnapshot.cs)（ProductVersion `10.0.11`，启用 PostgreSQL `pg_search` 扩展，共 24 个有效迁移 + 1 个失效迁移文件，最新为 `20261118012846_AddCourseCommentIndex`；失效文件见 2.3）。

### 2.1 实体与关联表清单（共 14 张业务/关系表 + 基础设施表）

| 表名 | EF 实体 / DbSet | 主键 | 外键与关系 | 关键索引与唯一约束 | 多校归类 | M1/M5 迁移要点 |
| --- | --- | --- | --- | --- | --- | --- |
| `users` | `UserModel` (`Users`) | `id` (`varchar(64)`) | 被 `posts`、`comments`、`teacher_comments`、`notifications` 及 6 张多对多表引用 | 普通索引：`Email`、`Phone`、`GithubId`、`GoogleId`、`WeixinId`、`OursId`（**均非唯一**） | **平台 + 校内拆分** | 保留作为平台账号；为全量旧账号建立 `xauat` 成员（`Member.Id == User.Id`，`JoinSource=Legacy`）；`Role`（`User`/`Admin`/`School`）按 Design 7.5 拆分（旧 `Admin`→西建大 `SchoolAdmin`，旧 `School`→普通成员待核定）；`PushSettings`/`PushProvider`/`PushToken` 迁至校内/设备绑定；OAuth 字段迁至 `ExternalIdentities` |
| `posts` | `PostModel` (`Posts`) | `Id` (`varchar(64)`) | `UserId -> users(id)` (Cascade)；`TagId -> post_tags(Id)` (SetNull) | ParadeDB `posts_search_idx`（Title/Content 中文分词 + IsReview/TagId/CreatedAt）；`(IsReview, CreatedAt)`、`TagId`、`(UserId, CreatedAt)`、`(IsReview, TagId, CreatedAt)` | **校内** | 补 `SchoolId=A`；复合外键指向 `SchoolMembers(SchoolId, Id)` 与 `PostTags(SchoolId, Id)`；重建带 `SchoolId` 的列表索引与 ParadeDB 索引；`Images` (`text[]`) 登记附件归属 |
| `comments` | `CommentModel` (`Commits`) | `Id` (`varchar(64)`) | `PostId -> posts(Id)` (Cascade)；`UserId -> users(id)` (Cascade)；`ParentCommentId -> comments(Id)` (Cascade) | `ParentCommentId`、`PostId`、`UserId`、`(IsReview, CreatedAt)`、`(PostId, IsReview)` | **校内** | 补 `SchoolId=A`；同校同帖父子外键 `(SchoolId, PostId, ParentCommentId) -> comments(SchoolId, PostId, Id)`；`Images` 登记附件归属 |
| `post_tags` | `PostTagModel` (`PostTags`) | `Id` (`varchar(64)`) | 被 `posts.TagId` 引用 | **全局唯一索引 `Name`** | **校内** | 补 `SchoolId=A`；移除全局 `Name` 唯一约束，改为 `(SchoolId, NormalizedName)` 唯一；保留旧 6 个标签 ID，禁止对 `xauat` 重跑模板种子 |
| `teacher_comments` | `TeacherCommentModel` (`TeacherComments`) | `Key` (`varchar(64)`) | `UserId -> users(id)` (Cascade) | ParadeDB `teacher_comments_search_idx`；`IsReview`、`TeacherName`、`UserId`、`(TeacherName, IsReview)`、`(CourseName, IsReview, CreatedOn)` | **校内** | 补 `SchoolId=A`；作者改指校内成员；所有课程聚合、评分均值与全文搜索在分页前按 `SchoolId` 过滤 |
| `reports` | `ReportModel` (`Reports`) | `Id` (`varchar(64)`) | **无数据库外键**（逻辑引用 `ReporterUserId`、`ReviewedByUserId`、`TargetType + TargetId`） | 唯一索引 `(ReporterUserId, TargetType, TargetId)`；普通索引 `(Status, CreatedAt)` | **校内** | 补 `SchoolId=A`；多态目标可能已删除，基线需单列孤立目标，禁止直接删行；写入前服务端按本校加载目标并生成摘要 |
| `notifications` | `NotificationModel` (`Notifications`) | `Id` (`varchar(64)`) | `UserId -> users(id)` (Cascade)；`TargetId` 与 `Params` JSON 无外键 | `UserId` | **校内** | 补 `SchoolId=A`；接收者改指校内成员；保留已读/未读状态与 `Params` 快照；核对 `TargetId` 与 JSON 内帖子/评论 ID |
| `sensitive_words` | `SensitiveWordModel` (`SensitiveWords`) | `Id` (`uuid`) | 无 | **全局唯一索引 `Word`** | **校内** | 历史词库归 `xauat`（`SchoolId=A`）；改为 `(SchoolId, Word)` 唯一；若需平台公共词库则独立建表，不用空 `SchoolId` |
| `PostModelUserModel` | 隐式多对多（帖子赞） | `(LikePostsId, LikeUsersId)` | `LikePostsId -> posts(Id)`、`LikeUsersId -> users(id)` (Cascade) | `LikeUsersId` | **校内** | M1 改为显式关联实体，补 `SchoolId=A` 与双端同校复合外键 |
| `PostModelUserModel1` | 隐式多对多（帖子踩） | `(DislikeUsersId, DislikesPostsId)` | `DislikeUsersId -> users(id)`、`DislikesPostsId -> posts(Id)` (Cascade) | `DislikesPostsId` | **校内** | 同上；对账时严格区分赞/踩方向 |
| `CommentModelUserModel` | 隐式多对多（评论赞） | `(LikeCommentsId, LikeUsersId)` | `LikeCommentsId -> comments(Id)`、`LikeUsersId -> users(id)` (Cascade) | `LikeUsersId` | **校内** | 同上 |
| `CommentModelUserModel1` | 隐式多对多（评论踩） | `(DislikeUsersId, DislikesCommentsId)` | `DislikeUsersId -> users(id)`、`DislikesCommentsId -> comments(Id)` (Cascade) | `DislikesCommentsId` | **校内** | 同上 |
| `user_follows` | 隐式多对多 `UserModelUserModel` | `(FollowersId, FollowingId)` | 两端均指 `users(id)` (Cascade) | `FollowingId` | **校内** | 改为显式实体，补 `SchoolId=A` 与有向 `(SchoolId, FromMemberId)` / `(SchoolId, ToMemberId)` 复合外键 |
| `user_blocks` | 隐式多对多 `UserModelUserModel1` | `(BlockedById, BlockedUsersId)` | 两端均指 `users(id)` (Cascade) | `BlockedUsersId` | **校内** | 同上，保留有向屏蔽关系 |
| `__EFMigrationsHistory` | EF Core 迁移记录 | `MigrationId` | 无 | 无 | **平台（基础设施）** | 维持框架用途；SQLite 与 PostgreSQL 均须通过真实 `MigrateAsync()` 维护 |
| `DataProtectionKeys` | ASP.NET Core DataProtection | `Id` | 无 | 无 | **平台（基础设施）** | PostgreSQL 模式由 `PersistKeysToPostgres` 维护；SQLite 模式写入 `./keys` |
| `logs/log.db` (`Logs`) | Serilog 生产日志库 | — | 无 | — | **平台（运维）** | 独立 SQLite 文件；见第 8 节未分类/权限阻塞项 |

### 2.2 现有 Schema 与启动行为中的已知结构风险

1. **启动自动迁移吞异常**：[Program.cs](../../api/MarketOurs.WebAPI/MarketOurs.WebAPI/Program.cs#L774-L828) 在启动时自动执行 `MigrateAsync()`、种子 `root` 管理员与 6 个 `PostTags`，并在 `catch` 块吞掉迁移异常继续接收流量。M1（T04）须改为失败拒绝就绪并分离扩展/收紧迁移。
2. **非唯一登录标识**：`users.Email`、`users.Phone` 及四个第三方 ID 均仅为普通索引，历史库可能存在空值、重复值或未验证标识，迁移前须在脱敏副本扫描登记。
3. **无外键多态引用**：`reports` 全部引用字段与 `notifications.TargetId` 无数据库外键，历史已删除目标会形成悬空引用，基线对账须单列但不删除原记录。
4. **ParadeDB 迁移的 SQLite 兼容**：4 个 ParadeDB 迁移均通过 `ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL"` 跳过 SQLite；SQLite 模式下需配置 `RelationalEventId.PendingModelChangesWarning` 忽略（与 `Program.cs` 一致）方可执行真实 `MigrateAsync()`。

### 2.3 迁移文件与 EF 可发现迁移的差集

`Migrations/` 目录包含 24 个有效迁移和 1 个失效迁移文件，EF 只发现并执行有效的 24 个（真实临时 PostgreSQL 的 `__EFMigrationsHistory` 同为 24 条）。

| 失效文件 | 原因 | 处置 |
| --- | --- | --- |
| `20260405000000_AddParadeDBSearch.cs` | 没有 Designer 文件，类上也没有 `[Migration]` / `[DbContext]` 标注，EF 从未发现或执行它 | **已登记例外，保持原样**。其意图已由后续有效迁移（`UpdateParadeDBSearchChinese`、`AddTeacherCommentParadeDBSearch`、`AddPostParadeDBSearch`）实现。**禁止补标注**：否则它会以更早的时间戳成为已有库的待执行迁移 |

`FullPlanFinding11_MigrationClassesVersusEf_DifferenceIsExactlyTheRegisteredException` 以反射比较程序集中的迁移类与 EF 可发现的迁移，差集必须恰好等于上表；新增未标注的迁移会使其失败。

### 2.4 历史跨帖回复检查（只读）

`POST /Comment` 过去不校验父评论是否属于同一帖子，现已拒绝（404）。历史记录用 [cross-post-replies.sql](cross-post-replies.sql) 在只读事务中列出，交由 M1/M5 收紧同帖外键前人工处理；不自动改删。本阶段未对任何生产库执行。

---

## 3. 后端 API、匿名入口与旧路由分类盘点

依据 `api/MarketOurs.WebAPI/MarketOurs.WebAPI/Controllers/*Controller.cs` 与 `Program.cs` 实际路由全量枚举。分类定义：
- **平台（Platform）**：跨校账号、平台级运维/安全、学校目录与平台管理。
- **校内（School）**：按 `SchoolId` 严格隔离的校内业务、成员、审核、统计与校级管理（新路由迁至 `/v2/s/{slug}/...`）。
- **旧版兼容（Legacy-compat → 仅 xauat）**：现有无学校前缀路由，兼容期内仅固定映射到 `xauat`，不得访问第二校，且不得暴露全局账号/跨校操作。

### 3.1 基础设施与非控制器端点（`Program.cs`）

| 路由 | 方法 | 鉴权 | 分类 | 说明 |
| --- | --- | --- | --- | --- |
| `/api/health` | `GET` | 匿名 | **平台** | 健康检查；M1 须纳入迁移就绪检查 |
| `/api/metrics` | `GET` | 匿名（内网/监控） | **平台** | Prometheus 指标；M3 补按校维度标签 |
| `/openapi`、`/scalar` | `GET` | 仅 Development | **平台** | 开发文档端点 |
| `/uploads/**`、`/captcha-images/**` | `GET` | 静态文件（匿名） | **旧版兼容 / 待改造** | `app.UseStaticFiles()` 直出 `wwwroot`；新私有附件须移出 `wwwroot` 并经鉴权代理 |

### 3.2 控制器全量清单（14 个控制器）

| 控制器 | 路由与方法 | 当前鉴权 | 目标分类 | 旧路由兼容策略与风险备注 |
| --- | --- | --- | --- | --- |
| `AuthController` | `POST /Auth/login`、`send-login-code`、`login-by-code`、`register`、`send-registration-code`、`verify-registration` | `[AllowAnonymous]` | **平台 + 校内入校（混合）** | 旧路由仅服务 `xauat`；M2 拆分为平台凭据验证 + `/v2/s/{slug}/...` 统一入校服务 |
| `AuthController` | `POST /Auth/refresh`、`POST /Auth/logout`、`GET /Auth/info` | `refresh` 匿名；`logout`/`info` `[Authorize]` | **平台会话（绑定学校）** | 刷新/登出绑定 `(AccountId, SchoolId, MemberId, Device, Sid)`，刷新禁止换校；旧无校会话按 Plan 3.B.5 仅安全换发 `xauat` 或重登 |
| `AuthController` | `GET /Auth/verify-email`、`POST /Auth/verify-phone`、`forgot-password`、`reset-password`、`resend-verification`、`send-email-code`、`send-phone-code`、`verify-email-code`、`unbind-third-party` | 混合匿名 / `[Authorize]` | **平台** | 找回/重置密码只改平台凭据并撤销会话，不得顺带换校；验证码/流程 ID 绑定学校与场景 |
| `AuthController` | `GET /Auth/captcha-challenge`、`POST /Auth/verify-captcha` | `[AllowAnonymous]` | **平台** | 滑块验证码基础设施 |
| `AuthController` | `GET /Auth/external-providers`、`external-login`、`external-login-callback` | `[AllowAnonymous]`（`external-login` 支持 query `access_token`） | **平台 + 校内策略交集** | 旧路由默认 `xauat`；详见第 5 节 OAuth 回跳盘点 |
| `PostController` | `GET /Post`、`GET /Post/user/{userId}`、`GET /Post/hot`、`GET /Post/{id}`、`GET /Post/{id}/comments/{type?}`、`GET /Post/search` | `[AllowAnonymous]` | **校内**（旧路由：**旧版兼容 → xauat**） | 新接口迁 `/v2/s/{slug}/Post...`；按学校 `ReadPolicy` 与审核状态过滤，禁止按 ID 跨校查找 |
| `PostController` | `POST /Post`、`PUT /Post/{id}`、`DELETE /Post/{id}`、`POST /Post/{id}/like`、`POST /Post/{id}/dislike` | `[Authorize]` | **校内**（旧路由：**旧版兼容 → xauat**） | 作者取当前校成员 `MemberId`，禁止请求体覆盖学校或作者 |
| `PostController` | `PUT /Post/{id}/review`、`POST /Post/{id}/tag` | `[Authorize(Roles = "Admin")]` | **校内（校级管理）** | 改为本校 `SchoolAdmin`/`Moderator` 策略，写校内审计 |
| `CommentController` | `GET /Comment`、`GET /Comment/search`、`GET /Comment/{id}` | `[AllowAnonymous]` | **校内**（旧路由：**旧版兼容 → xauat**） | 按学校可见性过滤 |
| `CommentController` | `POST /Comment`、`POST /Comment/{id}/reply`、`PUT /Comment/{id}`、`DELETE /Comment/{id}`、`POST /Comment/{id}/like`、`POST /Comment/{id}/dislike` | `[Authorize]` | **校内**（旧路由：**旧版兼容 → xauat**） | 校验帖子与父评论同校同帖 |
| `CommentController` | `PUT /Comment/{id}/review` | `[Authorize(Roles = "Admin")]` | **校内（校级管理）** | 改为本校审核策略 |
| `PostTagController` | `GET /PostTag`、`GET /PostTag/{id}` | `[AllowAnonymous]` | **校内**（旧路由：**旧版兼容 → xauat**） | 按学校返回激活标签 |
| `PostTagController` | `GET /PostTag/admin`、`POST /PostTag`、`PUT /PostTag/{id}`、`DELETE /PostTag/{id}` | `[Authorize(Roles = "Admin")]` | **校内（校级管理）** | 改为本校 `SchoolAdmin`；删除/停用不得清空跨表 `SchoolId` |
| `TeacherCommentController` | `GET /TeacherComment/courses`、`course/summary`、`course/comments`、`user/{userId}` | `[AllowAnonymous]` | **校内**（旧路由：**旧版兼容 → xauat**） | 聚合与分页前限 `SchoolId`；新校默认仅成员可见 |
| `TeacherCommentController` | `GET /TeacherComment/search`、`teacher/{teacherName}`、`summary` | **隐式匿名（未标 `[AllowAnonymous]` 也未标 `[Authorize]`）** | **校内**（旧路由：**旧版兼容 → xauat**） | **安全风险**：未显式标注授权特性；M1/M3 须统一受学校 `ReadPolicy` 与功能开关约束 |
| `TeacherCommentController` | `POST /TeacherComment`、`GET /TeacherComment/mine`、`PUT /TeacherComment/{key}`、`DELETE /TeacherComment/{key}` | `[Authorize]` | **校内**（旧路由：**旧版兼容 → xauat**） | 仅本校成员且学校开启教师评价功能时可用 |
| `TeacherCommentController` | `GET /TeacherComment/admin/list`、`admin/pending`、`PUT /TeacherComment/admin/review/{key}` | `[Authorize(Roles = "Admin")]` | **校内（校级管理）** | 改为本校审核策略 |
| `FollowController` | `GET /Follow/users/{userId}/followers`、`following` | `[AllowAnonymous]` | **校内**（旧路由：**旧版兼容 → xauat**） | `userId` 代表校内成员 ID；受学校 `ReadPolicy` 约束 |
| `FollowController` | `POST /Follow/users/{userId}`、`POST /Follow/block/{userId}`、`DELETE /Follow/block/{userId}`、`GET /Follow/block` | `[Authorize]` | **校内**（旧路由：**旧版兼容 → xauat**） | 关注与屏蔽仅限同校成员 |
| `NotificationController` | `GET /Notification`、`unread-count`、`POST {id}/read`、`read-all`、`GET/PUT settings` | `[Authorize]` | **校内**（旧路由：**旧版兼容 → xauat**） | 按当前学校成员读写通知与推送偏好 |
| `ReportController` | `POST /Report` | `[Authorize]` | **校内**（旧路由：**旧版兼容 → xauat**） | 服务端按本校加载目标并生成摘要 |
| `ReportController` | `GET /Report`、`PUT /Report/{id}/status` | `[Authorize(Roles = "Admin")]` | **校内（校级管理）** | 改为本校审核策略 |
| `UserController` | `GET /User/public/{id}` | `[AllowAnonymous]` | **校内**（旧路由：**旧版兼容 → xauat**） | 仅返回校内公开卡片（昵称、头像、成员 ID），不含联系方式 |
| `UserController` | `GET /User/profile`、`PUT /User/profile`、`POST /User/push-token` | `[Authorize]` | **校内（成员资料与设备绑定）** | 资料修改作用于当前校成员；设备推送令牌绑定 `(AccountId, SchoolId, MemberId, Sid)` |
| `UserController` | `PUT /User/password` | `[Authorize]` | **平台** | 修改当前登录平台账号密码并撤销关联会话 |
| `UserController` | `GET /User`、`GET /User/search`、`GET /User/{id}`、`POST /User`、`PUT /User/{id}` | `[Authorize(Roles = "Admin")]` | **拆分：校内成员管理 vs 平台账号管理** | **高风险**：现有接口直接返回/修改全局 `UserModel`；M2 须拆分为本校成员列表（不含登录凭据/外校履历）与平台账号管理，旧版禁止暴露全局账号列表 |
| `UserController` | `DELETE /User/{id}`、`PUT /User/{id}/password` | `[Authorize(Roles = "Admin")]` | **平台（严格平台管理员）** | **高风险**：校管理员严禁删平台账号或重置平台密码，M2 须移入平台策略并从旧校管理入口禁用 |
| `AdminController` | `GET /Admin/overview`、`PUT /Admin/users/{id}/status` | `[Authorize(Roles = "Admin")]` | **拆分：校内统计/校级封禁 vs 平台统计/平台封禁** | 旧路由仅限 `xauat` 校级统计与本校成员冻结；平台级禁用拆至 `/v2/platform/...` |
| `FileController` | `POST /File/upload/key`、`upload/image`、`upload/images`、`upload/stream` | `[Authorize]` | **校内**（旧路由：**旧版兼容 → xauat**） | 附件归属绑定 `(SchoolId, MemberId)`；新上传默认私有 |
| `FileController` | `POST /File/upload/avatar` | `[AllowAnonymous]` | **未分类阻塞（见第 8 节）** | 匿名可上传头像且无学校/成员归属；须确认注册前头像流程并收紧限流与隔离 |
| `CacheController` | `GET /clean`（绝对路径覆盖 `[controller]`） | `[Authorize(Roles = "Admin")]` | **平台** | 扫描并删除 Redis 键；严禁校管理员调用，禁止跨校误删或清空共享实例 |
| `IpBlacklistController` | `GET stats`、`POST add`、`POST remove`、`POST refresh`、`GET check/{ip}` | `[Authorize(Roles = "Admin")]` | **平台** | 全局 IP 黑名单，仅平台管理员可访问 |
| `LogsController` | `GET /Logs`、`statistics`、`POST cleanup`、`GET distribution` | `[Authorize(Roles = "Admin")]` | **平台（阻塞拆分见第 8 节）** | 读取全局 Serilog `logs/log.db`，校管理员不可见 |

---

## 4. 两端客户端契约盘点（Web & Flutter）

### 4.1 Web 应用（`app/webapp`）

- **版本与栈**：`package.json` `version: "0.0.0"`，React 19.2.4 + React Router 7.14.0 + Redux Toolkit 2.11.2 + Vite 8 + Workbox 7.4.1（同时承载用户端与 `/admin/*` 管理后台，无独立 admin 项目）。
- **现有路由（[App.tsx](../../app/webapp/src/App.tsx)）**：
  - 用户公开/业务路由：`/`、`/hot`、`/teacher-comments`、`/teacher-comments/course`、`/post/:id`、`/tag/:id`、`/post/create`、`/notifications`、`/login`、`/login-callback`、`/register`、`/forgot-password`、`/profile`、`/following`、`/user/:id`、`/profile/reset-password`、`/terms`、`/privacy`。
  - 管理后台路由：`/admin`（index、`users`、`posts`、`tags`、`comments`、`teacher-comments`、`logs`、`blacklist`、`reports`），由 `AdminShell`/`AdminGuard` 控制。
  - **多校目标**：新增 `/s/{slug}/...`、`/s/{slug}/admin`、`/platform/schools`；旧无校路径仅兼容映射 `xauat`。
- **API 客户端（[apiClient.ts](../../app/webapp/src/services/apiClient.ts)）**：
  - 无学校前缀，直接拼接 `${BASE_URL}${path}`；`401` 时调用 `/Auth/refresh` 并全局共享单个 `refreshPromise`（未按学校/会话版本隔离）。
  - XHR 上传 `postStream` 同样直连旧路径。
- **分享链接（[postShare.ts](../../app/webapp/src/lib/postShare.ts)）**：固定生成 `${origin}/post/${postId}`（M4 改为 `/s/{slug}/post/${postId}`）。
- **Service Worker（[sw.ts](../../app/webapp/src/sw.ts)）**：
  - **高风险隔离缺陷**：对所有 `/api/` GET 启用 `StaleWhileRevalidate`（`api-cache`），对所有 `request.destination === 'image'` 启用 `CacheFirst` 且 `ignoreSearch: true`（`image-cache`）。私有 API、签名图片链接、认证接口与换号/切校后缓存存在直接串校/泄露风险，M4（T17）须收紧白名单并在激活/登出时清旧缓存。

### 4.2 Flutter 移动/桌面端（`app/mobile_app`）

- **版本与栈**：`pubspec.yaml` `version: 1.0.0+5`，GoRouter 18.1 + Riverpod 3.3 + Dio 5.7 + JPush 3.5 + `cached_network_image` 3.4 + `feedback_sdk`。
- **现有路由与深链（[app_router.dart](../../app/mobile_app/lib/router/app_router.dart)）**：
  - `/splash`、`/login`、`/login/verify`、`/register`、`/register/verify`、`/forgot-password`、`/reset-password`、`/oauth-webview`、`/`、`/notifications`、`/teacher-comments`、`/teacher-comments/course`、`/profile`、`/feedback`、`/profile/bindings`、`/settings/permissions`、`/following`、`/user/:userId`、`/post/create`、`/post/:postId`、`/terms`、`/privacy`。
  - OAuth 自定义回跳 scheme：`marketours://`。
- **API 服务（[api_service.dart](../../app/mobile_app/lib/services/api_service.dart)）**：单实例 `Dio`，无学校路径前缀，未在切校时取消在途请求或校验响应学校归属。
- **分享服务（[share_service.dart](../../app/mobile_app/lib/services/share_service.dart)）**：固定拼装 `https://lumalis.luckyfishes.site/post/$postId`（旧链接兼容 `xauat`，新版本迁 `/s/{slug}/post/$postId`）。
- **硬编码学校（[main.dart](../../app/mobile_app/lib/main.dart#L27-L35)）**：启动时 `FeedbackSdk.init(..., school: 'xauat')` 写死为 `xauat`；M4（T18）须按当前学校动态配置，第三方 SDK 不支持切换时对非匹配学校关闭反馈入口。
- **旧版客户端兼容边界**：`<= 1.0.0+5` 旧版本仅允许访问 `xauat` 旧兼容路由，不得进入第二校；第二校入校/深链需提示升级客户端。

### 4.3 小程序占位（`app/mini_app`）

- 当前为空占位目录，未实现业务代码；纳入未上线范围记录，不作为 M0 放行路径。

---

## 5. OAuth 回跳与外部认证盘点

依据 [Program.cs](../../api/MarketOurs.WebAPI/MarketOurs.WebAPI/Program.cs#L180-L497) 与 [AuthController.cs](../../api/MarketOurs.WebAPI/MarketOurs.WebAPI/Controllers/AuthController.cs#L355-L580)：

| 项 | 当前实现 | 归类 | 多校改造要求（M2 T06） |
| --- | --- | --- | --- |
| 回调路径 | `/Auth/signin-github`、`/Auth/signin-google`、`/Auth/signin-weixin`、`/Auth/signin-ours` + 内部 `/Auth/external-login-callback` | **平台（回调端点）+ 校内策略** | 回调路径可保持稳定，但受保护的一次性 `state`/`AuthenticationProperties` 必须绑定 `school_id`、`purpose`、发起会话与 `returnUrl`，禁止通过回调参数换校 |
| Cookie 与状态 | Cookie Scheme `"OAuth2"`（30 分钟滑动）；`mo_oauth_return` Cookie（15 分钟）保存回跳 URL | **平台** | 回调结束后清理 Cookie；防止并发/跨校 state 重放 |
| 允许回跳域名 | 相对路径 `/...`、`marketours://`、`localhost`、`*.zeabur.app`、`*.xauat.site`、`*.luckyfishes.site` | **平台** | 保持白名单校验，回跳 URL 不得覆盖 `state` 中绑定的学校 |
| 绑定模式 Token 传递 | `Program.cs` `OnMessageReceived` 允许 `/Auth/external-login` 从 query 读取 `access_token` | **旧版兼容（高风险）** | M2 逐步替换为短期流程凭证，避免 URL 暴露长期 JWT |
| 首登匹配与自动合并 | `LoginService.LoginWithOAuthAsync` 支持按邮箱自动查找合并并自动建号 | **待改造（高风险）** | M2 改为先按 `(ProviderNamespace, Subject)` 匹配，邮箱撞老账号须先验证原账号再显式绑定，禁止静默合并 |

---

## 6. 后台任务与进程内队列盘点

依据 [ServiceCollectionExtensions.cs](../../api/MarketOurs.WebAPI/MarketOurs.WebAPI/Extensions/ServiceCollectionExtensions.cs#L29-L36)：

| 后台服务 | 依赖队列 / 触发周期 | 归类 | 当前跨校缺口与 M3 改造要点 |
| --- | --- | --- | --- |
| `LikeSyncBackgroundService` | `LikeMessageQueue`（进程内 Channel） | **校内** | 消息体无 `SchoolId`；须携带 `SchoolId`、`EventId`、`MemberId`，消费时建立独立学校上下文并复核归属 |
| `NotificationSyncBackgroundService` | `NotificationMessageQueue`（进程内 Channel） | **校内** | 无 `SchoolId` 与事件去重；须按校隔离，停校暂停投递，私有推送仅发通用提示 |
| `ReviewBackgroundService` | `ReviewMessageQueue`（进程内 Channel） | **校内** | 审核与清缓存未带 `SchoolId`；须按校加载敏感词与审核开关，清缓存仅失效目标校键 |
| `DailyHotListBackgroundService` | 每日 08:00 定时任务 | **校内** | 当前 `postRepo.GetHotAsync(5)` 为全站榜，`userRepo.GetAllAsync(1, 1000)` 仅取第 1 页 1000 人；须改为逐校取榜、逐页分页（覆盖 >1000 订阅）、按 `(SchoolId, Date, MemberId)` 去重 |
| `UploadKeyCleanupService` | 每 5 分钟读取过期索引 `upload_pending` | **校内** | 只删除超过有效期、从未发布且数据库无引用的上传；未过期的密钥与文件保留（此前的实现会删除未过期密钥的文件）。仍为全局处理且无归属表；须按校登记附件归属并仅清理本校未认领临时文件 |

---

## 7. 附件、直链与缓存键盘点

### 7.1 存储提供方与直链

| 存储实现 | 启用条件 (`STORAGE_PROVIDER`) | 对象路径 / 直链形式 | 当前可见性 | 归类与改造要求（M3 T13） |
| --- | --- | --- | --- | --- |
| `LocalStorageService` | `Local`（同时作为其他实现的本地删除回退） | `wwwroot/uploads/{subFolder}/{guid}{ext}` → `/uploads/...` | **公网静态直出（无鉴权）** | 旧 `xauat` 公开 URL 单列清单保留；新私有附件移出 `wwwroot`，前缀 `schools/{SchoolId}/`，经鉴权代理访问并禁共享缓存 |
| `S3StorageService` | `S3` | `{BasePrefix}/{subFolder}/{guid}{ext}` → CDN / Endpoint / S3 直链 | 取决于桶 ACL（当前按直链拼装） | 新增 `schools/{SchoolId}/` 前缀与私有桶访问控制，登记附件归属表 |
| `VercelBlobStorageService` | 默认（非 `S3` 且非 `Local`） | `{BaseUrl}/{subFolder}/{guid}{ext}`，头 `x-vercel-blob-access: public` | **公开直链** | 不满足第二校私有图片要求；第二校试点前须切至支持私有的对象存储或代理链路 |

### 7.2 缓存键、分布式锁与限流键全量盘点

依据 [CacheKeys.cs](../../api/MarketOurs.WebAPI/MarketOurs.DataAPI/Configs/CacheKeys.cs) 以及在其外直接拼键的 `LikeManager.cs`、`FollowService.cs`、`LuckyVerifyClient.cs`、`SensitiveWordService.cs`、`PostTagService.cs`、`IpBlacklistCacheService.cs`、`RateLimitService.cs`、`CacheController.cs`：

| 键 / 模式 | 存储层 | 来源 | 分类 | M3 隔离要求 |
| --- | --- | --- | --- | --- |
| `post_mem_{id}` / `post_dist_{id}` | Memory / Redis | `CacheKeys` | **校内** | 改为 `mo:v2:s:{schoolId}:post:{visibility}:{id}`，仅存公共字段 |
| `hot_posts_mem_{count}` / `hot_posts_dist_{count}` | Memory / Redis | `CacheKeys` | **校内** | 改为 `mo:v2:s:{schoolId}:hot:{visibility}:{count}` |
| `post_comments_{postId}` | Memory | `CacheKeys` | **校内** | 带 `schoolId` 与可见性维度 |
| `post:{id}:watch` | Redis | `CacheKeys` | **校内** | 带 `schoolId`，浏览计数仅授权读取后递增 |
| `comment_mem_{id}` / `comment_dist_{id}` | Memory / Redis | `CacheKeys` | **校内** | 带 `schoolId` |
| `post:{id}:likes` / `post:{id}:dislikes` / `comment:{id}:likes` / `comment:{id}:dislikes` | Redis Set | `CacheKeys` | **校内** | 带 `schoolId`，成员 ID 集合按校隔离 |
| `user:{userId}:following` / `user:{userId}:followers` | Redis Set | `CacheKeys` / `FollowService` | **校内** | 关注与粉丝集合；带 `schoolId`，键与成员 ID 均为 `memberId` |
| `user:{userId}:blocked` | Redis Set | `CacheKeys` / `FollowService` | **校内** | 有向屏蔽集合；带 `schoolId`，键与成员 ID 均为 `memberId` |
| `user:{userId}:follow_stats` | Memory | `CacheKeys` / `FollowService` | **校内** | 关注/粉丝计数的本地缓存；带 `schoolId`，与所属集合键同时失效 |
| `upload_key:{key}` | Redis（TTL 30 分钟） | `CacheKeys` / `UploadKeyService` | **校内** | 只记录该密钥上传过的 URL；绑定 `schoolId` 与 `memberId`，禁止跨校认领 |
| `upload_pending` / `upload_cleaned` | Redis ZSET（无 TTL） | `CacheKeys` / `UploadKeyService` | **校内** | 未发布上传的过期索引与清理标记，按 URL 原子认领/清理；带 `schoolId`，并由附件归属表（T13）取代 URL 级证明 |
| `access_token:{userId}_{deviceType}` / `refresh_token:{refreshToken}` | Redis | `CacheKeys` | **平台会话（绑定学校）** | 绑定 `(AccountId, SchoolId, MemberId, Device, Sid, Version)`，Redis 不可用时拒绝无法确认的受限会话 |
| `verify_token:{token}` / `reset_token:{token}` / `pre_reg_data:{token}` / `reg_code:{token}` / `login_code:{account}` | Redis | `CacheKeys` | **平台 + 校内场景绑定** | 载荷与键共同绑定学校、场景、收件人与流程 ID |
| `lucky_verify_proof:{scene}:{proof}` / `lucky_verify:{scene}:{normalizedEmail}` | Redis | `CacheKeys` | **平台 + 校内场景绑定** | 由 MarketOurs 服务端绑定挑战与 `SchoolId` |
| `captcha_challenge:{token}` / `captcha_token:{token}` | Redis | `CacheKeys` | **平台** | 滑块验证码 |
| `ip_blacklist` / `ip_blacklist_memory` | Redis / Memory | `IpBlacklistCacheService` | **平台** | 全局 IP 黑名单 |
| `ratelimit:{policy}:{identifier}` / `ratelimit:{policy}:sw:{identifier}` / `ratelimit:{policy}:sw:{identifier}:seq` | Redis / Memory | `RateLimitService` | **平台 + 校级配额叠加** | 固定窗口、滑动窗口与其序号键；保留全局账号/来源限流，M3 叠加按校限额 |
| `post:{id}:likes:known-empty` 等（四类点赞/点踩集合键 + `:known-empty`） | Redis | `LikeManager` | **校内** | 已知空集合标记，区分冷缓存；必须与所属集合键同时带 `schoolId` 并同时失效 |
| `lock:like:{targetId}:{userId}` | Redis 锁（5 秒） | `LikeManager` | **校内（锁）** | 带 `schoolId`，`userId` 改为 `memberId` |
| `lock:follow:{followerId}:{followingId}` / `lock:block:{blockerId}:{blockedId}` | Redis 锁（5 秒） | `FollowService` | **校内（锁）** | 带 `schoolId`，两端均为本校 `memberId` |
| `lucky_verify:{scene}:{normalizedEmail}:lock` | Redis 锁（30 秒） | `LuckyVerifyClient` | **平台 + 校内场景绑定（锁）** | 与所保护的绑定键使用相同的学校、场景维度 |
| `lucky_verify:{scene}:{normalizedEmail}:recovery-gate` | Redis（20 秒，不提前释放） | `LuckyVerifyClient` | **平台** | 匿名找回的按账号节流；找回只针对平台凭据，保持跨校共享 |
| `ai_sensitive_word_filter` | Memory | `SensitiveWordService` | **校内** | 整库敏感词过滤器；改为每校一份，改词只失效目标校 |
| `post_tags_active` / `post_tags_all` | Memory | `PostTagService` | **校内** | 带 `schoolId`，标签按校隔离 |
| `token:*`、`refresh:*`、`user:*`、`oauth:auth:*`、`blacklist:refresh:*` | Redis（清理扫描） | `CacheController` (`/clean`) | **旧版兼容 / 平台清理风险** | 与 `CacheKeys.cs` 实际前缀不一致；须改为受控平台工具且禁止清空共享实例 |

---

## 8. 未分类 / 待确认阻塞清单（不放行）

以下项目在 M0 阶段已识别为阻塞或待授权项，在明确方案并落测试前不得放行上线：

| 编号 | 阻塞项 | 位置 | 当前状态 | 解除条件 |
| --- | --- | --- | --- | --- |
| **BLK-01** | **生产脱敏副本未正式提供** | 运维/生产库与对象存储 | **正式提供待授权** | 经正式授权导出脱敏副本、对象清单与历史异常表，完成 V02 正式恢复与对账 |
| **BLK-02** | **有效平台管理员与西建大管理员清单未提供** | 部署配置 / `users` | **正式提供待授权** | 运维与运营确认首批平台管理员账号 ID 清单及西建大有效校管理员清单 |
| **BLK-03** | **匿名头像上传接口无学校与身份边界** | `POST /File/upload/avatar` (`FileController.cs`) | **未分类阻塞** | 明确注册流程中头像上传是否改用短期预注册/入校凭证或仅登录后上传，并纳入 `schools/{SchoolId}/` 隔离与限流 |
| **BLK-04** | **教师评价部分查询接口隐式匿名** | `GET /TeacherComment/{search,teacher/{name},summary}` | **安全缺口阻塞** | M1/M3 显式纳入学校 `ReadPolicy` 与功能开关授权链，禁止绕过仅成员可见策略 |
| **BLK-05** | **全局管理接口与校级管理混用** | `UserController` (`DELETE /{id}`, `PUT /{id}/password`, `GET /User`)、`AdminController`、`LogsController`、`CacheController` | **权限拆分阻塞** | M2（T07）将平台管理与校级管理彻底拆离为独立策略与路由前缀 |
| **BLK-06** | **Web Service Worker 跨校与登出缓存泄露** | `app/webapp/src/sw.ts` | **客户端隔离阻塞** | M4（T17）移除 `/api/` 通用缓存与 `ignoreSearch: true` 全图缓存，按公开白名单缓存并在登出/激活时清理 |
| **BLK-07** | **Flutter 反馈 SDK 硬编码 `xauat`** | `app/mobile_app/lib/main.dart` | **客户端隔离阻塞** | M4（T18）按当前学校配置或对非匹配学校关闭反馈入口 |
| **BLK-08** | **小程序占位目录未实现** | `app/mini_app/` | **未实现（非放行路径）** | 保持不发布，后续若启动须独立走多校验收 |

---

## 9. M0 严格门禁与实际测试执行入口（T02 / V01–V03）

严格发布门禁禁止仅凭 `dotnet test` 退出码或仅过滤单元用例放行，必须同时满足：**真实临时容器执行通过** + **真实 TRX 报告通过固定必测清单脚本校验**。

### 9.1 严格模式执行入口（包含真实临时容器与 V01–V03）

```sh
# 1. 严格模式运行 M0 全部必测项（V01 门禁 + V02 合成旧库基线 + V03 双校夹具 + 真实 Testcontainers 容器核验）
#    产物外置到 /tmp，禁止手工修改 TRX
MARKETOURS_REQUIRE_INTEGRATION=1 dotnet test api/MarketOurs.WebAPI/MarketOurs.Test/MarketOurs.Test.csproj \
  --filter "Category=MultiSchoolGate|Category=MultiSchoolBaseline|Category=MultiSchoolFixture|Category=MultiSchoolEnvironment" \
  --results-directory /tmp/marketours-m0-trx \
  --logger "trx;LogFileName=m0-strict.trx"

# 2. 严格校验真实 TRX（核验 Counters 与 UnitTestResult 一致性、零跳过/失败/未知/重复、全部固定必测名及真实容器用例）
python3 scripts/verify_m0_trx.py /tmp/marketours-m0-trx/m0-strict.trx
```

### 9.2 TRX 校验脚本自测入口

```sh
python3 -m unittest -v scripts/test_verify_m0_trx.py
```

### 9.3 门禁边界与失败分类约束

1. **普通开发模式 vs 严格模式**：仅当 `MARKETOURS_REQUIRE_INTEGRATION` 为空、`0`、`false`、`no` 时处于明确普通开发模式；`1`、`true`、`yes` 及任何未知非空值均进入严格门禁（fail-closed，不得静默降级）。
2. **独立失败诊断**：`TestAssemblySetup.GlobalSetup` 严格区分 Phase 1 Docker 不可用（`DOCKER_UNAVAILABLE`）、Phase 2 数据库迁移失败（`MIGRATION_FAILED`）、ParadeDB 扩展缺失/无效（`PARADEDB_EXTENSION_MISSING`）与 Phase 3 临时 Redis 连接/版本异常（`REDIS_UNAVAILABLE`）；其中迁移失败、ParadeDB 缺失与 Redis 异常在任何模式下均直接 `Fail`，且即使无派生类 `[SetUp]` 执行也会直接阻断。
3. **真实临时容器不可跳过**：[MultiSchoolEnvironmentIntegrationTests.cs](../../api/MarketOurs.WebAPI/MarketOurs.Test/Integration/MultiSchoolEnvironmentIntegrationTests.cs) 位于 `MarketOurs.Test.Integration`（`TestAssemblySetup` `[SetUpFixture]` 作用域）内并强制不可跳过，仅读取临时 Testcontainers 元数据核验真实 PostgreSQL、ParadeDB、Redis 版本、随机映射端口及实际 EF Core 迁移，不虚构版本、不触及生产或共享实例。
4. **防滤镜绕过**：若仅用 `--filter` 运行单元分类而漏掉 `MultiSchoolEnvironmentIntegrationTests`，`scripts/verify_m0_trx.py` 会因缺失固定必测容器用例而返回非零退出码并阻断放行。

