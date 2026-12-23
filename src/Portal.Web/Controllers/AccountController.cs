using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using Portal.Core.Config;
using Portal.Core.Errors;
using Portal.Core.Keys;
using Portal.Core.Localization;
using Portal.Framework.Web;
using Portal.Framework.Web.Authentication;
using Portal.Framework.Web.Authorization;
using Portal.Framework.Web.Context;
using Portal.Framework.Web.Mvc;
using Portal.Security.Authentication;
using Portal.Security.Mfa;
using Portal.Security.Passwords;
using Portal.Web.Infrastructure;
using Portal.Web.Models;

namespace Portal.Web.Controllers;

/// <summary>
/// ID/PW 로그인·로그아웃, 2단계 인증(TOTP), 협력사 가입 신청 (설계서 5장). AD SSO는 3단계에서 같은 화면에 붙인다.
/// 2단계 인증 대상은 비밀번호를 확인하면 대기표 쿠키를 받고 <see cref="Mfa(string?)"/> 화면에서 코드를 입력한다.
/// </summary>
[AllowAnonymous]
public sealed class AccountController(
    AuthService auth,
    UserLanguageService languages,
    PartnerJoinService joins,
    MfaTicketProtector tickets,
    IPortalConfig config,
    IPortalLocalizer localizer,
    LoginCrypto loginCrypto) : PortalController
{
    // 주소창으로 넘어온 reason은 이 키만 보여 준다 (임의 문구 주입 방지)
    private static readonly string[] ReasonKeys =
        [AuthMessageKeys.SessionExpired, AuthMessageKeys.SessionKicked, AuthMessageKeys.Expired, MessageKeys.LoginRequired, AuthMessageKeys.MfaExpired,
         AuthMessageKeys.SessionPasswordChanged, AuthMessageKeys.SessionMfaRequired, AuthMessageKeys.Maintenance,
         AuthMessageKeys.SessionHijack];

    /// <summary>2단계 인증 대기표 쿠키. 코드 입력 화면에만 쓰므로 SameSite=Strict.</summary>
    internal const string MfaCookie = "__Host-portal-mfa";

    /// <summary>로그인 화면.</summary>
    [HttpGet]
    public IActionResult Login(string? returnUrl, string? reason)
    {
        if (HttpContext.Features.Get<PortalUserFeature>() is not null)
        {
            return LocalRedirect(SafeReturnUrl(returnUrl));
        }

        return View(new LoginViewModel(null, returnUrl, ReasonKeys.Contains(reason) ? reason : null));
    }

    /// <summary>협력사 전용 로그인 화면 (ID/PW + 2단계 인증, 가입 신청 링크). 본사 직원 진입(SSO)과 주소를 나눈다.</summary>
    [HttpGet]
    public IActionResult PartnerLogin(string? returnUrl, string? reason)
    {
        if (HttpContext.Features.Get<PortalUserFeature>() is not null)
        {
            return LocalRedirect(SafeReturnUrl(returnUrl));
        }

        return View(nameof(Login), new LoginViewModel(null, returnUrl, ReasonKeys.Contains(reason) ? reason : null, PartnerPage: true));
    }

    /// <summary>로그인 처리. 성공하면 새 세션 쿠키를 쓰고, 비밀번호 변경이 필요하면 변경 화면으로 보낸다.</summary>
    [HttpPost, EnableRateLimiting(PortalWebExtensions.LoginRateLimitPolicy)]
    public Task<IActionResult> Login([FromForm] LoginForm form) => SignInAsync(form, partnerPage: false);

    /// <summary>협력사 전용 로그인 처리. 협력사 계정만 들어올 수 있고 그 밖의 계정은 비밀번호 오류와 같은 메시지로 거절한다.</summary>
    [HttpPost, EnableRateLimiting(PortalWebExtensions.LoginRateLimitPolicy)]
    public Task<IActionResult> PartnerLogin([FromForm] LoginForm form) => SignInAsync(form, partnerPage: true);

    private async Task<IActionResult> SignInAsync(LoginForm form, bool partnerPage)
    {
        // 브라우저가 암호화해 보낸 값이 있으면 풀어서 쓴다 (개발자도구에 평문이 보이지 않게). 풀지 못하면 로그인 실패와 같이 처리한다
        if (!string.IsNullOrEmpty(form.Enc))
        {
            if (loginCrypto.TryDecrypt(form.Enc) is { } plain)
            {
                form.UserId = plain.UserId;
                form.Password = plain.Password;
            }
            else
            {
                form.UserId = null;
                form.Password = null;
            }

            form.Enc = null;
        }

        var result = string.IsNullOrWhiteSpace(form.UserId) || string.IsNullOrEmpty(form.Password)
            ? new LoginResult(false, MessageKeys.LoginFailed)
            : await auth.LoginAsync(
                new LoginRequest(form.UserId.Trim(), form.Password, Request.Headers[HeaderNames.UserAgent].ToString(), partnerPage),
                HttpContext.RequestAborted);

        if (result is { MfaRequired: true, UserId: { } userId })
        {
            // 처음 등록하는 계정은 새 비밀키를 대기표에만 담는다 (코드를 확인해야 DB에 저장)
            WriteTicket(new MfaTicket(userId, result.MfaEnrolled ? null : Totp.NewSecret(), result.MfaStamp));
            return RedirectToAction(nameof(Mfa), new { returnUrl = SafeReturnUrl(form.ReturnUrl) });
        }

        return await SignedInAsync(result, form.UserId, form.ReturnUrl, partnerPage);
    }

    /// <summary>2단계 인증 화면. 처음이면 인증 앱 등록 안내(QR·등록 키)를 함께 보여 준다.</summary>
    [HttpGet]
    public async Task<IActionResult> Mfa(string? returnUrl)
    {
        var ticket = tickets.Unprotect(Request.Cookies[MfaCookie]);
        return ticket is null
            ? LocalRedirect(PortalSessionHandler.LoginPath + QueryString.Create("reason", AuthMessageKeys.MfaExpired))
            : View(await MfaModelAsync(ticket, returnUrl, null));
    }

    /// <summary>
    /// 이메일로 인증번호를 보내고 번호 입력 화면으로 돌아간다. 다시 보내기도 같다(60초 간격·1시간 5통 제한은 서비스가 본다).
    /// 대기표가 만료되었으면 로그인 화면으로 돌아간다.
    /// </summary>
    [HttpPost, EnableRateLimiting(PortalWebExtensions.LoginRateLimitPolicy)]
    public async Task<IActionResult> MfaEmail([FromForm] MfaForm form)
    {
        var ticket = tickets.Unprotect(Request.Cookies[MfaCookie]);
        if (ticket is null)
        {
            return View(nameof(Login), new LoginViewModel(null, form.ReturnUrl, AuthMessageKeys.MfaExpired));
        }

        var sent = await auth.SendMfaEmailAsync(ticket, Request.Headers[HeaderNames.UserAgent].ToString(), HttpContext.RequestAborted);
        if (!sent.Sent && sent.MessageKey == AuthMessageKeys.MfaExpired)
        {
            Response.Cookies.Delete(MfaCookie, TicketCookieOptions());
            return View(nameof(Login), new LoginViewModel(null, form.ReturnUrl, AuthMessageKeys.MfaExpired));
        }

        // 한도에 걸렸어도 이미 받은 번호가 있을 수 있으므로 번호 입력 화면은 그대로 보인다
        return View(nameof(Mfa), await MfaModelAsync(ticket, form.ReturnUrl, sent.Sent ? null : sent.MessageKey, emailMode: true, notice: sent.Sent ? sent.MessageKey : null));
    }

    /// <summary>
    /// 2단계 인증 코드 확인. 맞으면 세션을 만들고, 틀리면 다시 입력받는다(틀린 횟수는 비밀번호 실패와 함께 세어 잠근다).
    /// 대기표가 만료되었거나 계정을 쓸 수 없게 되었으면 로그인 화면으로 돌아간다.
    /// </summary>
    [HttpPost, ActionName(nameof(Mfa)), EnableRateLimiting(PortalWebExtensions.LoginRateLimitPolicy)]
    public async Task<IActionResult> MfaVerify([FromForm] MfaForm form)
    {
        var ticket = tickets.Unprotect(Request.Cookies[MfaCookie]);
        if (ticket is null)
        {
            return View(nameof(Login), new LoginViewModel(null, form.ReturnUrl, AuthMessageKeys.MfaExpired));
        }

        var result = await auth.VerifyMfaAsync(
            new MfaVerifyRequest(ticket, form.Code, Request.Headers[HeaderNames.UserAgent].ToString(), form.Email, form.Enroll),
            HttpContext.RequestAborted);
        if (result.EnrollConfirmed)
        {
            // 본인 확인을 마쳤다: 같은 등록 키로 인증 앱 등록 안내를 보여 준다
            var verified = ticket with { EmailVerified = true };
            WriteTicket(verified);
            return View(nameof(Mfa), await MfaModelAsync(verified, form.ReturnUrl, null));
        }

        if (!result.Succeeded && result.MessageKey is AuthMessageKeys.MfaInvalid or AuthMessageKeys.OtpInvalid)
        {
            return View(nameof(Mfa), await MfaModelAsync(ticket, form.ReturnUrl, result.MessageKey, emailMode: form.Email));
        }

        Response.Cookies.Delete(MfaCookie, TicketCookieOptions());
        return await SignedInAsync(result, ticket.UserId, form.ReturnUrl);
    }

    /// <summary>로그아웃. 세션이 이미 끝났어도 쿠키를 지우고 로그인 화면으로 보낸다.</summary>
    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await auth.LogoutAsync(SessionCookie.Read(Request), Request.Headers[HeaderNames.UserAgent].ToString(), HttpContext.RequestAborted);
        SessionCookie.Delete(Response);

        // 같은 PC의 다음 사용자가 브라우저 캐시로 앞 사용자의 화면·사진을 보지 못하게 지운다.
        // localStorage(메뉴 펼침·팝업 숨김)는 사용자 ID별로 나뉘어 있고 민감 정보가 없어 지우지 않는다.
        Response.Headers["Clear-Site-Data"] = "\"cache\"";
        return LocalRedirect(PortalSessionHandler.LoginPath);
    }

    /// <summary>협력사 가입 신청 화면.</summary>
    [HttpGet]
    public IActionResult Join() => View(JoinModel(new JoinForm(), null));

    /// <summary>
    /// 협력사 가입 신청. 본사 담당자가 승인하면 같은 ID·비밀번호로 로그인할 수 있다.
    /// 로그인과 같은 요청 한도를 둔다(ID 존재 여부를 대량으로 확인하지 못하게).
    /// </summary>
    [HttpPost, EnableRateLimiting(PortalWebExtensions.LoginRateLimitPolicy)]
    public async Task<IActionResult> Join([FromForm] JoinForm form)
    {
        var shown = new JoinForm { BizRegNo = form.BizRegNo, UserId = form.UserId, UserNm = form.UserNm, Email = form.Email };
        if (string.IsNullOrWhiteSpace(form.BizRegNo) || string.IsNullOrWhiteSpace(form.UserId) || string.IsNullOrWhiteSpace(form.UserNm)
            || string.IsNullOrWhiteSpace(form.Email) || string.IsNullOrEmpty(form.Password))
        {
            return View(JoinModel(shown, localizer[MessageKeys.InvalidInput]));
        }

        if (form.Password != form.PasswordConfirm)
        {
            return View(JoinModel(shown, localizer[PasswordMessageKeys.ConfirmMismatch]));
        }

        try
        {
            await joins.RequestAsync(new PartnerJoinRequest(form.BizRegNo, form.UserId, form.UserNm, form.Email, form.Password), HttpContext.RequestAborted);
        }
        catch (BizException ex)
        {
            return View(JoinModel(shown, localizer[ex.MessageKey, [.. ex.Args]]));
        }

        return View(JoinModel(new JoinForm(), null) with { Done = true });
    }

    /// <summary>로그인 화면 언어 선택 (쿠키에만 저장).</summary>
    [HttpPost]
    public async Task<IActionResult> Language([FromForm] string lang, [FromForm] string? returnUrl)
    {
        await languages.ChangeAsync(lang, HttpContext.RequestAborted);
        return LocalRedirect(PortalSessionHandler.LoginPath + QueryString.Create("returnUrl", SafeReturnUrl(returnUrl)));
    }

    // 로그인 결과: 성공이면 세션 쿠키를 쓰고 이동, 실패면 로그인 화면에 메시지
    private async Task<IActionResult> SignedInAsync(LoginResult result, string? userId, string? returnUrl, bool partnerPage = false)
    {
        if (!result.Succeeded || result.SessionToken is null)
        {
            return View(nameof(Login), new LoginViewModel(userId, returnUrl, result.MessageKey ?? MessageKeys.LoginFailed, partnerPage));
        }

        // 로그인된 브라우저에서 다시 로그인했으면 앞 세션을 서버에서도 끝낸다 (쿠키를 덮어쓰면 끝낼 방법이 없어진다)
        if (SessionCookie.Read(Request) is { } previous)
        {
            await auth.LogoutAsync(previous, Request.Headers[HeaderNames.UserAgent].ToString(), HttpContext.RequestAborted);
        }

        SessionCookie.Write(Response, result.SessionToken);
        return result.PasswordChangeRequired
            ? LocalRedirect(PermissionFilter.PasswordPath)
            : LocalRedirect(SafeReturnUrl(returnUrl));
    }

    private async Task<MfaViewModel> MfaModelAsync(MfaTicket ticket, string? returnUrl, string? messageKey, bool emailMode = false, string? notice = null)
    {
        var email = await auth.GetMfaEmailOptionsAsync(ticket, HttpContext.RequestAborted);
        var emailAllowed = email.CanLogin || email.EnrollCheck;
        emailMode &= emailAllowed;
        if (email.EnrollCheck && !emailMode)
        {
            // 이메일로 본인을 확인하기 전에는 등록 키를 화면에 내보내지 않는다
            return new MfaViewModel(SafeReturnUrl(returnUrl), messageKey, null, emailAllowed, false, notice, email.CanLogin, EnrollCheck: true);
        }

        MfaEnrollInfo? enroll = null;
        if (ticket.PendingSecret is { } secret && !emailMode)
        {
            var issuer = config.GetString(ConfigKeys.SiteName) is { Length: > 0 } name ? name : "Portal";
            var uri = Totp.KeyUri(issuer, ticket.UserId, secret);
            var key = string.Join(' ', Totp.ToBase32(secret).Chunk(4).Select(c => new string(c)));
            enroll = new MfaEnrollInfo(key, uri, QrSvg.Render(uri, localizer["MFA.QR_LABEL"]));
        }

        return new MfaViewModel(SafeReturnUrl(returnUrl), messageKey, enroll, emailAllowed, emailMode, notice, email.CanLogin, email.EnrollCheck);
    }

    private void WriteTicket(MfaTicket ticket)
    {
        var options = TicketCookieOptions();
        options.MaxAge = MfaTicketProtector.Lifetime;
        Response.Cookies.Append(MfaCookie, tickets.Protect(ticket), options);
    }

    private static CookieOptions TicketCookieOptions() => new()
    {
        Secure = true,
        HttpOnly = true,
        SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
    };

    private JoinViewModel JoinModel(JoinForm form, string? error) =>
        new(form, config.GetInt(ConfigKeys.PwdMinLen3types), config.GetInt(ConfigKeys.PwdMinLen2types), error);

    // 다른 사이트로 보내는 오픈 리디렉트를 막는다
    private string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) && !returnUrl.StartsWith(PortalSessionHandler.LoginPath, StringComparison.OrdinalIgnoreCase)
            ? returnUrl
            : "/";
}
