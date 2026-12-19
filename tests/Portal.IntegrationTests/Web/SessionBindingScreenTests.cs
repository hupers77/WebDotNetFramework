using System.Net;
using Portal.Core.Keys;
using Portal.Framework.Web.Authentication;
using Portal.Framework.Web.Authorization;
using Portal.Security.Authentication;
using static Portal.IntegrationTests.Web.WebTestHttp;

namespace Portal.IntegrationTests.Web;

/// <summary>
/// 세션 바꿔치기 대응 (fw-v1.15.0): 화면 사용자 확인(X-Portal-User), 토큰 교체, 브라우저·IP 바인딩으로 끝난 세션 안내.
/// 바인딩 비교 자체는 SP가 하므로 DB 통합 테스트(SessionBindingTests)에서 확인한다.
/// </summary>
public sealed class SessionBindingScreenTests(PortalWebFactory web) : IClassFixture<PortalWebFactory>
{
    private const string Read = TestScreensController.ProgramId + ":READ";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task 화면사용자와_세션사용자가_다르면_409로_새로고침을_요구한다()
    {
        var token = web.SignIn("bind.b", [Read]);
        using var request = Ajax(HttpMethod.Get, "/test-screen/list");
        request.Headers.Add(PermissionFilter.UserHeader, "bind.a");

        var response = await web.NewClient(token).SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var json = await JsonAsync(response);
        Assert.False(json.GetProperty("success").GetBoolean());
        Assert.Equal(MessageKeys.UserChanged, json.GetProperty("error").GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("bind.same")]
    [InlineData("BIND.SAME")]
    [InlineData(null)]
    public async Task 화면사용자가_같거나_헤더가없으면_그대로처리한다(string? pageUser)
    {
        var token = web.SignIn("bind.same", [Read]);
        using var request = Ajax(HttpMethod.Get, "/test-screen/list");
        if (pageUser is not null)
        {
            request.Headers.Add(PermissionFilter.UserHeader, pageUser);
        }

        var response = await web.NewClient(token).SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task 화면은_fw_user_메타로_사용자를_알린다()
    {
        var token = web.SignIn("bind.meta", [Read, "DSH_HOME:READ"]);

        var html = await (await web.NewClient(token).GetAsync("/", Ct)).Content.ReadAsStringAsync(Ct);

        Assert.Contains("<meta name=\"fw-user\" content=\"bind.meta\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 교체시점이면_새토큰을_쿠키로_내려준다()
    {
        var token = web.SignIn("bind.rotate", [Read]);
        web.MarkRotateDue(token);
        web.Sp.Returns("FW.USP_AUTH_SESSION_ROTATE_EXEC", 1);

        var response = await web.NewClient(token).GetAsync("/test-screen/page", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = SetCookie(response, SessionCookie.Name);
        Assert.NotNull(cookie);
        Assert.DoesNotContain(token, cookie, StringComparison.Ordinal);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        var call = web.Sp.LastCall("FW.USP_AUTH_SESSION_ROTATE_EXEC");
        Assert.Equal(SessionToken.Hash(token), call.Parameters["P_SESSION_HASH"]);
        var newToken = cookie!.Split(';')[0].Split('=', 2)[1];
        Assert.Equal(SessionToken.Hash(newToken), call.Parameters["P_NEW_SESSION_HASH"]);
    }

    [Fact]
    public async Task 다른요청이_먼저교체했으면_쿠키를_바꾸지않는다()
    {
        var token = web.SignIn("bind.rotate.race", [Read]);
        web.MarkRotateDue(token);
        web.Sp.Returns("FW.USP_AUTH_SESSION_ROTATE_EXEC", 0);

        var response = await web.NewClient(token).GetAsync("/test-screen/page", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(SetCookie(response, SessionCookie.Name));
    }

    [Fact]
    public async Task 다른브라우저_IP로_끝난세션은_사유와함께_로그인화면()
    {
        var token = web.SignIn("bind.hijack", [Read]);
        web.EndSession(token, LoginResultCodes.Hijack);

        var page = await web.NewClient(token).GetAsync("/test-screen/page", Ct);
        var ajax = await web.NewClient(token).SendAsync(Ajax(HttpMethod.Get, "/test-screen/list"), Ct);

        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Contains("reason=AUTH.SESSION_HIJACK", page.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, ajax.StatusCode);
        Assert.Equal(AuthMessageKeys.SessionHijack, (await JsonAsync(ajax)).GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task 세션확인에_요청의_브라우저를_넘긴다()
    {
        var token = web.SignIn("bind.ua", [Read]);
        var client = web.NewClient(token);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PortalTest/1.0");

        await client.GetAsync("/test-screen/page", Ct);

        var call = web.Sp.Calls.Last(c => c.SpName == "FW.USP_AUTH_SESSION_CHECK_EXEC" && (string?)c.Parameters["P_SESSION_HASH"] == SessionToken.Hash(token));
        Assert.Equal("PortalTest/1.0", call.Parameters["P_USER_AGENT"]);
    }
}
