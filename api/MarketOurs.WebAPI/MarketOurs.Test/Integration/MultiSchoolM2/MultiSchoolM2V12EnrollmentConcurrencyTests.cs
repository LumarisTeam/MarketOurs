using MarketOurs.Test.Integration.MultiSchoolM1;

namespace MarketOurs.Test.Integration.MultiSchoolM2;

/// <summary>V12：同步屏障下的邀请与学校争用，以及相同请求的幂等结果。</summary>
[TestFixture(Provider.Sqlite)]
[TestFixture(Provider.Postgres)]
[Category("Integration")]
public class MultiSchoolM2V12EnrollmentConcurrencyTests(Provider provider) : AccountTestBase(provider)
{
    [Test]
    public async Task V12_TwoAccountsRacingOneInvitation_ExactlyOneCommits()
    {
        for (var round = 0; round < 5; round++)
        {
            var invite = await Host.InviteAsync(B, BAdmin);
            var contacts = new[] { $"race-{round}-a@synthetic.invalid", $"race-{round}-b@synthetic.invalid" };
            var tickets = new[] { await Host.RegisterTicketAsync(B, contacts[0]), await Host.RegisterTicketAsync(B, contacts[1]) };
            var results = await RaceAsync(() => Host.ConfirmAsync(B, tickets[0], invite), () => Host.ConfirmAsync(B, tickets[1], invite));
            Assert.That(results.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 403 }), string.Join("\n", results.Select(r => r.Text)));
            var loser = contacts[results[0].Status == 200 ? 1 : 0];
            Assert.That(await CountAsync($"\"users\" WHERE \"Email\" = '{loser}'"), Is.Zero, "the losing request must not leave an account");
            Assert.That(await CountAsync($"\"users\" WHERE \"Email\" LIKE 'race-{round}-%'"), Is.EqualTo(1));
        }

        Assert.That(await CountAsync("\"school_invites\" WHERE \"UsedCount\" <> 1"), Is.Zero);
        Assert.That(await CountAsync("\"school_invite_uses\""), Is.EqualTo(5));
        Assert.That(await CountAsync("\"school_members\" WHERE \"SchoolId\" = '" + BId + "'"), Is.EqualTo(6 + 5));
    }

    [Test]
    public async Task V12_OneAccountConfirmingTwoSchools_KeepsOneMembership_AndTheOtherInvitation()
    {
        // 两校都改为邀请制，便于核对未提交一侧的邀请。
        var platform = await Host.PlatformAsync();
        var xauat = MarketOurs.Data.Schools.XauatSchool.Id;
        Assert.That((await Host.SendAsync(HttpMethod.Patch, "/v2/platform/schools/" + xauat, platform, new { expectedVersion = 1, joinPolicy = "Invite" }, "invite-only")).Status, Is.EqualTo(200));
        for (var round = 0; round < 5; round++)
        {
            var contact = $"both-{round}@synthetic.invalid";
            var (inviteA, inviteB) = (await Host.InviteAsync(A, AAdmin), await Host.InviteAsync(B, BAdmin));
            var (ticketA, ticketB) = (await Host.RegisterTicketAsync(A, contact), await Host.RegisterTicketAsync(B, contact));
            var results = await RaceAsync(() => Host.ConfirmAsync(A, ticketA, inviteA), () => Host.ConfirmAsync(B, ticketB, inviteB));
            Assert.That(results.Select(r => r.Status).Order(), Is.EqualTo(new[] { 200, 409 }), string.Join("\n", results.Select(r => r.Text)));
            Assert.That(await CountAsync($"\"users\" WHERE \"Email\" = '{contact}'"), Is.EqualTo(1));
            Assert.That(await CountAsync($"\"school_members\" m JOIN \"users\" u ON u.\"id\" = m.\"AccountId\" WHERE u.\"Email\" = '{contact}'"), Is.EqualTo(1));
        }

        Assert.That(await Host.Database.QueryAsync("SELECT SUM(\"UsedCount\"), COUNT(*) FROM \"school_invites\""), Is.EqualTo(new[] { "5 | 10" }));
    }

    [Test]
    public async Task V12_RepeatedAndConcurrentIdenticalConfirmations_ReturnOneResult()
    {
        var invite = await Host.InviteAsync(B, BAdmin, 3);
        var ticket = await Host.RegisterTicketAsync(B, "same@synthetic.invalid");
        var results = await RaceAsync(Enumerable.Range(0, 6).Select(_ => (Func<Task<Reply>>)(() => Host.ConfirmAsync(B, ticket, invite))).ToArray());
        Assert.That(results.Select(r => r.Status), Is.All.EqualTo(200), string.Join("\n", results.Select(r => r.Text)));
        var again = await Host.ConfirmAsync(B, ticket, invite);
        Assert.That(results.Append(again).Select(r => r.Str("memberId")).Distinct().Count(), Is.EqualTo(1));
        Assert.That(await Host.Database.QueryAsync("SELECT \"UsedCount\" FROM \"school_invites\""), Is.EqualTo(new[] { "1" }));
        Assert.That(await CountAsync("\"users\" WHERE \"Email\" = 'same@synthetic.invalid'"), Is.EqualTo(1));
        Assert.That(await CountAsync("\"school_enrollments\""), Is.EqualTo(1));
        Assert.That(await CountAsync("\"audit_events\" WHERE \"Action\" = 'member.join'"), Is.EqualTo(1));
        // 每次返回的会话都属于同一成员且可用。
        Assert.That((await Host.GetAsync($"/v2/s/{B}/Auth/me", again.Tokens.Access)).Str("memberId"), Is.EqualTo(again.Str("memberId")));
    }

    [Test]
    public async Task V12_SameContactFromTwoFlows_NeverCreatesTwoAccounts()
    {
        var invite = await Host.InviteAsync(B, BAdmin, 5);
        var first = await Host.RegisterTicketAsync(B, "twice@synthetic.invalid");
        var started = await Host.PostAsync($"/v2/s/{B}/Auth/send-login-code", new { account = "TWICE@synthetic.invalid", captchaToken = "synthetic-captcha" });
        var second = (await Host.PostAsync($"/v2/s/{B}/Auth/login-by-code", new { flowId = started.Str("flowId"), account = "twice@synthetic.invalid", code = Host.Delivery.LastCode("twice@synthetic.invalid") })).Str("ticket")!;
        var results = await RaceAsync(() => Host.ConfirmAsync(B, first, invite), () => Host.ConfirmAsync(B, second, invite));
        Assert.That(results.Select(r => r.Status), Is.All.EqualTo(200), string.Join("\n", results.Select(r => r.Text)));
        Assert.That(results.Select(r => r.Str("memberId")).Distinct().Count(), Is.EqualTo(1));
        Assert.That(await CountAsync("\"users\" WHERE \"Email\" = 'twice@synthetic.invalid'"), Is.EqualTo(1));
        Assert.That(await Host.Database.QueryAsync("SELECT \"UsedCount\" FROM \"school_invites\""), Is.EqualTo(new[] { "1" }));
    }
}
