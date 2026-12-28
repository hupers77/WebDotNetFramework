using Microsoft.AspNetCore.DataProtection;
using Portal.Core.Keys;
using Portal.Security.Authentication;
using Portal.Security.Mfa;
using Portal.Testing;

namespace Portal.UnitTests.Security;

/// <summary>SSO(외부에서 본인 확인이 끝난 로그인) 규칙: 계정 상태, 2단계 인증 정책, 방식 코드, 시스템 계정 거절.</summary>
public sealed class SsoLoginTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);
    private readonly FakeSpExecutor _sp = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakePortalConfig _config = new();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Anonymous();
    private readonly DataProtectionMfaSecretProtector _mfa = new(new EphemeralDataProtectionProvider());

    public SsoLoginTests()
    {
        _user.ClientIp = "10.1.2.3";
        _config.Set(ConfigKeys.AuthSsoMfa, "N");
        _sp.Returns(AuthSp.LoginSuccess, new LoginSession { ExpireDt = Now.UtcDateTime.AddMinutes(30) })
           .Returns(AuthSp.LoginFail, new LoginFailResult());
    }

    private AuthService Service => new(_sp, _hasher, _config, _user, new FakeTimeProvider(Now), _mfa, new FakeMfaCodeMailer(),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance);

    // SSO 전용 계정: 비밀번호 해시와 변경 이력이 없다
    private AuthUser Given(string type = "EMP", string adminYn = "N", string stat = "OK", string? allowIp = null, byte[]? secret = null)
    {
        var user = new AuthUser
        {
            UserId = "e1001", CompanyCd = "HQ", UserTypeCd = type, AdminYn = adminYn, AccountStat = stat, AllowIpList = allowIp,
            MfaSecretEnc = secret is null ? null : _mfa.Protect(secret),
        };
        _sp.Returns(AuthSp.GetUser, user);
        return user;
    }

    private IReadOnlyDictionary<string, object?> Logged() => _sp.LastCall(AuthSp.LoginFail).Parameters;

    private bool SessionCreated => _sp.Calls.Any(c => c.SpName == AuthSp.LoginSuccess);

    [Fact]
    public async Task 비밀번호없는계정도_SSO세션_비밀번호변경강제없음()
    {
        Given();

        var result = await Service.LoginExternalAsync("e1001", "Edge");

        Assert.True(result.Succeeded);
        Assert.False(result.PasswordChangeRequired);
        Assert.Equal(AuthMethods.Sso, _sp.LastCall(AuthSp.LoginSuccess).Parameters["P_AUTH_METHOD_CD"]);
        Assert.Equal(0, _hasher.VerifyCount);
    }

    [Theory]
    [InlineData("LOCKED", AuthMessageKeys.Locked, LoginResultCodes.FailLocked)]
    [InlineData("EXPIRED", AuthMessageKeys.Expired, LoginResultCodes.FailExpired)]
    public async Task 잠금_만료계정은_사유와함께거절(string stat, string messageKey, string resultCd)
    {
        Given(stat: stat);

        var result = await Service.LoginExternalAsync("e1001", "Edge");

        Assert.Equal(messageKey, result.MessageKey);
        Assert.Equal(resultCd, Logged()["P_LOGIN_RESULT_CD"]);
        Assert.Equal(AuthMethods.Sso, Logged()["P_AUTH_METHOD_CD"]);
        Assert.False(SessionCreated);
    }

    [Fact]
    public async Task 허용IP밖이면_거절()
    {
        Given(allowIp: "192.168.0.0/24");

        Assert.Equal(AuthMessageKeys.IpDenied, (await Service.LoginExternalAsync("e1001", "Edge")).MessageKey);
        Assert.False(SessionCreated);
    }

    [Fact]
    public async Task 점검모드면_일반사용자는_거절()
    {
        Given();
        _config.Set(ConfigKeys.SysMaintenanceMode, "Y");

        Assert.Equal(AuthMessageKeys.Maintenance, (await Service.LoginExternalAsync("e1001", "Edge")).MessageKey);
        Assert.False(SessionCreated);
    }

    [Fact]
    public async Task 시스템계정은_허용목록에있어도_거절()
    {
        Given(type: "SYSTEM", adminYn: "Y");
        _config.Set(ConfigKeys.AuthSystemLoginIds, "e1001").Set(ConfigKeys.AuthAdminMfa, "N");

        Assert.Equal(AuthMessageKeys.Expired, (await Service.LoginExternalAsync("e1001", "Edge")).MessageKey);
        Assert.False(SessionCreated);
    }

    [Theory]
    [InlineData("nobody")]
    [InlineData(" ")]
    public async Task 없는사용자_빈값은_거절(string userId)
    {
        var result = await Service.LoginExternalAsync(userId, "Edge");

        Assert.False(result.Succeeded);
        Assert.False(result.MfaRequired);
        Assert.False(SessionCreated);
    }

    [Theory]
    [InlineData("Y", "EMP", "N", true)]
    [InlineData("N", "EMP", "N", false)]
    [InlineData(null, "EMP", "N", true)] // 설정이 없으면 2단계 인증을 거친다
    [InlineData("N", "PARTNER", "N", false)] // 협력사 설정(AUTH.PARTNER_MFA = Y)은 적용하지 않는다
    [InlineData("N", "EMP", "Y", true)] // 관리자 역할은 AUTH.ADMIN_MFA가 따로 적용된다
    public async Task 이단계인증은_SSO_MFA와_ADMIN_MFA를_따른다(string? ssoMfa, string type, string adminYn, bool expected)
    {
        Given(type, adminYn);
        _config.Set(ConfigKeys.AuthSsoMfa, ssoMfa).Set(ConfigKeys.AuthAdMfa, expected ? "N" : "Y"); // AD_MFA와 무관하다

        var result = await Service.LoginExternalAsync("e1001", "Edge");

        Assert.Equal(expected, result.MfaRequired);
        Assert.Equal(!expected, SessionCreated);
        if (expected)
        {
            Assert.Equal(AuthMethods.Sso, result.AuthMethod);
        }
    }

    [Theory]
    [InlineData(AuthMethods.Form, AuthMethods.FormMfa, true)]
    [InlineData(AuthMethods.Ad, AuthMethods.AdMfa, false)]
    [InlineData(AuthMethods.Sso, AuthMethods.SsoMfa, false)]
    public async Task 이단계인증뒤_세션방식은_대기표의방식을_따른다(string method, string expected, bool passwordChange)
    {
        var secret = Totp.NewSecret();
        Given(secret: secret);

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("e1001", null, Method: method), Totp.Code(secret, Totp.StepOf(Now)), "Edge"));

        Assert.True(result.Succeeded);
        Assert.Equal(passwordChange, result.PasswordChangeRequired);
        Assert.Equal(expected, _sp.LastCall(AuthSp.LoginSuccess).Parameters["P_AUTH_METHOD_CD"]);
    }

    [Fact]
    public async Task 틀린코드는_SSO_MFA방식으로_기록()
    {
        Given(secret: Totp.NewSecret());

        await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("e1001", null, Method: AuthMethods.Sso), "abc", "Edge"));

        Assert.Equal(LoginResultCodes.FailMfa, Logged()["P_LOGIN_RESULT_CD"]);
        Assert.Equal(AuthMethods.SsoMfa, Logged()["P_AUTH_METHOD_CD"]);
    }

    [Theory]
    [InlineData(AuthMethods.Sso)]
    [InlineData(AuthMethods.SsoMfa)]
    public void 비밀번호변경강제는_SSO세션에_적용하지않는다(string method) =>
        Assert.False(Service.IsPasswordChangeRequired("Y", null, method));

    [Fact]
    public void 대기표는_로그인방식을_담는다()
    {
        var tickets = new MfaTicketProtector(new EphemeralDataProtectionProvider());

        Assert.Equal(AuthMethods.Sso, tickets.Unprotect(tickets.Protect(new MfaTicket("e1001", null, "s1", Method: AuthMethods.Sso)))!.Method);
    }

    [Fact]
    public async Task ID_PW제한중_허용안된계정은_비밀번호를보지않고_거절_실패횟수에넣지않는다()
    {
        var pwd = FakePasswordHasher.Make("Right!2026");
        var user = Given();
        user.PwdHash = pwd.Hash;
        user.PwdSalt = pwd.Salt;
        _config.Set(ConfigKeys.AuthFormLogin, "SYSTEM_ONLY");

        var result = await Service.LoginAsync(new LoginRequest("e1001", "Right!2026", "Edge"));

        Assert.Equal(MessageKeys.LoginFailed, result.MessageKey);
        Assert.Equal(LoginResultCodes.FailMethod, Logged()["P_LOGIN_RESULT_CD"]);
        Assert.False(SessionCreated);
    }

    [Theory]
    [InlineData("SYSTEM_ONLY", "sysadmin", true)]
    [InlineData("ALL", "e1001", true)]
    [InlineData(null, "e1001", true)] // 설정이 없으면 예전과 같다
    public async Task ID_PW제한중에도_시스템계정은_로그인(string? mode, string userId, bool expected)
    {
        var pwd = FakePasswordHasher.Make("Right!2026");
        _sp.Returns(AuthSp.GetUser, new AuthUser
        {
            UserId = userId, CompanyCd = "HQ", UserTypeCd = userId == "sysadmin" ? "SYSTEM" : "EMP", AccountStat = "OK",
            PwdHash = pwd.Hash, PwdSalt = pwd.Salt, PwdChgDt = Now.UtcDateTime,
        });
        _config.Set(ConfigKeys.AuthFormLogin, mode);

        Assert.Equal(expected, (await Service.LoginAsync(new LoginRequest(userId, "Right!2026", "Edge"))).Succeeded);
    }

    [Fact]
    public async Task ID_PW제한중_AD비밀번호는_외부서버로_보내지않는다()
    {
        Given();
        _config.Set(ConfigKeys.AuthFormLogin, "SYSTEM_ONLY");
        var validator = new CountingValidator();
        var service = new AuthService(_sp, _hasher, _config, _user, new FakeTimeProvider(Now), _mfa, new FakeMfaCodeMailer(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance, [validator]);

        Assert.False((await service.LoginAsync(new LoginRequest("e1001", "Right!2026", "Edge"))).Succeeded);
        Assert.Equal(0, validator.Calls);
    }

    [Theory]
    [InlineData(AuthMethods.Form, false)]
    [InlineData(AuthMethods.Ad, false)]
    [InlineData(AuthMethods.Sso, true)]
    public async Task 이단계인증화면에_있는동안_ID_PW를제한하면_SSO만_이어진다(string method, bool expected)
    {
        var secret = Totp.NewSecret();
        Given(secret: secret);
        _config.Set(ConfigKeys.AuthFormLogin, "SYSTEM_ONLY");

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("e1001", null, Method: method), Totp.Code(secret, Totp.StepOf(Now)), "Edge"));

        Assert.Equal(expected, result.Succeeded);
        Assert.Equal(expected, SessionCreated);
    }

    private sealed class CountingValidator : IExternalCredentialValidator
    {
        public int Calls { get; private set; }

        public Task<bool> CanHandleAsync(string userId, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<ExternalCredentialResult> ValidateAsync(string userId, string password, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new ExternalCredentialResult(true));
        }
    }
}
