using System.Net;
using Portal.Security.Authentication;
using Portal.Security.Passwords;
using static Portal.IntegrationTests.Web.WebTestHttp;

namespace Portal.IntegrationTests.Web;

/// <summary>로그인 화면의 SSO 버튼, 사유 키, ID/PW 제한, 협력사 로그인·가입 신청 끄기, 비밀번호 없는 계정의 화면.</summary>
public sealed class LoginMethodScreenTests(PortalWebFactory web) : IClassFixture<PortalWebFactory>, IDisposable
{
    private const string Form = "action=\"/Account/Login\"";
    private const string PartnerLink = "href=\"/Account/PartnerLogin\"";
    private const string JoinLink = "href=\"/Account/Join\"";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // 같은 클래스의 다른 테스트에 설정이 남지 않게 되돌린다
    public void Dispose()
    {
        web.LoginMethod.Enabled = false;
        web.LoginMethod.StartUrl = "/test-sso/start";
        web.Config.Set("AUTH.FORM_LOGIN", "ALL").Set("AUTH.PARTNER_LOGIN", "Y").Set("PARTNER.JOIN_ENABLED", "Y");
    }

    private Task<string> LoginHtmlAsync(string query = "") => web.NewClient().GetStringAsync("/Account/Login" + query, Ct);

    private async Task<HttpResponseMessage> PostAsync(string path, string userId = "hong")
    {
        var (csrf, cookie) = await GetCsrfAsync(web.NewClient(), "/Account/Login");
        return await web.NewClient(otherCookie: cookie).PostAsync(path,
            new FormUrlEncodedContent([new("__RequestVerificationToken", csrf), new("UserId", userId), new("Password", "Correct#Pass1")]), Ct);
    }

