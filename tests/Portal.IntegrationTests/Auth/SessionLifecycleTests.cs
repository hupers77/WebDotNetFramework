using Portal.Core.Errors;
using Portal.IntegrationTests.Infrastructure;
using Portal.Security.Authentication;
using Portal.Security.Passwords;
using static Portal.IntegrationTests.Auth.AuthTestContext;

namespace Portal.IntegrationTests.Auth;

/// <summary>
/// 세션이 끝나야 할 때 끝나는지 (fw-v1.18.0, 2026-12 종합 점검 V-05~V-08): 최대 사용 시간, 옛 토큰 재사용,
/// 2단계 인증 초기화, 비밀번호 변경 화면의 대입.
/// </summary>
[Collection(DbTests.Name)]
[Trait("Category", "Integration")]
public sealed class SessionLifecycleTests(DbFixture fixture)
{
    private const string Pwd = "Portal!2026";
    private const string Agent = "Mozilla/5.0 IT-Browser";
    private const string User = "it.life";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(TestDb Db, AuthService Auth, string Token)> LoginAsync()
    {
        var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, User, Pwd);
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        return (db, auth, (await auth.LoginAsync(new(User, Pwd, Agent))).SessionToken!);
    }

    private static Task<int> HijackLogsAsync(TestDb db) =>
        db.ScalarAsync<int>("SELECT COUNT(*) FROM LOG.TB_LOGIN_LOG WHERE USER_ID = @U AND LOGIN_RESULT_CD = 'HIJACK'", ("@U", User));

    /// <summary>세션의 모든 시각을 과거로 옮긴다 (시간이 흐른 것과 같다).</summary>
    private static Task<int> PassAsync(TestDb db, int minutes) =>
        db.ExecAsync(
            "UPDATE FW.TB_USER_SESSION SET LOGIN_DT = DATEADD(MINUTE, -@M, LOGIN_DT), LAST_ACCESS_DT = DATEADD(MINUTE, -@M, LAST_ACCESS_DT), ROTATE_DT = DATEADD(MINUTE, -@M, ROTATE_DT) WHERE USER_ID = @U",
            ("@M", minutes), ("@U", User));

    /// <summary>계정이나 회사를 못 쓰게 되면 열린 세션도 다음 요청에서 끝난다. 상태 코드를 새로 만들면 여기에도 넣는다.</summary>
    [Theory]
    [InlineData("UPDATE FW.TB_USER SET USER_STAT_CD = 'PENDING' WHERE USER_ID = 'it.life'")]
    [InlineData("UPDATE FW.TB_USER SET USER_STAT_CD = 'LOCKED' WHERE USER_ID = 'it.life'")]
    [InlineData("UPDATE FW.TB_USER SET USER_STAT_CD = 'DORMANT' WHERE USER_ID = 'it.life'")]
    [InlineData("UPDATE FW.TB_USER SET USER_STAT_CD = 'EXPIRED' WHERE USER_ID = 'it.life'")]
    [InlineData("UPDATE FW.TB_USER SET USER_STAT_CD = 'RETIRED' WHERE USER_ID = 'it.life'")]
    [InlineData("UPDATE FW.TB_USER SET LOCK_YN = 'Y', LOCK_DT = SYSUTCDATETIME() WHERE USER_ID = 'it.life'")]
    [InlineData("UPDATE FW.TB_USER SET ACCOUNT_END_DT = '2020-01-01' WHERE USER_ID = 'it.life'")]
    [InlineData("UPDATE FW.TB_COMPANY SET USE_YN = 'N' WHERE COMPANY_CD = 'HQ'")]
    [InlineData("UPDATE FW.TB_COMPANY SET CONTRACT_END_DT = '2020-01-01' WHERE COMPANY_CD = 'HQ'")]
    public async Task 못쓰게된계정의_열린세션은_끝나고_되살아나지않는다(string change)
    {
        var (db, auth, token) = await LoginAsync();
        await using var _ = db;
        await db.ExecAsync(change);

        Assert.Equal(LoginResultCodes.Disabled, (await auth.CheckSessionAsync(token, extend: true, Agent)).EndReasonCd);

        await db.ExecAsync("UPDATE FW.TB_USER SET USER_STAT_CD = 'ACTIVE', LOCK_YN = 'N', ACCOUNT_END_DT = NULL WHERE USER_ID = 'it.life'");
        await db.ExecAsync("UPDATE FW.TB_COMPANY SET USE_YN = 'Y', CONTRACT_END_DT = NULL WHERE COMPANY_CD = 'HQ'");
        Assert.Null((await auth.CheckSessionAsync(token, extend: true, Agent)).User);
    }

    [Fact]
    public async Task 최대사용시간이_지나면_계속쓰고있어도_끝난다()
    {
        var (db, auth, token) = await LoginAsync();
        await using var _ = db;
        await PassAsync(db, 11 * 60 + 50);

        var near = await auth.CheckSessionAsync(token, extend: true, Agent);
        Assert.InRange(near.User!.ExpireDt, DateTime.UtcNow.AddMinutes(8), DateTime.UtcNow.AddMinutes(11)); // 30분 연장이 아니라 12시간까지만

        await PassAsync(db, 11);
        var over = await auth.CheckSessionAsync(token, extend: true, Agent);
        Assert.Null(over.User);
        Assert.Equal(LoginResultCodes.Timeout, over.EndReasonCd);
    }

    [Fact]
    public async Task 최대사용시간_0이면_제한없다()
    {
        var (db, auth, token) = await LoginAsync();
        await using var _ = db;
        await db.ExecAsync("UPDATE FW.TB_CONFIG SET CONFIG_VAL = '0' WHERE CONFIG_KEY = 'SESSION.MAX_HOURS'");
        await PassAsync(db, 60 * 48);

        Assert.NotNull((await auth.CheckSessionAsync(token, extend: true, Agent)).User);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)] // 여러 번 바뀐 뒤에 온 더 오래된 토큰
    public async Task 옛토큰이_다시오면_두쪽모두_끊고_기록한다(int rotations)
    {
        var (db, auth, stolen) = await LoginAsync();
        await using var _ = db;
        var live = stolen;
        for (var i = 0; i < rotations; i++)
        {
            live = (await auth.RotateSessionAsync(live))!;
            await PassAsync(db, 2);
            Assert.NotNull((await auth.CheckSessionAsync(live, extend: true, Agent)).User);
        }

        var reused = await auth.CheckSessionAsync(stolen, extend: true, Agent);

        Assert.Null(reused.User);
        Assert.Equal(LoginResultCodes.Hijack, reused.EndReasonCd);
        Assert.Equal(LoginResultCodes.Hijack, (await auth.CheckSessionAsync(live, extend: true, Agent)).EndReasonCd);
        Assert.Equal(1, await HijackLogsAsync(db));
    }

    [Fact]
    public async Task 새쿠키를_받지못한경우는_탈취로_기록하지않고_끝낸다()
    {
        var (db, auth, token) = await LoginAsync();
        await using var _ = db;
        var unused = await auth.RotateSessionAsync(token); // 응답이 끊겨 브라우저가 받지 못함
        await PassAsync(db, 2);

        Assert.Equal(LoginResultCodes.Timeout, (await auth.CheckSessionAsync(token, extend: true, Agent)).EndReasonCd);
        Assert.Null((await auth.CheckSessionAsync(unused, extend: true, Agent)).User);
        Assert.Equal(0, await HijackLogsAsync(db));
    }

    [Fact]
    public async Task 세션정리작업은_세션이없어진_옛토큰을_지운다()
    {
        var (db, auth, token) = await LoginAsync();
        await using var _ = db;
        await auth.RotateSessionAsync(token);
        const string Count = "SELECT COUNT(*) FROM FW.TB_USER_SESSION_OLD WHERE OLD_SESSION_ID = @H";

        await db.Sp.ExecuteAsync("FW.USP_JOB_SESSION_CLEANUP_EXEC", null, Ct);
        Assert.Equal(1, await db.ScalarAsync<int>(Count, ("@H", SessionToken.Hash(token))));

        await db.ExecAsync("DELETE FROM FW.TB_USER_SESSION WHERE USER_ID = @U", ("@U", User));
        await db.Sp.ExecuteAsync("FW.USP_JOB_SESSION_CLEANUP_EXEC", null, Ct);
        Assert.Equal(0, await db.ScalarAsync<int>(Count, ("@H", SessionToken.Hash(token))));
    }

    [Fact]
    public async Task 이단계인증을_초기화하면_열린세션이_끝난다()
    {
        var (db, auth, token) = await LoginAsync();
        await using var _ = db;
        await db.ExecAsync("UPDATE FW.TB_USER SET MFA_SECRET_ENC = 0x01 WHERE USER_ID = @U", ("@U", User));
        await db.SeedUserAsync("it.sys", "HQ", "EMP", roles: "SYS_ADMIN");
        db.AsUser("it.sys", "HQ", "EMP");

        await db.Sp.ExecuteAsync("FW.USP_USER_ACCOUNT_RESET_EXEC", new { P_PROGRAM_ID = "SYS_USER_MGT", P_TARGET_USER_ID = User, P_ACTION_CD = "MFA_RESET" }, Ct);

        AsAnonymous(db, "10.9.9.1");
        Assert.Equal(LoginResultCodes.MfaRequired, (await auth.CheckSessionAsync(token, extend: true, Agent)).EndReasonCd);
    }

    [Fact]
    public async Task 비밀번호변경화면에서_계속틀리면_잠기고_세션도끝난다()
    {
        var (db, auth, token) = await LoginAsync();
        await using var _ = db;
        db.AsUser(User, "HQ", "EMP");
        var passwords = NewPassword(db);
        for (var i = 1; i < 5; i++)
        {
            var wrong = await Assert.ThrowsAsync<BizException>(() => passwords.ChangeAsync("Wrong!" + i, "Changed!2026b"));
            Assert.Equal(PasswordMessageKeys.CurrentMismatch, wrong.MessageKey);
        }

        var locked = await Assert.ThrowsAsync<BizException>(() => passwords.ChangeAsync("Wrong!5", "Changed!2026b"));

        Assert.Equal(AuthMessageKeys.Locked, locked.MessageKey);
        AsAnonymous(db, "10.9.9.1");
        Assert.Equal(LoginResultCodes.Disabled, (await auth.CheckSessionAsync(token, extend: true, Agent)).EndReasonCd);
    }

    [Fact]
    public async Task 비밀번호를_바꾸면_틀린횟수가_0이된다()
    {
        var (db, _, _) = await LoginAsync();
        await using var __ = db;
        db.AsUser(User, "HQ", "EMP");
        await Assert.ThrowsAsync<BizException>(() => NewPassword(db).ChangeAsync("Wrong!1", "Changed!2026b"));

        await NewPassword(db).ChangeAsync(Pwd, "Changed!2026b");

        Assert.Equal(0, await db.ScalarAsync<int>("SELECT CAST(LOGIN_FAIL_CNT AS INT) FROM FW.TB_USER WHERE USER_ID = @U", ("@U", User)));
    }
}
