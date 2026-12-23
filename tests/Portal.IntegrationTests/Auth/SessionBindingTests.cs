using Portal.IntegrationTests.Infrastructure;
using Portal.Security.Authentication;
using static Portal.IntegrationTests.Auth.AuthTestContext;

namespace Portal.IntegrationTests.Auth;

/// <summary>
/// 세션 바꿔치기 대응 (fw-v1.15.0): 로그인한 브라우저·IP에 세션을 묶고(SESSION.BIND_UA, SESSION.BIND_IP),
/// 토큰을 주기적으로 교체한다(SESSION.ROTATE_MINUTES, 교체 직전 토큰은 60초 동안만 인정).
/// </summary>
[Collection(DbTests.Name)]
[Trait("Category", "Integration")]
public sealed class SessionBindingTests(DbFixture fixture)
{
    private const string Pwd = "Portal!2026";
    private const string Agent = "Mozilla/5.0 IT-Browser";

    private static LoginRequest Req(string userId) => new(userId, Pwd, Agent);

    private static Task<int> LogCountAsync(TestDb db, string userId, string resultCd) =>
        db.ScalarAsync<int>("SELECT COUNT(*) FROM LOG.TB_LOGIN_LOG WHERE USER_ID = @U AND LOGIN_RESULT_CD = @R", ("@U", userId), ("@R", resultCd));

    private static Task<int> SetConfigAsync(TestDb db, string key, string value) =>
        db.ExecAsync("UPDATE FW.TB_CONFIG SET CONFIG_VAL = @V WHERE CONFIG_KEY = @K", ("@V", value), ("@K", key));

    [Fact]
    public async Task 같은브라우저_같은IP면_유지된다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.bind", Pwd);
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        var login = await auth.LoginAsync(Req("it.bind"));

        var check = await auth.CheckSessionAsync(login.SessionToken, extend: true, Agent);

