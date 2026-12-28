using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Portal.Framework.Web.Authorization;
using Portal.Security.Authentication;
using Portal.Security.Mfa;

namespace Portal.Framework.Web.Authentication;

/// <summary>로그인 결과를 쿠키와 화면 이동으로 바꾸는 공통 처리. ID/PW 로그인과 SSO(<see cref="IExternalSignIn"/>)가 함께 쓴다.</summary>
public sealed class LoginCompletion(AuthService auth, MfaTicketProtector tickets)
{
    /// <summary>2단계 인증 화면 경로.</summary>
    public const string MfaPath = "/Account/Mfa";

    /// <summary>2단계 인증 대기표 쿠키를 쓰고 코드 입력 화면으로 보낸다 (<see cref="LoginResult.MfaRequired"/>일 때).</summary>
    public IActionResult StartMfa(HttpContext http, LoginResult result, string? returnUrl)
    {
        // 처음 등록하는 계정은 새 비밀키를 대기표에만 담는다 (코드를 확인해야 DB에 저장)
        MfaTicketCookie.Write(http.Response, tickets, new MfaTicket(
            result.UserId!, result.MfaEnrolled ? null : Totp.NewSecret(), result.MfaStamp, Method: result.AuthMethod));
        return new LocalRedirectResult("~" + MfaPath + QueryString.Create("returnUrl", SafeReturnUrl(returnUrl)));
    }

    /// <summary>새 세션 쿠키를 쓰고 원래 화면(비밀번호 변경이 필요하면 변경 화면)으로 보낸다 (<see cref="LoginResult.Succeeded"/>일 때).</summary>
    public async Task<IActionResult> SignInAsync(HttpContext http, LoginResult result, string? returnUrl, CancellationToken cancellationToken)
    {
        // 로그인된 브라우저에서 다시 로그인했으면 앞 세션을 서버에서도 끝낸다 (쿠키를 덮어쓰면 끝낼 방법이 없어진다)
        if (SessionCookie.Read(http.Request) is { } previous)
        {
            await auth.LogoutAsync(previous, http.Request.Headers.UserAgent.ToString(), cancellationToken);
        }

        SessionCookie.Write(http.Response, result.SessionToken!);
        return new LocalRedirectResult(result.PasswordChangeRequired ? PermissionFilter.PasswordPath : SafeReturnUrl(returnUrl));
    }

    /// <summary>같은 사이트 경로만 돌려준다. 다른 사이트(오픈 리디렉트)나 로그인 화면이면 홈.</summary>
    public static string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && RedirectHttpResult.IsLocalUrl(returnUrl)
        && !returnUrl.StartsWith(PortalSessionHandler.LoginPath, StringComparison.OrdinalIgnoreCase)
            ? returnUrl
            : "/";
}