    [Fact]
    public async Task 켜진SSO가없으면_예전화면그대로()
    {
        var html = await LoginHtmlAsync();

        Assert.DoesNotContain("login-methods", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<details", html, StringComparison.Ordinal);
        Assert.Contains("autofocus", html, StringComparison.Ordinal);
        Assert.Contains(Form, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SSO버튼은_입력칸위에_돌아갈주소와함께_협력사화면에는없음()
    {
        web.LoginMethod.Enabled = true;

        var html = await LoginHtmlAsync("?returnUrl=%2Ftest-screen%2Fpage%3Fa%3D1");

        var button = html.IndexOf("href=\"/test-sso/start?returnUrl=%2Ftest-screen%2Fpage%3Fa%3D1\"", StringComparison.Ordinal);
        Assert.InRange(button, 0, html.IndexOf(Form, StringComparison.Ordinal));
        Assert.Contains("SSO.BUTTON", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<details", html, StringComparison.Ordinal);
        Assert.DoesNotContain("login-methods", await web.NewClient().GetStringAsync("/Account/PartnerLogin", Ct), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://evil.example/start")]
    [InlineData("//evil.example/start")]
    public async Task 다른사이트_시작주소는_버튼을숨긴다(string startUrl)
    {
        web.LoginMethod.Enabled = true;
        web.LoginMethod.StartUrl = startUrl;

        Assert.DoesNotContain("evil.example", await LoginHtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SSO버튼의_돌아갈주소도_다른사이트면_홈()
    {
        web.LoginMethod.Enabled = true;

        Assert.Contains("href=\"/test-sso/start?returnUrl=%2F\"", await LoginHtmlAsync("?returnUrl=https%3A%2F%2Fevil.example%2F"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SSO.NOT_LINKED", true)]
    [InlineData("SSO.아무_문구나", false)]
    [InlineData("sso.not_linked", false)]
    [InlineData("MSG.FORBIDDEN", false)] // 등록된 문구라도 SSO. 로 시작하지 않으면 보여 주지 않는다
    public async Task 업무사유는_등록된_SSO키만_보인다(string reason, bool shown)
    {
        var html = await LoginHtmlAsync("?reason=" + Uri.EscapeDataString(reason));

        Assert.Equal(shown, html.Contains("role=\"alert\"", StringComparison.Ordinal));
        Assert.Equal(shown, html.Contains("연결되지 않은 계정입니다.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 시스템계정만_허용하면_입력칸은접히고_협력사링크없음()
    {
        web.LoginMethod.Enabled = true;
        web.Config.Set("AUTH.FORM_LOGIN", "SYSTEM_ONLY");

        var html = await LoginHtmlAsync();

        Assert.Contains("<details class=\"login-other\">", html, StringComparison.Ordinal);
        Assert.Contains("LOGIN.OTHER_METHOD", html, StringComparison.Ordinal);
        Assert.Contains(Form, html, StringComparison.Ordinal);
        Assert.DoesNotContain(PartnerLink, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 시스템계정만_허용하고_SSO가꺼져있으면_입력칸을펼친다()
    {
        web.Config.Set("AUTH.FORM_LOGIN", "SYSTEM_ONLY");

        var html = await LoginHtmlAsync();

        Assert.DoesNotContain("<details", html, StringComparison.Ordinal);
        Assert.Contains(Form, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 시스템계정만_허용하면_서버도_일반계정을거절_접힌칸은_펼쳐서_오류표시()
    {
        web.LoginMethod.Enabled = true;
        web.Config.Set("AUTH.FORM_LOGIN", "SYSTEM_ONLY");
        var hash = new Pbkdf2PasswordHasher().Hash("Correct#Pass1");
        web.Sp.Returns("FW.USP_AUTH_GET_USER", new AuthUser { UserId = "hong", CompanyCd = "HQ", UserTypeCd = "EMP", AccountStat = "OK", PwdHash = hash.Hash, PwdSalt = hash.Salt, PwdChgDt = DateTime.UtcNow })
            .Returns("FW.USP_AUTH_LOGIN_FAIL_EXEC", new LoginFailResult());

        var response = await PostAsync("/Account/Login");

        Assert.Null(SetCookie(response, Portal.Framework.Web.Authentication.SessionCookie.Name));
        Assert.Equal(LoginResultCodes.FailMethod, web.Sp.LastCall(AuthSp.LoginFail).Parameters["P_LOGIN_RESULT_CD"]);
        var html = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("<details class=\"login-other\" open=\"open\">", html, StringComparison.Ordinal);
        Assert.Contains("ID 또는 비밀번호가 올바르지 않습니다.", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AUTH.PARTNER_LOGIN", "N")]
    [InlineData("AUTH.FORM_LOGIN", "SYSTEM_ONLY")]
    public async Task 협력사로그인을_끄면_링크없음_GET은로그인화면_POST는404(string key, string value)
    {
        web.Config.Set(key, value);

        Assert.DoesNotContain(PartnerLink, await LoginHtmlAsync(), StringComparison.Ordinal);
        var get = await web.NewClient().GetAsync("/Account/PartnerLogin?returnUrl=%2Ftest-screen%2Fpage", Ct);
        Assert.Equal("/Account/Login?returnUrl=%2Ftest-screen%2Fpage", get.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync("/Account/PartnerLogin")).StatusCode);
    }

    [Fact]
    public async Task 가입신청을_끄면_링크없음_GET_POST모두_404()
    {
        web.Config.Set("PARTNER.JOIN_ENABLED", "N");

        Assert.DoesNotContain(JoinLink, await LoginHtmlAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain(JoinLink, await web.NewClient().GetStringAsync("/Account/PartnerLogin", Ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await web.NewClient().GetAsync("/Account/Join", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync("/Account/Join")).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 비밀번호없는계정은_변경링크와_입력칸이_없다(bool hasPassword)
    {
        var token = web.SignIn($"pwd.{hasPassword}", ["DSH_HOME:READ", "MY_PWD_CHG:READ"], hasPassword: hasPassword);

        var home = await web.NewClient(token).GetStringAsync("/", Ct);
        var page = await web.NewClient(token).GetStringAsync("/My/Password?_layout=tab", Ct);

        Assert.Equal(hasPassword, home.Contains("href=\"/My/Password\"", StringComparison.Ordinal));
        Assert.Equal(hasPassword, page.Contains("name=\"NewPassword\"", StringComparison.Ordinal));
        Assert.Equal(!hasPassword, page.Contains("VAL.PWD_NOT_SET", StringComparison.Ordinal));
    }
}
