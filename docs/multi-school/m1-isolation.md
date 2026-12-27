# M1 · 隔离基础实施说明（T03–T05）

对应 [plan.md](plan.md) M1、[task.md](task.md) T03–T05 与 [test.md](test.md) V04–V09。本文记录已实现的结构、迁移步骤、合成证据和未覆盖的边界；全部证据来自隔离的合成数据，不代替生产脱敏副本演练，也不代替统一 High 审核与完整验收。

## 1. 结构

| 主题 | 实现 |
| --- | --- |
| xauat 固定标识 | `XauatSchool.Id = sch_407ae6932065ba50da0044dd090d3973`，编译期常量，由固定命名空间 `marketours:school:v1:` 与 slug 推导；所有入口同时核对 Id 与 slug |
| 账号与成员 | `users` 仍是平台账号，`school_members` 是内容作者。历史成员 Id 等于旧账号 Id；其他成员独立生成。条件唯一索引 `IX_school_members_AccountId_current` 保证每个账号最多一条 Active/Suspended |
| 新增模型 | 学校、成员、第三方身份、平台角色、邀请及使用记录、转校申请、审计、附件及引用、待投递事件，以及回填批次、检查点、基线、变更日志、对账报告 |
| 旧表 | 13 张旧业务/关系表增加非空且无默认值的 `SchoolId`，表名、列名、主键不变；作者、标签、父评论（同校且同帖）、互动双方、通知接收者均为同校复合外键 |
| 举报 | `ReporterUserId`、`ReviewedByUserId` 原值始终保留；新增可空的 `ReporterMemberId`、`ReviewerMemberId` 承担同校外键，账号删除后置空，不丢举报证据 |
| 标签删除 | 数据库拒绝删除仍被引用的标签；仓储在同一事务内先解除本校 `TagId` 再删除，帖子的 `SchoolId` 不变 |

## 2. 迁移步骤

两次真实 EF 迁移：`MultiSchoolExpansion` 只新增结构；`MultiSchoolTighten` 切换约束。`tighten` 命令随后继续执行 M2 的 `MultiSchoolAccounts` 与 M3 的 `MultiSchoolBusiness`（只增列和表）。应用启动**不会**迁移已有数据库：空库自动安装，其余情况结构不符即退出。

```sh
# 单一操作者逐步执行；--confirm 必须重复数据库名（SQLite 为文件名）。不读取 .env。
dotnet MarketOurs.WebAPI.dll school-migrate expand    --postgres-env TARGET --confirm <db>
dotnet MarketOurs.WebAPI.dll school-migrate backfill  --postgres-env TARGET --confirm <db> --batch <id>
# 停止旧版写入后补差并对账
dotnet MarketOurs.WebAPI.dll school-migrate backfill  --postgres-env TARGET --confirm <db> --batch <id>
dotnet MarketOurs.WebAPI.dll school-migrate reconcile --postgres-env TARGET --confirm <db> --batch <id> --reviewer <name>
dotnet MarketOurs.WebAPI.dll school-migrate tighten   --postgres-env TARGET --confirm <db>
```

1. **扩展**后旧版本应用可继续读写。数据库触发器把 14 张旧表的增删改写入 `school_change_log`，因此兼容期由旧版本继续服务，无须中间版本。
2. **回填**按“仍未归属”查找，不依赖主键顺序；只写归属列和派生表，不改旧字段、不插入或删除旧业务行。每个批次一个事务并保存检查点，同一批次号可反复续跑。
3. **对账**以批次基线加已提交变更重建预期集合，逐表双向差集，并核对成员映射、平台授权清单、外键端点、跨帖回复、重复第三方标识与重名标签。脏数据列为阻塞证据，不自动修复；报告追加保存。统计中另列未验证联系方式的账号数与有歧义的联系方式数，不阻塞迁移，但须人工处理，见 [m2-accounts.md](m2-accounts.md)。
4. **收紧**迁移自身核对：目录仅有 xauat、批次已对账、此后没有未处理变更。任一不满足即失败。
5. **回退**：仅有 xauat 且成员与账号一一对应时可逐级回退；回退后旧批次失效，需新批次重新对账。存在第二校（含 Draft）时，回填、对账、收紧和回退全部拒绝。

