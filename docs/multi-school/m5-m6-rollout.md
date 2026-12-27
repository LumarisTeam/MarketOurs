# M5/M6：演练、切换、观察与试点

本文说明 T19–T23 的工具、检查清单与签收格式。**没有执行过任何真实操作**：没有生产迁移、没有创建真实第二校、没有真实签收。真实步骤一律标为 `PENDING_REAL_ENVIRONMENT` 或 `PENDING_APPROVAL`，方案步骤以 [plan.md](plan.md) 为准。

## 工具

`school-rollout` 与 `school-migrate` 一样由程序直接分派，不启动 Web 服务，不读取 `.env` 或应用配置。数据库须显式给出，并用 `--confirm` 复述名称。

| 命令 | 作用 | 是否写入 |
| --- | --- | --- |
| `template <gate>` | 输出空白证据清单，各项均为待办 | 否 |
| `check <gate> … --evidence <清单> --candidate <摘要>` | 核对清单并直接查询数据库事实 | 否，数据库会话由数据库强制为只读 |
| `rollback … --target single\|isolated` | 按当前结构与学校判断可用的回退方向 | 否 |
| `rehearse … --report <新文件>` | V35 合成演练 | 只写自己新建的工作副本，结束时删除 |

退出码：`0` 证据齐备，可交人工决定（`rehearse` 为演练通过）；`2` 阻止；`3` 仅合成检查通过；`1` 命令失败。`0` 也不是批准：工具不提供切换、开校或启用命令，这些操作只能由负责人批准后按现有迁移命令和平台流程执行。

PostgreSQL 连接串经环境变量传入，`--postgres-env` 只写变量名：

```bash
dotnet run --project api/MarketOurs.WebAPI/MarketOurs.WebAPI -- school-rollout check cutover \
  --postgres-env ROLLOUT_TARGET --confirm <数据库名> --evidence <清单.json> --candidate <候选版本 SHA-256>
```

## 开校锁

`POST /v2/platform/schools` 默认返回 409。只有部署时设置 `SCHOOL_CREATION_APPROVAL=<批准记录号>`（至少 8 个字符）并重启实例才会打开。迁移、切换和观察期间不得设置；所有实例须一致。它只控制创建，不替代平台权限、幂等、初始化和状态机检查。每次开校的审计都记录当时生效的批准号、操作者与时间。程序不核实记录号的真伪：设置变量前，须由运营负责人核对观察检查报告，由发布负责人核对批准原件。

目录中只有 xauat 时没有可转入的学校，因此不需要另设转校锁。

## 六道检查

| 检查 | 使用时机 | 数据库事实（不接受填写） |
| --- | --- | --- |
| `prepare` | 生产迁移前 | 旧结构，或已扩展未收紧；没有第二校 |
| `cutover` | 收紧后、恢复写入前 | 迁移齐全、仅 xauat、最近对账通过、无未补差变更、平台管理员与批准清单一致、事件已排空；PostgreSQL 还要求没有其他会话 |
| `observe` | 解除开校锁前 | 切换满 24 小时、切换后有一次完整结束的热榜、无失败或隔离事件、仍仅 xauat |
| `pilot` | Draft → Pilot 前 | 校名、名额与批准值一致；初始化完成；恰好六个模板标签；零业务数据；指定邮箱以定向邀请接任；仅成员可见且邀请制 |
| `activate` | Pilot → Active 前 | 状态为 Pilot；可见范围、准入与策略版本和内测验收时相同；两校均无失败事件；旧字段清理标为独立评审 |
| `activated` | 正式启用后 | 同上，状态为 Active |

以下任一情况都会阻止：缺项、重复项、未知项或未知字段；失败；证据文件缺失、越出清单目录或哈希不符；时间过期（默认 7 天，最长 14 天）或在未来；证据、签收或实例来自其他版本；回滚版本等于候选版本；签收早于最新证据。

- 合成库须带标记表，生产库不能带。两者与清单声明不一致即阻止。
- `Synthetic` 清单最多得到 `SYNTHETIC_ONLY_PENDING_REAL_ENVIRONMENT`，且每一项都要真正执行过。
- 合成签收永远显示 `PENDING_APPROVAL`。
- 工具不能证明签署人身份。`reference` 须指向可追溯的签收记录，由决定人核对原件。
- 清单含负责人邮箱，按私密文件保管，不要提交到仓库。报告不输出邮箱和行内容。

### 证据清单格式

由 `template` 生成后填写。每条证据：

```json
{ "id": "V31", "result": "Passed", "source": "Real", "performedAt": "<ISO 时间>",
  "candidateDigest": "<候选版本 SHA-256>", "artifact": "<清单目录下的相对路径>", "sha256": "<文件 SHA-256>" }
```

每条签收：

```json
{ "role": "school-principal", "decision": "Approved", "source": "Real", "signedBy": "<签收人>",
  "signedAt": "<ISO 时间>", "candidateDigest": "<候选版本 SHA-256>", "reference": "<签收记录>" }
```

## 切换清单（T20）

每步失败即停在原处，修复后可从该步重跑。

