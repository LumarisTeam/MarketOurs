using Microsoft.EntityFrameworkCore.Migrations;

namespace MarketOurs.Data.Schools;

/// <summary>
/// 多校扩展/收紧迁移使用的触发器与门禁 SQL。属于已发布迁移的一部分，发布后不得修改。
/// </summary>
internal static class SchoolMigrationSql
{
    internal const string Npgsql = "Npgsql.EntityFrameworkCore.PostgreSQL";

    /// <summary>旧业务表及其主键/关系键列。顺序即回填顺序。</summary>
    internal static readonly (string Table, string Key1, string? Key2)[] LegacyTables =
    [
        ("users", "id", null),
        ("post_tags", "Id", null),
        ("sensitive_words", "Id", null),
        ("posts", "Id", null),
        ("teacher_comments", "Key", null),
        ("comments", "Id", null),
        ("PostModelUserModel", "LikePostsId", "LikeUsersId"),
        ("PostModelUserModel1", "DislikeUsersId", "DislikesPostsId"),
        ("CommentModelUserModel", "LikeCommentsId", "LikeUsersId"),
        ("CommentModelUserModel1", "DislikeUsersId", "DislikesCommentsId"),
        ("user_follows", "FollowersId", "FollowingId"),
        ("user_blocks", "BlockedById", "BlockedUsersId"),
        ("reports", "Id", null),
        ("notifications", "Id", null)
    ];

    // 回填自身只写归属列与规范化名称，不产生变更记录；账号只记录会影响成员或第三方身份的字段变化。
    private static string UpdateCondition(string table, string different) => table == "users"
        ? string.Join(" OR ", new[]
            {
                "Name", "Avatar", "Info", "Role", "IsActive", "PushSettings", "GithubId", "GoogleId", "WeixinId", "OursId"
            }.Select(c => $"OLD.\"{c}\" {different} NEW.\"{c}\""))
        : $"NOT (OLD.\"SchoolId\" {different} NEW.\"SchoolId\")" + (table == "post_tags"
            ? $" AND NOT (OLD.\"NormalizedName\" {different} NEW.\"NormalizedName\")"
            : "");