PostgreSQL 的收紧在单一事务内完成。SQLite 需要逐表重建，**不是单一事务**，工具会先生成 `*.pre-tighten-<时间>` 备份，失败时恢复该文件。

> 本地已有的 `Data.db` 同样不会被自动升级：启动会报告缺少的迁移，需要先备份再执行上述步骤，或换用新的空库。

## 3. 请求与后台的学校上下文

- `SchoolContext` 不可变，每个作用域只能绑定一次。`MarketContextPool` 是唯一持有原始池的类型，借出必须给出学校，归还时清除；容器中的 `IDbContextFactory<MarketContext>` 在未绑定时拒绝创建会话。
- 所有校内实体有引用上下文实例的全局过滤器，未绑定时查询抛出异常而不是返回全部学校。`SchoolId` 是并发标记，更新和删除语句的匹配条件都包含它。`SaveChanges` 拒绝他校归属、改变归属，以及校内上下文写平台数据。
- 新路由 `/v2/s/{slug}/…` 只由 slug 选校。未知、筹备中、已归档为 404，暂停为 403。旧控制器在显式白名单中固定 xauat；平台控制器不绑定学校。
- 旧入口写账号时，在同一事务内维护同 Id 的 xauat 成员；只同步实际变化的字段。
- 点赞、通知、审核消息携带 `SchoolId`，消费时独立建立作用域；缺校消息记录错误并丢弃，不归入默认学校。

## 4. 最小双校流程

`SchoolPostController`、`SchoolCommentController` 提供列表、详情、待审、发帖、修改、删除、审核与评论。作者取当前成员；业务写入、审计和待审事件同事务提交。成员状态与角色每次请求从数据库读取。

**会话边界**：M1 交付时 `JwtService` 尚不签发学校声明；带学校、成员和代次的真实会话已由 T07 实现，见 [m2-accounts.md](m2-accounts.md)。

## 5. 查询计划与合成基准

每校 5000 帖、本机回环、顺序请求、预热 20 次后取 100 次，Release。仅为相对参考，没有约定 SLA，不代表生产容量。

| 操作 | SQLite p50 / p95 (ms) | PostgreSQL + ParadeDB p50 / p95 (ms) |
| --- | --- | --- |
| 列表首页 20 条（含总数） | 3.65 / 7.28 | 5.59 / 17.21 |
| 列表第 100 页 | 6.05 / 11.79 | 4.83 / 11.05 |
| 详情（含浏览计数） | 0.47 / 1.29 | 3.10 / 5.04 |
| 发帖（含待审事件） | 0.58 / 2.26 | 6.09 / 10.46 |

数值取自本地定向运行 `t05-5`；完整语句、`EXPLAIN (ANALYZE, BUFFERS)` 与 `EXPLAIN QUERY PLAN` 输出保存在每次运行的 TRX 中。不同运行之间有波动。

- PostgreSQL 列表由 `IX_posts_SchoolId_IsReview_CreatedAt_Id` 反向扫描直接取得一页；详情和计数更新使用 `(SchoolId, Id)` 唯一键。总数在两校各占一半时选择顺序扫描，学校数量增加后应复查。
- SQLite 不能把裸布尔条件用作索引等值，列表按 `SchoolId` 定位后临时排序。SQLite 只用于本地开发，保留现状，不为其改写共享查询。

## 6. 留给后续任务的边界

T12–T14 的边界已由 M3 完成，见 [m3-business.md](m3-business.md)。

| 事项 | 任务 |
| --- | --- |
| 附件清单只登记引用，未核验对象是否真实存在；生产副本、真实管理员清单与停写窗口 | T19 |

**估算修正**　T03 的工作量主要在兼容期变更捕获、对账和两种数据库的约束差异，明显高于 T05。新路由所需的隔离由上下文与过滤器承担，后续各控制器迁移的主要成本是 DTO 语义（成员 Id 与账号 Id）和缓存键，建议 M3 按此重新拆分，M5 单独预留脏数据人工处置时间。
