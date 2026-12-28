using Portal.IntegrationTests.Infrastructure;
using Portal.Security.Authentication;
using static Portal.IntegrationTests.Auth.AuthTestContext;

namespace Portal.IntegrationTests.Auth;

/// <summary>SSO 로그인을 실제 DB로 확인: 비밀번호 없는 계정, 로그인 로그, 세션 확인 SP의 2단계 인증 정책(AuthService.RequiresMfa와 같아야 함).</summary>
[Collection(DbTests.Name)]
[Trait("Category", "Integration")]
public sealed class SsoLoginSpTests(DbFixture fixture)
{
    private static async Task<TestDb> BeginAsync(DbFixture fixture, params string[] roles)
    {
        var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.sso", "Portal!2026", roles: roles);
        await db.ExecAsync("UPDATE FW.TB_USER SET PWD_HASH = NULL, PWD_SALT = NULL, PWD_CHG_DT = NULL WHERE USER_ID = 'it.sso'");
        AsAnonymous(db);
        return db;
    }

    private static AuthService NoMfa(TestDb db) => NewAuth(db, PasswordOnly().Set("AUTH.SSO_MFA", "N"));

    private static Task<int> SetConfigAsync(TestDb db, string key, string value) =>
        db.ExecAsync("UPDATE FW.TB_CONFIG SET CONFIG_VAL = @V WHERE CONFIG_KEY = @K", ("@V", value), ("@K", key));

    [Fact]
    public async Task 비밀번호없는계정_세션과로그에_SSO()
    {
        await using var db = await BeginAsync(fixture);
        await SetConfigAsync(db, "AUTH.SSO_MFA", "N");
        var auth = NoMfa(db);

        var login = await auth.LoginExternalAsync("it.sso", "IT-Agent");

        Assert.True(login.Succeeded);
        Assert.False(login.PasswordChangeRequired);
        var user = (await auth.CheckSessionAsync(login.SessionToken)).User!;
        Assert.Equal(("SSO", "N"), (user.AuthMethodCd, user.HasPwdYn));
        Assert.Equal("SSO", await db.ScalarAsync<string>("SELECT TOP 1 AUTH_METHOD_CD FROM LOG.TB_LOGIN_LOG WHERE USER_ID = 'it.sso' AND LOGIN_RESULT_CD = 'SUCCESS' ORDER BY LOG_ID DESC"));
    }

    [Theory]
    [InlineData("AUTH.SSO_MFA", null)]
    [InlineData("AUTH.ADMIN_MFA", "PORTAL_ADMIN")]
    public async Task 정책을켜면_이단계인증없는SSO세션은_MFA_REQUIRED(string configKey, string? role)
    {
        await using var db = await BeginAsync(fixture, role is null ? [] : [role]);
        await SetConfigAsync(db, "AUTH.SSO_MFA", "N");
        await SetConfigAsync(db, "AUTH.ADMIN_MFA", "N");
        var auth = NoMfa(db);
        var login = await auth.LoginExternalAsync("it.sso", "IT-Agent");
        Assert.NotNull((await auth.CheckSessionAsync(login.SessionToken)).User);

        await SetConfigAsync(db, configKey, "Y");

        Assert.Equal(LoginResultCodes.MfaRequired, (await auth.CheckSessionAsync(login.SessionToken)).EndReasonCd);
    }

    [Fact]
    public async Task 설정행이없으면_이단계인증을요구()
    {
        await using var db = await BeginAsync(fixture);
        var auth = NoMfa(db);
        var login = await auth.LoginExternalAsync("it.sso", "IT-Agent");
        await db.ExecAsync("DELETE FROM FW.TB_CONFIG WHERE CONFIG_KEY = 'AUTH.SSO_MFA'");

        Assert.Equal(LoginResultCodes.MfaRequired, (await auth.CheckSessionAsync(login.SessionToken)).EndReasonCd);
    }

    [Fact]
    public async Task 이단계인증을거친_SSO_MFA세션은_정책을켜도유지()
    {
        await using var db = await BeginAsync(fixture);
        var (token, hash) = SessionToken.Create();
        await db.Sp.ExecuteAsync(AuthSp.LoginSuccess,
            new { P_LOGIN_USER_ID = "it.sso", P_SESSION_HASH = hash, P_AUTH_METHOD_CD = AuthMethods.SsoMfa, P_USER_AGENT = (string?)null }, TestContext.Current.CancellationToken);

        Assert.Equal("it.sso", (await NoMfa(db).CheckSessionAsync(token)).User!.UserId);
    }

    [Fact]
    public async Task ID_PW제한중_거절은_로그만남기고_실패횟수는그대로()
    {
        await using var db = await fixture.BeginAsync();
        await SeedLoginUserAsync(db, "it.pw", "Portal!2026");
        AsAnonymous(db);
        var auth = NewAuth(db, PasswordOnly().Set("AUTH.FORM_LOGIN", "SYSTEM_ONLY"));

        for (var i = 0; i < 6; i++)
        {
            Assert.False((await auth.LoginAsync(new LoginRequest("it.pw", "wrong", "IT-Agent"))).Succeeded);
        }

        Assert.Equal(6, await db.ScalarAsync<int>("SELECT COUNT(*) FROM LOG.TB_LOGIN_LOG WHERE USER_ID = 'it.pw' AND LOGIN_RESULT_CD = 'FAIL_METHOD'"));
        Assert.Equal("N0", await db.ScalarAsync<string>("SELECT CONCAT(LOCK_YN, LOGIN_FAIL_CNT) FROM FW.TB_USER WHERE USER_ID = 'it.pw'"));
        Assert.True((await NewAuth(db, PasswordOnly()).LoginAsync(new LoginRequest("it.pw", "Portal!2026", "IT-Agent"))).Succeeded);
    }
}