1. 确认开校锁关闭；准备平台管理员清单、停写窗口、回滚版本。完成备份并在隔离环境实际恢复。`check prepare`。
2. `school-migrate expand`；部署兼容版本，旧写入实例退出；`backfill` 可中断后以同一批次续跑。
3. 停止写入与定时生产者，排空旧队列，核对 Redis，再次 `backfill` 补差，`reconcile` 必须通过。对账后又有写入时 `tighten` 会拒绝。
4. `tighten`，`grant-platform-admins`；停止全部旧实例，部署候选版本但暂不开放写入，登记 api 与 worker 的实际版本。
5. 停下所有实例后执行 `check cutover`。SQLite 无法列出其他进程的连接，只能依赖实例清单。
6. 恢复 xauat，复核登录、审批、旧链接。旧表和旧字段一律保留。

## 首校观察（T21）

记录旧链接、登录、审批、错误指标、实例版本与旧入口用量。旧入口用量取 `marketours_school_requests_total` 中 `action` 不以 `School` 开头的计数。完成一次热榜周期后执行 `check observe`；通过并获批准后才设置开校批准号。收紧后全量回填入口已关闭，出现第二校（含 Draft）后回填、对账与结构回退都会被拒绝。

## 试点与启用（T22、T23）

校名、slug、负责人邮箱、名额、试点时间、支持渠道全部来自清单参数，代码中没有任何真实学校。生产清单中出现测试标识（如 `test`、`pilot-b`、`.invalid`）会被阻止。

1. 创建 Draft，选择标准模板、仅成员可见、邀请制，设置名额。
2. 初始化；存储失败时学校保留 Draft 和重试位置，修复后以新的幂等键重试。
3. 向指定邮箱发出定向邀请并由本人接任。`check pilot`。
4. 平台流程开启 Pilot。生产未证明私有存储时平台会拒绝。
5. 两端完成加入、发帖、评论、举报、审核和通知，xauat 同步复核。
6. 填写处置人、支持窗口、回滚版本与旧入口用量；两校负责人、平台运营、处置人签收。`check activate`。
7. 平台流程启用后执行 `check activated`，确认可见范围和准入未变。
8. 旧字段清理须另行评审，条件见 plan 第 5 节，不随启用执行。

内测期间任何策略或功能开关变化都会改变策略版本，使原验收失效，须重新验收。

## 回退

| 现状 | `single`（单校程序） | `isolated`（可隔离多校版本） |
| --- | --- | --- |
| 旧结构、已扩展或回填中 | 可以 | 不适用 |
| 已收紧，仅 xauat | 不可以；须先在隔离副本恢复或逐级降级 | 可以 |
| 有第二校，含 Draft | 永久禁止 | 可以：先停受影响学校，保留两校新增数据 |

## 合成演练（T19）

目标须同时满足：名称为 `rehearsal-<32 位随机十六进制>.db`（PostgreSQL 用 `rehearsal_…`）；SQLite 位于系统临时目录且路径不含符号链接，PostgreSQL 在本机非 5432 端口；标记表 `rehearsal_fixture_marker` 的 `Token` 与名称一致；恰好完成 24 个旧迁移。源副本只被读取。

结构回退由数据层的 `OfflineRolloutMaintenance` 执行，并自行重新核对目标：名称为 `work-<同一标识>-<用途>`，标记表与本次运行写入的 `rehearsal_work_copy` 记录均相符，位于临时目录（无符号链接）或本机回环地址的随机端口（不低于 32768），且只能回退到该用途对应的迁移。源副本、备份副本、其他运行的副本和任何真实数据库都会被拒绝。

演练依次覆盖：备份恢复；回填前、回填中、收紧后三次单校回退；提前收紧被拒；中断与续跑；对账；附件清单；仅 Draft 时拒绝单校路径并保留 Draft；两校都有新增数据；停校拒写；注入丢失并被对账发现；从备份恢复后两校行、附件、角色、事件一致；复校后可写。报告含每步实际耗时、样本 SHA-256、对账与未运行项。

一次合成结果（36 行、6 条附件引用，本机）：SQLite 约 1.0 秒，PostgreSQL 约 5.5 秒。样本极小，**不能用来估计生产停写时长**。PostgreSQL 演练以模板复制代替备份文件，不验证 `pg_dump` 或托管备份。

## 测试

`MarketOurs.Test/Integration/MultiSchoolM5M6/` 在 SQLite 与 PostgreSQL 上以真实迁移、Redis、Kestrel 和事件消费者运行，覆盖 V02、V04、V05、V15–V19、V26、V28、V30、V31、V34–V36 中与本阶段有关的部分。邮件、推送、AI 审核、滑块为合成替身；状态机用例的存储核验为替身，真实核验实现另行探测本机存储。

这些是阶段定向用例，不是 V01–V35 全量验收。V31 只覆盖服务端的 Web 与 Mobile 会话，界面证据见 [m4-clients.md](m4-clients.md)。

## 未完成

| 项目 | 状态 |
| --- | --- |
| 同一最终摘要上的 V01–V35 全量验收 | 待统一审核后执行 |
| 完整 Compose 演练 | PENDING_REAL_ENVIRONMENT：本机缺少 `mcr.microsoft.com/dotnet/aspnet:10.0` 与 `axllent/mailpit` 镜像，镜像构建还要联网还原 NuGet 包 |
| 脱敏生产副本的规模、耗时、停写窗口与备份恢复 | PENDING_REAL_ENVIRONMENT |
| 真实旧客户端、真机、域名、OAuth、邮件、推送、私有桶 | PENDING_REAL_ENVIRONMENT |
| 生产切换与首校观察（T20、T21） | PENDING_APPROVAL |
| 真实试点参数、负责人、签收与正式启用（T22、T23） | PENDING_APPROVAL |

人工审核改变结果时与自动审核一样通知作者一次；重复提交相同结果不再通知。
