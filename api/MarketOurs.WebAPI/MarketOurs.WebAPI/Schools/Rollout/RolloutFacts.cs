using System.Globalization;
using MarketOurs.Data.DataModels;
using MarketOurs.Data.Schools;
using MarketOurs.DataAPI.Services;

namespace MarketOurs.WebAPI.Schools.Rollout;

/// <summary>直接从目标数据库只读查询的事实。清单填写与事实冲突时以事实为准。</summary>
public static class RolloutFacts
{
    private static readonly string[] BusinessTables =
    [
        "posts", "comments", "teacher_comments", "reports", "notifications", "sensitive_words", "attachments", "attachment_references",
        "user_follows", "user_blocks", "PostModelUserModel", "PostModelUserModel1", "CommentModelUserModel", "CommentModelUserModel1", "school_events", "device_bindings"
    ];

    public static async Task<IReadOnlyList<RolloutCheck>> CollectAsync(RolloutGate gate, RolloutDatabase database, EvidenceManifest manifest, DateTimeOffset now)
    {
        var checks = new List<RolloutCheck>();
        var parameters = manifest.Parameters;
        var tables = await database.TablesAsync();
        var marked = tables.Contains(RolloutDatabase.MarkerTable);
        Check("environment", marked == (manifest.Environment == RolloutEnvironment.Synthetic), "合成标记与声明的环境不一致");

        var (applied, known) = (await database.AppliedMigrationsAsync(), database.KnownMigrations());
        if (gate.Name == "prepare")
        {
            var stage = applied.LastOrDefault();
            Check("schema", applied.SequenceEqual(known.Take(applied.Count)) && stage is SchoolSchema.LegacyBaselineMigration or SchoolSchema.ExpansionMigration, "须为旧结构或已扩展未收紧的结构");
            if (tables.Contains("schools")) await SingleSchoolAsync();
            return checks;
        }

        Check("schema", applied.SequenceEqual(known), "迁移历史与候选版本不一致");
        if (!applied.SequenceEqual(known)) return checks;

        switch (gate.Name)
        {
            case "cutover":
                await SingleSchoolAsync();
                await ReconciledAsync();
                await AdministratorsAsync();
                Check("events-drained", await database.CountAsync("SELECT COUNT(*) FROM \"school_events\" WHERE \"Status\" <> 'Delivered'") == 0, "仍有未完成事件");
                if (!database.IsSqlite)
                    Check("writers", await database.CountAsync("SELECT COUNT(*) FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid() AND backend_type = 'client backend'") == 0, "仍有其他会话连接数据库");
                break;
            case "observe":
                await SingleSchoolAsync();
                await ReconciledAsync();
                await EventsHealthyAsync(XauatSchool.Id);
                Check("legacy-traffic", Count("legacyRequestCount"), "旧入口请求量须为非负整数");
                var cutover = Time("cutoverAt");
                Check("observation-window", cutover != null && now - cutover >= TimeSpan.FromHours(24), "切换后不足一个完整日周期");
                var day = parameters.GetValueOrDefault("hotListDate") ?? "";
                Check("hot-list-cycle", cutover != null && DateOnly.TryParseExact(day, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && date >= DateOnly.FromDateTime(cutover.Value.Date) &&
                    await database.CountAsync("SELECT COUNT(*) FROM \"school_events\" WHERE \"SchoolId\" = @school AND \"Type\" = @type AND \"TargetId\" = @day AND \"Status\" = 'Delivered'",
                        ("school", XauatSchool.Id), ("type", SchoolEvents.HotList), ("day", day)) == 1 &&
                    await database.CountAsync("SELECT COUNT(*) FROM \"school_events\" WHERE \"SchoolId\" = @school AND \"Type\" IN ('delivery.push', 'delivery.email', 'notification.requested') AND \"Status\" IN ('Pending', 'Processing')", ("school", XauatSchool.Id)) == 0,
                    "切换后没有一次完整结束的热榜");
                break;
            case "pilot":
                await PilotAsync();
                break;
            default:
                await ActivationAsync(gate.Name == "activated" ? SchoolStatus.Active : SchoolStatus.Pilot);
                break;
        }

        return checks;

        void Check(string id, bool condition, string problem) => checks.Add(new("fact:" + id, condition ? CheckState.PASSED : CheckState.FAILED, condition ? "" : problem));

        bool Count(string name) => long.TryParse(parameters.GetValueOrDefault(name), NumberStyles.None, CultureInfo.InvariantCulture, out _);

        DateTimeOffset? Time(string name) => DateTimeOffset.TryParse(parameters.GetValueOrDefault(name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;

        async Task SingleSchoolAsync() => Check("single-school",
            (await database.RowsAsync("SELECT \"Id\", \"Slug\" FROM \"schools\"")).Select(r => (r[0], r[1])).SequenceEqual([(XauatSchool.Id, XauatSchool.Slug)]), "目录中必须只有 xauat");

        async Task ReconciledAsync()
        {
            var latest = await database.RowsAsync("SELECT r.\"Passed\", b.\"Status\" FROM \"school_reconciliation_reports\" r JOIN \"school_backfill_batches\" b ON b.\"Id\" = r.\"BatchId\" ORDER BY r.\"CreatedAt\" DESC, r.\"RunNumber\" DESC LIMIT 1");
            Check("reconciled", latest is [["1" or "True", _]], "最近一次对账未通过或不存在");
            Check("backfill-changes", await database.CountAsync("SELECT COUNT(*) FROM \"school_change_log\" WHERE \"ProcessedBatchId\" IS NULL AND \"BaselineBatchId\" IS NULL") == 0, "仍有未补差的变更");
        }

        async Task AdministratorsAsync()
        {
            var expected = (parameters.GetValueOrDefault("platformAdmins") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
            var actual = (await database.RowsAsync("SELECT \"AccountId\" FROM \"platform_roles\" WHERE \"RevokedAt\" IS NULL AND \"Role\" = 'PlatformAdmin'")).Select(r => r[0]!).ToHashSet();
            Check("platform-admins", expected.Count > 0 && expected.SetEquals(actual), "平台管理员与批准清单不一致");
        }

        async Task EventsHealthyAsync(string school) => Check("events:" + school,
            await database.CountAsync("SELECT COUNT(*) FROM \"school_events\" WHERE \"SchoolId\" = @school AND \"Status\" IN ('Failed', 'Quarantined')", ("school", school)) == 0, "存在失败或隔离的事件");

        async Task<string?[]?> SchoolAsync()
        {
            // 资料必须来自清单参数；测试标识不得用于生产。
            var (name, slug) = (parameters.GetValueOrDefault("schoolName") ?? "", parameters.GetValueOrDefault("schoolSlug") ?? "");
            if (manifest.Environment == RolloutEnvironment.Production)
                Check("real-parameters", !new[] { name, slug, parameters.GetValueOrDefault("principalEmail") ?? "", parameters.GetValueOrDefault("supportChannel") ?? "" }
                    .Any(v => new[] { "测试", "test", "synthetic", "pilot-b", "example.", ".invalid" }.Any(m => v.Contains(m, StringComparison.OrdinalIgnoreCase))), "仍在使用测试标识");
            var rows = await database.RowsAsync("SELECT \"Id\", \"Name\", \"Status\", \"ReadPolicy\", \"JoinPolicy\", \"ProvisioningStatus\", \"TemplateId\", \"MemberLimit\", \"PolicyVersion\" FROM \"schools\" WHERE \"Slug\" = @slug AND \"Id\" <> @xauat",
                ("slug", slug), ("xauat", XauatSchool.Id));
            Check("school", rows.Count == 1 && rows[0][1] == name, "学校不存在或名称不符");
            if (rows.Count != 1) return null;
            var school = rows[0];
            Check("provisioned", school[5] == "Ready" && school[6] == SchoolTemplate.CampusV1.Id, "初始化未完成");
            Check("member-limit", school[7] != null && school[7] == parameters.GetValueOrDefault("memberLimit"), "名额未设置或与批准值不同");
            var (start, end) = (Time("pilotStart"), Time("pilotEnd"));
            Check("pilot-window", start < end && (gate.Name != "pilot" || end > now), "试点时间无效或已经结束");

            // 首任管理员：由发往指定邮箱的定向邀请接任，且仍然有效。
            Check("principal", await database.CountAsync("""
                SELECT COUNT(*) FROM "school_invites" i
                JOIN "school_invite_uses" u ON u."InviteId" = i."Id"
                JOIN "school_members" m ON m."SchoolId" = i."SchoolId" AND m."AccountId" = u."AccountId"
                WHERE i."SchoolId" = @school AND i."Purpose" = 'SchoolAdmin' AND i."RecipientDigest" = @recipient AND m."Status" = 'Active' AND m."Role" = 'SchoolAdmin'
                """, ("school", school[0]!), ("recipient", SchoolDigests.Recipient(parameters.GetValueOrDefault("principalEmail") ?? ""))) == 1, "指定负责人尚未以定向邀请接任");
            return school;
        }

        async Task PilotAsync()
        {
            if (await SchoolAsync() is not { } school) return;
            Check("status", school[2] == nameof(SchoolStatus.Draft), "学校不在筹备状态");
            Check("policy", school[3] == nameof(SchoolReadPolicy.MembersOnly) && school[4] == nameof(SchoolJoinPolicy.Invite), "内测前须为仅成员可见与邀请制");
            var tags = await database.RowsAsync("SELECT t.\"TemplateKey\", t.\"Name\", (SELECT COUNT(*) FROM \"post_tags\" o WHERE o.\"Id\" = t.\"Id\") FROM \"post_tags\" t WHERE t.\"SchoolId\" = @school", ("school", school[0]!));
            Check("six-tags", tags.Count == 6 && tags.All(t => t[2] == "1") && tags.Select(t => (t[0]!, t[1]!)).ToHashSet().SetEquals(SchoolTemplate.CampusV1.Tags), "须为模板的六个独立标签");
            foreach (var table in BusinessTables)
                Check("empty:" + table, await database.CountAsync($"SELECT COUNT(*) FROM \"{table}\" WHERE \"SchoolId\" = @school", ("school", school[0]!)) == 0, "筹备中的学校已有业务数据");
            Check("only-administrators", await database.CountAsync("SELECT COUNT(*) FROM \"school_members\" WHERE \"SchoolId\" = @school AND \"Role\" <> 'SchoolAdmin'", ("school", school[0]!)) == 0, "筹备中的学校已有普通成员");
        }

        async Task ActivationAsync(SchoolStatus status)
        {
            Check("legacy-traffic", Count("legacyRequestCount"), "旧入口请求量须为非负整数");
            Check("legacy-cleanup", parameters.GetValueOrDefault("legacyFieldCleanup") == "separate-review", "旧字段清理必须独立评审，不得随启用执行");
            if (await SchoolAsync() is not { } school) return;
            Check("status", school[2] == status.ToString(), $"学校不在 {status} 状态");
            Check("policy-unchanged", school[3] == parameters.GetValueOrDefault("readPolicy") && school[4] == parameters.GetValueOrDefault("joinPolicy") && school[8] == parameters.GetValueOrDefault("policyVersion"),
                "可见范围或准入策略与内测验收时不同");
            await EventsHealthyAsync(school[0]!);
            await EventsHealthyAsync(XauatSchool.Id);
        }
    }

    /// <summary>根据当前数据判断允许的回退方向。只给出结论，不执行回退。</summary>
    public static async Task<IReadOnlyList<RolloutCheck>> RollbackAsync(RolloutDatabase database, string target)
    {
        if (target is not ("single" or "isolated")) throw new ArgumentException("--target 须为 single 或 isolated");
        var (applied, known) = (await database.AppliedMigrationsAsync(), database.KnownMigrations());
        var schools = (await database.TablesAsync()).Contains("schools")
            ? (await database.RowsAsync("SELECT \"Id\" FROM \"schools\"")).Select(r => r[0]!).ToList() : [XauatSchool.Id];
        if (target == "isolated")
            return [applied.SequenceEqual(known) ? new("fact:schema", CheckState.PASSED, "") : new("fact:schema", CheckState.FAILED, "隔离版本要求当前完整结构")];
        var only = schools.SequenceEqual([XauatSchool.Id]);
        var compatible = applied.LastOrDefault() is SchoolSchema.LegacyBaselineMigration or SchoolSchema.ExpansionMigration;
        return
        [
            new("fact:single-school", only ? CheckState.PASSED : CheckState.FAILED, only ? "" : "已有第二校（含筹备），永久禁止单校程序与全量回填"),
            new("fact:schema", compatible ? CheckState.PASSED : CheckState.FAILED, compatible ? "" : "结构已收紧，单校程序无法写入；须使用隔离版本或在隔离副本恢复备份")
        ];
    }
}