    internal static void CreateChangeCapture(MigrationBuilder migrationBuilder)
    {
        if (migrationBuilder.ActiveProvider == Npgsql)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION school_log_change() RETURNS trigger LANGUAGE plpgsql AS $fn$
                DECLARE item jsonb;
                BEGIN
                    IF TG_OP = 'DELETE' THEN item := to_jsonb(OLD); ELSE item := to_jsonb(NEW); END IF;
                    INSERT INTO school_change_log ("TableName", "Key1", "Key2", "Op")
                    VALUES (TG_TABLE_NAME, item ->> TG_ARGV[0],
                            CASE WHEN TG_NARGS > 1 THEN item ->> TG_ARGV[1] ELSE '' END, left(TG_OP, 1));
                    RETURN NULL;
                END $fn$;
                """);
            foreach (var (table, key1, key2) in LegacyTables)
            {
                var args = key2 == null ? $"'{key1}'" : $"'{key1}', '{key2}'";
                migrationBuilder.Sql($"""
                    CREATE TRIGGER school_capture_write AFTER INSERT OR DELETE ON "{table}"
                    FOR EACH ROW EXECUTE FUNCTION school_log_change({args});
                    """);
                migrationBuilder.Sql($"""
                    CREATE TRIGGER school_capture_update AFTER UPDATE ON "{table}"
                    FOR EACH ROW WHEN ({UpdateCondition(table, "IS DISTINCT FROM")})
                    EXECUTE FUNCTION school_log_change({args});
                    """);
            }

            return;
        }

        foreach (var trigger in SqliteChangeCapture()) migrationBuilder.Sql(trigger);
    }

    /// <summary>
    /// SQLite 触发器，可重复执行。EF 把逐表重建排在迁移末尾，回退迁移中新建的触发器会随旧表一起消失，
    /// 因此新批次建立基线之前会再次执行本组语句。
    /// </summary>
    internal static IEnumerable<string> SqliteChangeCapture()
    {
        foreach (var (table, key1, key2) in LegacyTables)
        foreach (var (op, row) in new[] { ("INSERT", "NEW"), ("UPDATE", "NEW"), ("DELETE", "OLD") })
        {
            var when = op == "UPDATE" ? $"WHEN {UpdateCondition(table, "IS NOT")}" : "";
            var second = key2 == null ? "''" : $"{row}.\"{key2}\"";
            yield return $"""
                CREATE TRIGGER IF NOT EXISTS "school_capture_{table}_{op}" AFTER {op} ON "{table}" FOR EACH ROW {when}
                BEGIN
                    INSERT INTO "school_change_log" ("TableName", "Key1", "Key2", "Op")
                    VALUES ('{table}', {row}."{key1}", {second}, '{op[0]}');
                END;
                """;
        }
    }

    internal static void DropChangeCapture(MigrationBuilder migrationBuilder)
    {
        if (migrationBuilder.ActiveProvider == Npgsql)
        {
            foreach (var (table, _, _) in LegacyTables)
            {
                migrationBuilder.Sql($"DROP TRIGGER school_capture_write ON \"{table}\";");
                migrationBuilder.Sql($"DROP TRIGGER school_capture_update ON \"{table}\";");
            }

            migrationBuilder.Sql("DROP FUNCTION school_log_change();");
            return;
        }

        foreach (var (table, _, _) in LegacyTables)
        foreach (var op in new[] { "INSERT", "UPDATE", "DELETE" })
            migrationBuilder.Sql($"DROP TRIGGER IF EXISTS \"school_capture_{table}_{op}\";");
    }

    /// <summary>
    /// 收紧门禁：存在任何历史数据时，必须有已通过对账的批次，且此后没有未处理的变更；目录只能有 xauat。
    /// 空库（全新安装）直接通过。
    /// </summary>
    internal static void RequireReconciled(MigrationBuilder migrationBuilder)
    {
        var anyData = string.Join(" OR ", LegacyTables.Select(t => $"EXISTS (SELECT 1 FROM \"{t.Table}\")"));
        Require(migrationBuilder, "multi-school tighten refused: xauat directory entry mismatch or another school exists",
            OnlyXauat);
        Require(migrationBuilder, "multi-school tighten refused: backfill has not been reconciled",
            $"NOT ({anyData}) OR EXISTS (SELECT 1 FROM \"school_backfill_batches\" WHERE \"Status\" = 'Reconciled')");
        Require(migrationBuilder, "multi-school tighten refused: changes were committed after reconciliation",
            "NOT EXISTS (SELECT 1 FROM \"school_change_log\" WHERE \"ProcessedBatchId\" IS NULL)");
    }

    /// <summary>回退门禁：一旦存在第二校或独立成员 Id，禁止退回单校结构。</summary>
    internal static void RequireSingleSchool(MigrationBuilder migrationBuilder)
    {
        Require(migrationBuilder, "multi-school rollback refused: another school exists", OnlyXauat);
        Require(migrationBuilder, "multi-school rollback refused: members no longer map one-to-one to legacy accounts",
            "NOT EXISTS (SELECT 1 FROM \"school_members\" WHERE \"Id\" <> \"AccountId\")");
    }

    private const string OnlyXauat =
        $"(SELECT COUNT(*) FROM \"schools\") = 1 AND EXISTS (SELECT 1 FROM \"schools\" WHERE \"Id\" = '{XauatSchool.Id}' AND \"Slug\" = '{XauatSchool.Slug}')";

    /// <summary>
    /// SQLite 逐表重建期间，子表会短暂引用尚未重建的父表。该 PRAGMA 不能在事务内执行，
    /// 因此会提交之前的语句，调用后须重新核对门禁；EF 在重建结束后恢复外键检查。
    /// </summary>
    internal static void SuspendSqliteForeignKeys(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("PRAGMA foreign_keys = 0;", suppressTransaction: true);

    internal static void LockLegacyTables(MigrationBuilder migrationBuilder)
    {
        // 从门禁检查到约束切换之间不允许新写入；SQLite 的写事务本身独占。
        if (migrationBuilder.ActiveProvider == Npgsql)
            migrationBuilder.Sql("LOCK TABLE " + string.Join(", ", LegacyTables.Select(t => $"\"{t.Table}\"")) +
                                 " IN SHARE ROW EXCLUSIVE MODE;");
    }

    private static void Require(MigrationBuilder migrationBuilder, string message, string condition)
    {
        if (migrationBuilder.ActiveProvider == Npgsql)
        {
            migrationBuilder.Sql($"""
                DO $gate$ BEGIN
                    IF NOT ({condition}) THEN RAISE EXCEPTION '{message}'; END IF;
                END $gate$;
                """);
            return;
        }

        // SQLite 只能在触发器中 RAISE；用带 CHECK 的临时表使整个迁移失败，约束名即原因。
        migrationBuilder.Sql($"""
            CREATE TEMP TABLE "school_gate" ("passed" INTEGER CONSTRAINT "{message}" CHECK ("passed" = 1));
            INSERT INTO "school_gate" SELECT CASE WHEN {condition} THEN 1 ELSE 0 END;
            DROP TABLE "school_gate";
            """);
    }
}
