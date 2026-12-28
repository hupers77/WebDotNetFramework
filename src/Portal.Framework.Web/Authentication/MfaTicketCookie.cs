using Microsoft.AspNetCore.Http;
using Portal.Security.Mfa;

namespace Portal.Framework.Web.Authentication;

/// <summary>
/// 2단계 인증 대기표 쿠키. SameSite=Lax인 이유: SSO는 외부 로그인 서버에서 돌아오는 이동으로 이 쿠키를 받고 바로 코드 입력 화면으로 가는데,
/// Strict 쿠키는 다른 사이트에서 시작된 이동에 실리지 않아 항상 만료로 끝난다. 코드 제출(POST)은 CSRF 토큰으로 보호한다.
/// </summary>
public static class MfaTicketCookie
{
    /// <summary>쿠키 이름.</summary>
    public const string Name = "__Host-portal-mfa";

    /// <summary>요청의 대기표 (없거나 만료·위조면 null).</summary>
    public static MfaTicket? Read(HttpRequest request, MfaTicketProtector tickets) => tickets.Unprotect(request.Cookies[Name]);

    /// <summary>대기표를 쓴다.</summary>
    public static void Write(HttpResponse response, MfaTicketProtector tickets, MfaTicket ticket)
    {
        var options = Options();
        options.MaxAge = MfaTicketProtector.Lifetime;
        response.Cookies.Append(Name, tickets.Protect(ticket), options);
    }

    /// <summary>대기표를 지운다.</summary>
    public static void Delete(HttpResponse response) => response.Cookies.Delete(Name, Options());

    private static CookieOptions Options() => new()
    {
        Secure = true,
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        IsEssential = true,
    };
}