        Assert.Equal("it.bind", check.User!.UserId);
    }

    [Fact]
    public async Task 다른브라우저에서온_같은쿠키는_HIJACK으로끝나고_요청IP가_로그에남는다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.bind", Pwd);
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        var login = await auth.LoginAsync(Req("it.bind"));

        var stolen = await auth.CheckSessionAsync(login.SessionToken, extend: true, "curl/8.0");
        var owner = await auth.CheckSessionAsync(login.SessionToken, extend: true, Agent);

        Assert.Null(stolen.User);
        Assert.Equal(LoginResultCodes.Hijack, stolen.EndReasonCd);
        Assert.Equal(AuthMessageKeys.SessionHijack, stolen.EndMessageKey);
        Assert.Equal(LoginResultCodes.Hijack, owner.EndReasonCd); // 원래 사용자도 다시 로그인해야 한다
        Assert.Equal(1, await LogCountAsync(db, "it.bind", LoginResultCodes.Hijack));
        Assert.Equal(1, await db.ScalarAsync<int>(
            "SELECT COUNT(*) FROM LOG.TB_LOGIN_LOG WHERE USER_ID = 'it.bind' AND LOGIN_RESULT_CD = 'HIJACK' AND USER_AGENT = N'curl/8.0' AND SESSION_HASH = @H",
            ("@H", SessionToken.Hash(login.SessionToken!))));
    }

    [Fact]
    public async Task 브라우저헤더가_없는요청도_비교한다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.bind", Pwd);
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        var login = await auth.LoginAsync(Req("it.bind"));

        // 화면 서버는 헤더가 없으면 빈 문자열을 넘긴다
        Assert.Equal(LoginResultCodes.Hijack, (await auth.CheckSessionAsync(login.SessionToken, extend: true, "")).EndReasonCd);
    }

    [Fact]
    public async Task 다른IP에서온_같은쿠키는_HIJACK으로끝난다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.bind", Pwd);
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        var login = await auth.LoginAsync(Req("it.bind"));

        db.User.ClientIp = "10.9.9.2";
        var check = await auth.CheckSessionAsync(login.SessionToken, extend: true, Agent);

        Assert.Equal(LoginResultCodes.Hijack, check.EndReasonCd);
        Assert.Equal(1, await db.ScalarAsync<int>(
            "SELECT COUNT(*) FROM LOG.TB_LOGIN_LOG WHERE USER_ID = 'it.bind' AND LOGIN_RESULT_CD = 'HIJACK' AND CLIENT_IP = '10.9.9.2'"));
    }

    [Fact]
    public async Task 바인딩을_끄면_브라우저_IP가_달라도_유지된다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.bind", Pwd);
        await SetConfigAsync(db, "SESSION.BIND_UA", "N");
        await SetConfigAsync(db, "SESSION.BIND_IP", "N");
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        var login = await auth.LoginAsync(Req("it.bind"));

        db.User.ClientIp = "10.9.9.2";
        var check = await auth.CheckSessionAsync(login.SessionToken, extend: true, "Other/1.0");

        Assert.Equal("it.bind", check.User!.UserId);
    }

    [Fact]
    public async Task 교체주기가지나면_교체하고_이전토큰은60초동안만_인정한다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.rotate", Pwd);
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        var login = await auth.LoginAsync(Req("it.rotate"));
        var oldToken = login.SessionToken!;

        Assert.Equal("N", (await auth.CheckSessionAsync(oldToken, extend: true, Agent)).User!.RotateDueYn);
        await db.ExecAsync("UPDATE FW.TB_USER_SESSION SET LOGIN_DT = DATEADD(MINUTE, -16, LOGIN_DT) WHERE USER_ID = 'it.rotate'");
        Assert.Equal("N", (await auth.CheckSessionAsync(oldToken, extend: false, Agent)).User!.RotateDueYn); // 백그라운드 요청은 교체하지 않는다
        Assert.Equal("Y", (await auth.CheckSessionAsync(oldToken, extend: true, Agent)).User!.RotateDueYn);

        var newToken = await auth.RotateSessionAsync(oldToken);
        Assert.NotNull(newToken);
        Assert.Null(await auth.RotateSessionAsync(oldToken)); // 동시에 온 두 번째 교체는 무시

        var viaNew = await auth.CheckSessionAsync(newToken, extend: true, Agent);
        var viaOld = await auth.CheckSessionAsync(oldToken, extend: true, Agent);
        Assert.Equal("N", viaNew.User!.RotateDueYn);
        Assert.Equal("it.rotate", viaOld.User!.UserId);
        Assert.Equal("N", viaOld.User.RotateDueYn);
        Assert.Equal(SessionToken.Hash(oldToken), await db.ScalarAsync<string>(
            "SELECT ORIGIN_SESSION_ID FROM FW.TB_USER_SESSION WHERE SESSION_ID = @H", ("@H", SessionToken.Hash(newToken!))));

        await db.ExecAsync("UPDATE FW.TB_USER_SESSION SET ROTATE_DT = DATEADD(SECOND, -61, ROTATE_DT) WHERE USER_ID = 'it.rotate'");
        var expiredOld = await auth.CheckSessionAsync(oldToken, extend: true, Agent);
        Assert.Null(expiredOld.User);
        Assert.Equal(LoginResultCodes.Hijack, expiredOld.EndReasonCd); // fw-v1.18.0: 새 토큰이 쓰인 뒤에 옛 토큰이 다시 오면 복사된 쿠키로 보고 세션을 끝낸다
        Assert.Null((await auth.CheckSessionAsync(newToken, extend: true, Agent)).User);
    }

    [Fact]
    public async Task 교체주기0이면_교체하지않는다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.rotate", Pwd);
        await SetConfigAsync(db, "SESSION.ROTATE_MINUTES", "0");
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        var login = await auth.LoginAsync(Req("it.rotate"));
        await db.ExecAsync("UPDATE FW.TB_USER_SESSION SET LOGIN_DT = DATEADD(HOUR, -11, LOGIN_DT) WHERE USER_ID = 'it.rotate'");

        Assert.Equal("N", (await auth.CheckSessionAsync(login.SessionToken, extend: true, Agent)).User!.RotateDueYn);
    }

    [Fact]
    public async Task 교체직후_이전토큰으로_로그아웃해도_끝나고_로그는_로그인해시로_남는다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.rotate", Pwd);
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        var login = await auth.LoginAsync(Req("it.rotate"));
        var newToken = await auth.RotateSessionAsync(login.SessionToken);

        await auth.LogoutAsync(login.SessionToken, Agent);

        Assert.Equal(LoginResultCodes.Logout, (await auth.CheckSessionAsync(newToken, extend: true, Agent)).EndReasonCd);
        Assert.Equal(1, await db.ScalarAsync<int>(
            "SELECT COUNT(*) FROM LOG.TB_LOGIN_LOG WHERE USER_ID = 'it.rotate' AND LOGIN_RESULT_CD = 'LOGOUT' AND SESSION_HASH = @H",
            ("@H", SessionToken.Hash(login.SessionToken!))));
    }

    [Fact]
    public async Task 교체직후_이전토큰으로_비밀번호를바꿔도_지금세션은_유지된다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.rotate", Pwd);
        AsAnonymous(db, "10.9.9.1");
        var auth = NewAuth(db, PasswordOnly());
        var login = await auth.LoginAsync(Req("it.rotate"));
        var newToken = await auth.RotateSessionAsync(login.SessionToken);

        db.AsUser("it.rotate", "HQ", "EMP");
        await NewPassword(db).ChangeAsync(Pwd, "Changed!2026b", login.SessionToken);

        Assert.Equal("it.rotate", (await auth.CheckSessionAsync(newToken, extend: true, Agent)).User!.UserId);
    }
}
