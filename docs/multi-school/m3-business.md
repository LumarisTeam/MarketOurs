# M3 · 业务隔离实施说明（T11–T15）

接口见 [m3-api-contract.md](m3-api-contract.md)。全部证据来自隔离的合成数据；AI、邮件、推送与对象存储均为替身，不代表真实云存储、推送渠道或生产容量已验收。

## 1. 数据与升级

第四个迁移 `MultiSchoolBusiness` 只增加列、一张 `device_bindings` 表和索引，由 `school-migrate tighten` 一并执行；存在第二校时回退被拒绝。

## 2. 缓存键

- 校内键统一由 `SchoolKeys` 生成：`mo:v2:s:{schoolId}:` 加原键名，覆盖详情、热榜、计数、互动集合、关系、标签、敏感词、上传、配额与锁。未绑定学校时抛出，不回退。
- **旧的无校键不再读取，也不迁移。** 互动集合与关系由数据库重建。切换前须停写，等旧进程的点赞队列排空；旧键中尚未落库的浏览数（每帖少于 10）会丢失。旧 `upload_pending` 中尚未清理的临时文件不再自动清理，切换时应核对引用后单独处理。旧键自然过期或由运维按前缀删除，不得清空共享 Redis。
- 缓存不是授权依据。返回缓存的帖子或热榜之前，先向数据库核对审核状态与版本；撤审在所有实例的下一次请求生效。

## 3. 持久事件

点赞、审核、评论通知、热榜与外发都写入 `school_events`，与业务写入同一事务，取代进程内队列。旧消费者类仍在代码中供既有单元测试使用，但不再注册。

- 每校独立领取和退避，按租约加版本号防止重复提交；进程崩溃后由其他实例在租约到期后接手。
- 失败按 5 秒起指数退避，8 次后记为 Failed。归属异常、未知类型或内容损坏记为 Quarantined，不重试。
- 外发先记录交接时间再调用外部服务。**交接后进程崩溃的事件不会重发**，宁可漏发也不重复，状态为 `handoff-outcome-unknown`。
- 停校后不领取、不提交；恢复后逐项重新核对作者、收件人、可见性与设备会话。
- 热榜每天 8 点（服务器本地时间）逐校登记，10 点前重启会补登，每页 500 人并保存游标。

## 4. 私有文件

新接口的对象键为 `schools/{SchoolId}/images/…`，只能经应用读取。

| 环境变量 | 说明 |
| --- | --- |
| `PRIVATE_STORAGE_PROVIDER` | `Local` 或 `S3`；**未设置即不可用**，上传返回 503，学校不能进入 Pilot 或 Active |
| `PRIVATE_STORAGE_PATH` | Local 目录，默认 `private-storage`，须在 Web 根目录之外。需持久卷；多实例须共享 |
| `S3_PRIVATE_BUCKET` | 独立私有桶，须与公开桶不同；沿用现有 S3 凭据 |

每次开内测或正式启用都会写入探针、经应用读回、匿名访问直链和公开 CDN，任一不符即拒绝。Vercel Blob 当前仅有公开访问，不能作为私有存储；它仍可用于旧公开图片。

## 5. 配额、指标与处置

- 默认每校每分钟 6000 请求、每日 5000 次上传，每成员每小时 60 次上传（`SCHOOL_REQUESTS_PER_MINUTE`、`SCHOOL_UPLOADS_PER_DAY`、`MEMBER_UPLOADS_PER_HOUR`），可按校调整。平台按来源的限流叠加，新旧登录入口共用同一额度。
- 指标：`marketours_school_requests_total{school,action,outcome}`、`…_events_total{school,type,result}`、`…_events_pending`、`…_events_oldest_pending_seconds`、`…_alerts{school,alert}`。注册与入校看 `action=SchoolAuth.*`、`SchoolMemberships.Confirm`。`/api/metrics` 含内部学校 ID，应仅对内网开放。
- 处置单校异常：先 `delivery/pause` 停外发；需要停止业务时再 `suspend`；排除后 `events/requeue`，再恢复。

## 6. 已知限制

- 没有约定的服务目标数值，V30 只证明另一校全部成功并记录延迟，不是容量结论。
- 告警中的拒绝与限流计数按实例统计；多实例须在监控系统按指标汇总。
- Redis 中断时公开读取仍可用，但每次请求要等待 Redis 超时，会明显变慢。
- SQLite 的热榜在内存中排序，只适合本地开发。
- 旧入口中，成员修改或删除他人的待审帖子得到 403 而不是 404（沿用原行为，仅限 xauat）。
- 旧应用升级后须重新上报推送令牌才能收到推送。
- 匿名注册头像仍为公开文件，未被引用的会在 30 分钟后清理。
- 已处理的事件不自动清理，需要另定保留期限。
- 新环境变量尚未写入 `.env.example`。

外发超时、断连或服务端 5xx 视为结果不明：事件记为 Failed（`handoff-outcome-unknown`），自动重试与平台重排都不再发送。只有对方明确拒绝才按退避重试。
