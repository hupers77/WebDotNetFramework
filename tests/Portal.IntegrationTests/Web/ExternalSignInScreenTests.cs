using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Portal.Framework.Web.Authentication;
using Portal.Security.Authentication;
using Portal.Security.Mfa;
using static Portal.IntegrationTests.Web.WebTestHttp;

namespace Portal.IntegrationTests.Web;

/// <summary>SSO 로그인 마무리(<see cref="IExternalSignIn"/>): 세션 쿠키, 2단계 인증 이어 가기, 거절 안내, 열린 이동 차단.</summary>
public sealed class ExternalSignInScreenTests : IClassFixture<PortalWebFactory>
{
    private readonly PortalWebFactory _web;
    private readonly byte[] _secret = Totp.NewSecret();

    public ExternalSignInScreenTests(PortalWebFactory web)
    {
        _web = web;
        _web.Config.Set("AUTH.SSO_MFA", "N");
        var enrolled = web.Services.GetRequiredService<IMfaSecretProtector>().Protect(_secret);
        _web.Sp
            .Returns("FW.USP_AUTH_GET_USER", p => (string)p["P_LOGIN_USER_ID"]! switch
            {
                "e1001" => new AuthUser { UserId = "e1001", CompanyCd = "HQ", UserTypeCd = "EMP", AccountStat = "OK", MfaSecretEnc = enrolled },
                "e1002" => new AuthUser { UserId = "e1002", CompanyCd = "HQ", UserTypeCd = "EMP", AccountStat = "LOCKED" },
                _ => null,
            })
            .Returns("FW.USP_AUTH_LOGIN_SUCCESS_EXEC", new LoginSession { ExpireDt = DateTime.UtcNow.AddMinutes(30) })
            .Returns("FW.USP_AUTH_LOGIN_FAIL_EXEC", new LoginFailResult());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<HttpResponseMessage> CompleteAsync(string userId, string returnUrl, string? session = null) =>
        _web.NewClient(session).GetAsync($"/test-sso/complete?userId={userId}&returnUrl={Uri.EscapeDataString(returnUrl)}", Ct);

    [Fact]
    public async Task 성공_세션쿠키를쓰고_원래화면으로()
    {
        var response = await CompleteAsync("e1001", "/test-screen/page?a=1");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/test-screen/page?a=1", response.Headers.Location!.OriginalString);
        Assert.NotNull(SetCookie(response, SessionCookie.Name));
        Assert.Equal(AuthMethods.Sso, _web.Sp.LastCall(AuthSp.LoginSuccess).Parameters["P_AUTH_METHOD_CD"]);
    }

    [Fact]
    public async Task 이미로그인된브라우저면_앞세션을끝낸다()
    {
        var previous = _web.SignIn("e2000", []);

        await CompleteAsync("e1001", "/", previous);

        Assert.Equal(SessionToken.Hash(previous), _web.Sp.LastCall(AuthSp.Logout).Parameters["P_SESSION_HASH"]);
    }

    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example/")]
    [InlineData("/\\evil.example/")]
    [InlineData("/Account/Login?reason=X")]
    public async Task 다른사이트나_로그인화면으로는_보내지않는다(string returnUrl)
    {
        var response = await CompleteAsync("e1001", returnUrl);

        Assert.Equal("/", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task 거절되면_세션없이_로그인화면에_사유()
    {
        var response = await CompleteAsync("e1002", "/test-screen/page");

        Assert.Equal("/Account/Login?reason=AUTH.LOCKED&returnUrl=%2Ftest-screen%2Fpage", response.Headers.Location!.OriginalString);
        Assert.Null(SetCookie(response, SessionCookie.Name));
        var html = await _web.NewClient().GetStringAsync(response.Headers.Location, Ct);
        Assert.Contains("AUTH.LOCKED", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 이단계인증_대기표쿠키는_Lax이고_코드가맞으면_SSO_MFA세션()
    {
        _web.Config.Set("AUTH.SSO_MFA", "Y");

        var response = await CompleteAsync("e1001", "/test-screen/page");

        Assert.Equal("/Account/Mfa?returnUrl=%2Ftest-screen%2Fpage", response.Headers.Location!.OriginalString);
        Assert.Null(SetCookie(response, SessionCookie.Name));
        var ticket = SetCookie(response, MfaTicketCookie.Name)!;
        Assert.Contains("samesite=lax", ticket, StringComparison.OrdinalIgnoreCase);

        var pair = ticket.Split(';')[0];
        var (token, csrf) = await GetCsrfAsync(_web.NewClient(otherCookie: pair), "/Account/Mfa");
        var verified = await _web.NewClient(otherCookie: $"{pair}; {csrf}").PostAsync("/Account/Mfa", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Code"] = Totp.Code(_secret, Totp.StepOf(DateTimeOffset.UtcNow)),
            ["ReturnUrl"] = "/test-screen/page",
        }), Ct);

        Assert.Equal("/test-screen/page", verified.Headers.Location!.OriginalString);
        Assert.NotNull(SetCookie(verified, SessionCookie.Name));
        Assert.Equal(AuthMethods.SsoMfa, _web.Sp.LastCall(AuthSp.LoginSuccess).Parameters["P_AUTH_METHOD_CD"]);
    }
}
