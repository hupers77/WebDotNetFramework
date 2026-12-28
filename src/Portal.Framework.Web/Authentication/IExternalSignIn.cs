using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Portal.Core.Keys;
using Portal.Security.Authentication;

namespace Portal.Framework.Web.Authentication;

/// <summary>
/// 외부(Entra ID 등 SSO)에서 본인 확인이 끝난 사용자의 로그인을 마무리하는 확장 지점. SSO 연동(OIDC 처리, 계정 연결)은 업무 저장소가 만들고 마지막에 이것을 부른다.
/// <para>
/// <b>보안:</b> 넘긴 사용자 ID를 그대로 믿고 세션을 발급한다. 서버가 검증한 토큰(임시 인증 쿠키)에서 찾은 사용자만 넘기고, 요청 주소·폼 값을 넘기지 않는다.
/// 부르는 파일에는 <c>SECURITY-OK(external-signin): 근거</c> 주석을 적어야 한다(아키텍처 테스트가 확인). Action에는 <c>[EnableRateLimiting(PortalWebExtensions.LoginRateLimitPolicy)]</c>를 붙인다.
/// </para>
/// </summary>
public interface IExternalSignIn
{
    /// <summary>
    /// ID/PW 로그인과 같은 규칙(계정 상태·잠금·만료·IP·점검 모드·2단계 인증·중복 로그인·로그인 기록)을 적용하고 이동할 곳을 돌려준다:
    /// 세션 쿠키를 쓰고 <paramref name="returnUrl"/>, 2단계 인증 화면, 또는 사유와 함께 로그인 화면. 2단계 인증은 <c>AUTH.SSO_MFA</c>(관리자 역할은 <c>AUTH.ADMIN_MFA</c>)를 따른다.
    /// 시스템 유형 계정(sysadmin 등)은 항상 거절한다.
    /// </summary>
    /// <param name="http">지금 요청.</param>
    /// <param name="userId">외부 계정과 연결된 포털 사용자 ID (<c>TB_USER.USER_ID</c>).</param>
    /// <param name="returnUrl">로그인 뒤 갈 주소. 같은 사이트 경로가 아니면 홈으로 보낸다.</param>
    /// <param name="ct">취소 토큰.</param>
    Task<IActionResult> CompleteAsync(HttpContext http, string userId, string? returnUrl, CancellationToken ct);
}

/// <summary><see cref="IExternalSignIn"/> 구현.</summary>
internal sealed class ExternalSignIn(AuthService auth, LoginCompletion completion) : IExternalSignIn
{
    public async Task<IActionResult> CompleteAsync(HttpContext http, string userId, string? returnUrl, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(userId);
        var result = await auth.LoginExternalAsync(userId, http.Request.Headers.UserAgent.ToString(), ct);
        if (result.MfaRequired)
        {
            return completion.StartMfa(http, result, returnUrl);
        }

        if (result.Succeeded)
        {
            return await completion.SignInAsync(http, result, returnUrl, ct);
        }

        var query = QueryString.Create("reason", result.MessageKey ?? MessageKeys.LoginFailed)
            .Add("returnUrl", LoginCompletion.SafeReturnUrl(returnUrl));
        return new LocalRedirectResult("~" + PortalSessionHandler.LoginPath + query);
    }
}
