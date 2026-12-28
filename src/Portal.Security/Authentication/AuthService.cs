using System.Net;
using Microsoft.Extensions.Logging;
using Portal.Core.Config;
using Portal.Core.Context;
using Portal.Core.Errors;
using Portal.Core.Keys;
using Portal.Data;
using Portal.Security.Mfa;
using Portal.Security.Network;
using Portal.Security.Passwords;

namespace Portal.Security.Authentication;

/// <summary>
/// ID/PW 로그인, 세션 확인, 로그아웃 (설계서 5장). 쿠키 발급과 화면 이동은 웹 계층이 한다.
/// 비밀번호가 틀렸을 때는 ID가 없는 경우와 같은 메시지·같은 계산량으로 응답해 계정 존재 여부를 숨긴다.
/// 만료·IP 차단은 비밀번호가 맞았을 때만 알려 주고, 잠긴 계정은 비밀번호가 맞아도 틀렸을 때와 같은 문구로 답한다(맞았는지 드러나지 않게, fw-v1.19.0).
/// 2단계 인증 대상(협력사 <c>AUTH.PARTNER_MFA</c>, 관리자 역할 <c>AUTH.ADMIN_MFA</c>)은 비밀번호가 맞아도 세션을 만들지 않고
/// <see cref="LoginResult.MfaRequired"/>를 돌려준다. 코드를 확인하면(<see cref="VerifyMfaAsync"/>) 세션을 만든다.
/// 틀린 코드도 로그인 실패로 세어 같은 횟수에서 잠근다.
/// 이메일 인증번호를 허용하는 대상(<c>AUTH.PARTNER_EMAIL_OTP</c>, <c>AUTH.ADMIN_EMAIL_OTP</c>, 이메일 등록)은 인증 앱 대신
/// 메일로 받은 6자리 번호로도 확인할 수 있다(<see cref="SendMfaEmailAsync(Mfa.MfaTicket, string, CancellationToken)"/>, <see cref="MfaVerifyRequest.Email"/>).
/// </summary>
public sealed partial class AuthService(
    ISpExecutor sp,
    IPasswordHasher hasher,
    IPortalConfig config,
    ICurrentUser currentUser,
    TimeProvider time,
    IMfaSecretProtector mfaSecrets,
    IMfaCodeMailer otpMailer,
    ILogger<AuthService> logger,
    IEnumerable<IExternalCredentialValidator>? externalValidators = null)
{
    private const int MaxUserIdLength = 30;
    private const int MaxUserAgentLength = 300;

    // ID가 없을 때도 같은 시간이 걸리도록 비교에 쓰는 값
    private static readonly byte[] DummyHash = new byte[Pbkdf2PasswordHasher.HashSize];
    private static readonly byte[] DummySalt = new byte[Pbkdf2PasswordHasher.SaltSize];

    /// <summary>ID/PW 로그인. 성공하면 새 세션을 만든다(세션 고정 방지: 항상 새 토큰).</summary>
    public async Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var loginId = request.UserId.Trim();
        var userAgent = Truncate(request.UserAgent, MaxUserAgentLength);
        if (loginId.Length == 0 || request.Password.Length == 0 || request.Password.Length > PasswordPolicy.MaxLength)
        {
            return LoginResult.Fail(MessageKeys.LoginFailed);
        }

        loginId = Truncate(loginId, MaxUserIdLength)!;
        var user = await sp.QuerySingleAsync<AuthUser>(AuthSp.GetUser, new { P_LOGIN_USER_ID = loginId }, cancellationToken);

        if (IsFormLoginRestricted && !IsAllowedSystemLogin(loginId))
        {
            // SSO만 쓰게 한 계정: 비밀번호를 확인하지 않고(외부 검증기로도 보내지 않음) 거절한다. 남의 계정을 잠그지 못하게 실패 횟수에도 넣지 않는다.
            // 허용된 계정이 무엇인지 드러나지 않게 문구와 계산 시간은 비밀번호 오류와 같게 둔다
            _ = hasher.Verify(request.Password, DummyHash, DummySalt);
            await FailAsync(loginId, LoginResultCodes.FailMethod, userAgent, cancellationToken);
            return LoginResult.Fail(MessageKeys.LoginFailed);
        }

        // 외부 검증기(AD 등)가 맡는 사용자는 포털 비밀번호 해시 대신 검증기로 확인한다 (PWD_HASH가 NULL이어도 로그인 가능)
        var external = user is not null && (!request.PartnerPage || user.UserTypeCd == "PARTNER")
            ? await FindExternalValidatorAsync(user.UserId, cancellationToken)
            : null;

        bool passwordOk;
        if (external is not null)
        {
            ExternalCredentialResult checkedResult;
            try
            {
                checkedResult = await external.ValidateAsync(user!.UserId, request.Password, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 예외 내용에 비밀번호·DN이 섞일 수 있어 형식 이름만 남긴다
                LogExternalFailed(logger, user!.UserId, ex.GetType().Name);
                return LoginResult.Fail(AuthMessageKeys.ExternalUnavailable);
            }

            if (checkedResult.FailureCode == ExternalCredentialResult.Unavailable)
            {
                // 서버 장애는 틀린 비밀번호가 아니므로 실패 횟수에 넣지 않는다
                LogExternalFailed(logger, user!.UserId, ExternalCredentialResult.Unavailable);
                return LoginResult.Fail(AuthMessageKeys.ExternalUnavailable);
            }

            passwordOk = checkedResult.Success;

            // 포털 비밀번호 경로와 같은 계산을 한 번 해서 응답 시간 차이를 줄인다 (2026-12 보안 점검 #33: AD 사용자 여부 노출).
            // 외부 서버 응답 시간 차이는 남는다
            _ = hasher.Verify(request.Password, DummyHash, DummySalt);
        }
        else if (user is { PwdHash: { } pwdHash, PwdSalt: { } pwdSalt } && (!request.PartnerPage || user.UserTypeCd == "PARTNER"))
        {
            passwordOk = hasher.Verify(request.Password, pwdHash, pwdSalt);
        }
        else
        {
            // 없는 ID, AD 전용 계정, 협력사 화면에 들어온 본사 계정: 결과는 버리고 계산만 한다
            _ = hasher.Verify(request.Password, DummyHash, DummySalt);
            passwordOk = false;
        }

        if (user is null || !passwordOk)
        {
            await FailAsync(user?.UserId ?? loginId, LoginResultCodes.FailPassword, userAgent, cancellationToken);
            return LoginResult.Fail(MessageKeys.LoginFailed);
        }

        return await CompleteAsync(user, external is not null ? AuthMethods.Ad : AuthMethods.Form, userAgent, cancellationToken);
    }

    /// <summary>
    /// 외부(Entra ID 등 SSO)에서 본인 확인이 끝난 사용자의 로그인. 비밀번호 확인만 빼고 ID/PW 로그인과 같은 규칙(계정 상태·IP·점검 모드·2단계 인증·중복 로그인)을 적용한다.
    /// <paramref name="userId"/>를 그대로 믿으므로 웹 계층(<c>IExternalSignIn</c>)만 부른다. 시스템 유형 계정은 연결이 잘못되면 최고 관리자가 되므로 항상 거절한다.
    /// </summary>
    internal async Task<LoginResult> LoginExternalAsync(string userId, string? userAgent, CancellationToken cancellationToken = default)
    {
        var loginId = userId.Trim();
        if (loginId.Length == 0)
        {
            return LoginResult.Fail(AuthMessageKeys.Expired);
        }

        loginId = Truncate(loginId, MaxUserIdLength)!;
        userAgent = Truncate(userAgent, MaxUserAgentLength);
        var user = await sp.QuerySingleAsync<AuthUser>(AuthSp.GetUser, new { P_LOGIN_USER_ID = loginId }, cancellationToken);
        if (user is null)
        {
            await FailAsync(loginId, LoginResultCodes.FailExpired, userAgent, cancellationToken, AuthMethods.Sso);
            return LoginResult.Fail(AuthMessageKeys.Expired);
        }

        return await CompleteAsync(user, AuthMethods.Sso, userAgent, cancellationToken);
    }

    // 본인 확인이 끝난 뒤의 공통 처리: 계정 상태 확인 → 2단계 인증 대상이면 대기표 → 세션
    private async Task<LoginResult> CompleteAsync(AuthUser user, string method, string? userAgent, CancellationToken cancellationToken)
    {
        if (Deny(user, method) is { } denied)
        {
            await FailAsync(user.UserId, denied.ResultCd, userAgent, cancellationToken, method);

            // 비밀번호를 받는 화면에서는 잠긴 계정의 비밀번호가 맞았는지 드러내지 않는다. SSO는 이미 본인임이 확인되어 그대로 알린다
            var hide = denied.MessageKey == AuthMessageKeys.Locked && method != AuthMethods.Sso;
            return LoginResult.Fail(hide ? MessageKeys.LoginFailed : denied.MessageKey);
        }

        return RequiresMfa(user, method)
            ? new LoginResult(false, null, UserId: user.UserId, MfaRequired: true, MfaEnrolled: user.MfaSecretEnc is not null, MfaStamp: StampOf(user, userAgent), AuthMethod: method)
            : await CreateSessionAsync(user, method, null, userAgent, cancellationToken);
    }

    /// <summary>
    /// 2단계 인증 코드를 확인하고 세션을 만든다. 등록 중이면(대기표에 새 비밀키) 코드가 맞을 때 비밀키를 저장한다.
    /// 계정 상태(잠김·만료·IP)는 비밀번호 확인 뒤 바뀌었을 수 있어 다시 확인한다.
    /// </summary>
    public async Task<LoginResult> VerifyMfaAsync(MfaVerifyRequest request, CancellationToken cancellationToken = default)
    {
        var userAgent = Truncate(request.UserAgent, MaxUserAgentLength);
        var user = await sp.QuerySingleAsync<AuthUser>(AuthSp.GetUser, new { P_LOGIN_USER_ID = request.Ticket.UserId }, cancellationToken);
        if (user is null || !IsTicketValid(request.Ticket, user, userAgent))
        {
            return LoginResult.Fail(AuthMessageKeys.MfaExpired);
        }

        var mfaMethod = AuthMethods.WithMfa(request.Ticket.Method);
        if (Deny(user, request.Ticket.Method) is { } denied)
        {
            await FailAsync(user.UserId, denied.ResultCd, userAgent, cancellationToken, mfaMethod);
            return LoginResult.Fail(denied.MessageKey);
        }

        if (request.Email)
        {
            return await VerifyEmailOtpAsync(user, request, userAgent, mfaMethod, cancellationToken);
        }

        var enrolling = user.MfaSecretEnc is null;
        if (enrolling && !request.Ticket.EmailVerified && RequiresEnrollEmail(user))
        {
            // 화면은 등록 정보를 보여 주지 않는다. 확인을 건너뛰고 바로 보낸 요청이다
            return LoginResult.Fail(AuthMessageKeys.MfaExpired);
        }

        byte[]? secret;
        try
        {
            secret = enrolling ? request.Ticket.PendingSecret : mfaSecrets.Unprotect(user.MfaSecretEnc!);
        }
        catch (System.Security.Cryptography.CryptographicException ex)
        {
            // 키 폴더를 잃었거나 바뀌었다: 관리자가 2단계 인증을 초기화해야 다시 등록할 수 있다
            LogBadMfaSecret(logger, user.UserId, ex);
            return LoginResult.Fail(AuthMessageKeys.MfaExpired);
        }

        if (secret is not { Length: Totp.SecretSize })
        {
            return LoginResult.Fail(AuthMessageKeys.MfaExpired);
        }

        var step = Totp.Verify(secret, request.Code, time.GetUtcNow(), user.MfaLastStep);
        if (step is null)
        {
            var failed = await FailAsync(user.UserId, LoginResultCodes.FailMfa, userAgent, cancellationToken, mfaMethod);
            return LoginResult.Fail(failed?.LockYn == "Y" ? AuthMessageKeys.Locked : AuthMessageKeys.MfaInvalid);
        }

        if (enrolling)
        {
            try
            {
                await sp.ExecuteAsync(
                    AuthSp.MfaSave,
                    new { P_LOGIN_USER_ID = user.UserId, P_MFA_SECRET_ENC = mfaSecrets.Protect(secret), P_MFA_STEP = step },
                    cancellationToken);
            }
            catch (BizException ex) when (ex.MessageKey == MessageKeys.Concurrency)
            {
                // 다른 창에서 먼저 등록했다: 등록한 키의 코드로 다시 입력해야 한다
                return LoginResult.Fail(AuthMessageKeys.MfaExpired);
            }
        }

        return await CreateSessionAsync(user, mfaMethod, enrolling ? null : step, userAgent, cancellationToken);
    }

    /// <summary>이메일 인증번호를 쓸 수 있는 사용자인지 (화면에 [이메일로 받기]를 보일지).</summary>
    public async Task<bool> CanUseEmailOtpAsync(string userId, CancellationToken cancellationToken = default) =>
        await sp.QuerySingleAsync<AuthUser>(AuthSp.GetUser, new { P_LOGIN_USER_ID = userId }, cancellationToken) is { } user
        && AllowsEmailOtp(user);

    /// <summary>2단계 인증 화면에서 이메일 인증번호로 할 수 있는 일 (로그인, 인증 앱 등록 전 본인 확인).</summary>
    public async Task<MfaEmailOptions> GetMfaEmailOptionsAsync(Mfa.MfaTicket ticket, CancellationToken cancellationToken = default) =>
        await sp.QuerySingleAsync<AuthUser>(AuthSp.GetUser, new { P_LOGIN_USER_ID = ticket.UserId }, cancellationToken) is { } user
            ? new MfaEmailOptions(AllowsEmailOtp(user), !ticket.EmailVerified && RequiresEnrollEmail(user))
            : new MfaEmailOptions(false, false);

    /// <summary>
    /// 이메일 인증번호를 만들어 메일로 보낸다. 제한(60초 간격, 1시간 5통)을 넘으면 보내지 않고 사유를 돌려준다.
    /// 번호는 해시만 DB에 두고 원문은 메일로만 나간다. 메일을 못 보내면 번호를 쓸 수 없지만 1분 뒤 다시 보낼 수 있다.
    /// </summary>
    public async Task<MfaEmailSendResult> SendMfaEmailAsync(Mfa.MfaTicket ticket, CancellationToken cancellationToken = default) =>
        await SendMfaEmailAsync(ticket, null, cancellationToken);

    /// <summary>이메일 인증번호 발송. <paramref name="userAgent"/>는 대기표를 받은 브라우저인지 확인하는 데 쓴다.</summary>
    public async Task<MfaEmailSendResult> SendMfaEmailAsync(Mfa.MfaTicket ticket, string? userAgent, CancellationToken cancellationToken = default)
    {
        var user = await sp.QuerySingleAsync<AuthUser>(AuthSp.GetUser, new { P_LOGIN_USER_ID = ticket.UserId }, cancellationToken);
        if (user is null || !IsTicketValid(ticket, user, Truncate(userAgent, MaxUserAgentLength)) || Deny(user, ticket.Method) is not null)
        {
            return new MfaEmailSendResult(false, AuthMessageKeys.MfaExpired);
        }

        if (!AllowsEmailOtp(user) && !RequiresEnrollEmail(user))
        {
            return new MfaEmailSendResult(false, AuthMessageKeys.OtpMailFailed);
        }

        var code = EmailOtp.NewCode();
        OtpIssued? issued;
        try
        {
            issued = await sp.QuerySingleAsync<OtpIssued>(
                AuthSp.OtpIssue,
                new { P_LOGIN_USER_ID = user.UserId, P_CODE_HASH = EmailOtp.Hash(user.UserId, code) },
                cancellationToken);
        }
        catch (BizException ex) when (ex.SqlErrorNumber == AuthSp.OtpTooSoonError)
        {
            return new MfaEmailSendResult(false, AuthMessageKeys.OtpTooSoon);
        }
        catch (BizException ex) when (ex.SqlErrorNumber == AuthSp.OtpLimitError)
        {
            return new MfaEmailSendResult(false, AuthMessageKeys.OtpLimit);
        }

        try
        {
            await otpMailer.SendAsync(issued!.EmailEnc!, issued.LangCd, code, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogOtpMailFailed(logger, user.UserId, ex.GetType().Name);
            return new MfaEmailSendResult(false, AuthMessageKeys.OtpMailFailed);
        }

        return new MfaEmailSendResult(true, AuthMessageKeys.OtpSent);
    }

    private async Task<LoginResult> VerifyEmailOtpAsync(AuthUser user, MfaVerifyRequest request, string? userAgent, string mfaMethod, CancellationToken cancellationToken)
    {
        // 등록 전 본인 확인만 되는 계정은 이메일 번호로 로그인할 수 없다
        var enroll = request.Enroll && RequiresEnrollEmail(user);
        if (!enroll && !AllowsEmailOtp(user))
        {
            return LoginResult.Fail(AuthMessageKeys.MfaExpired);
        }

        var code = request.Code;
        var matched = EmailOtp.IsWellFormed(code)
            && (await sp.QuerySingleAsync<OtpVerified>(
                AuthSp.OtpVerify,
                new { P_LOGIN_USER_ID = user.UserId, P_CODE_HASH = EmailOtp.Hash(user.UserId, code!) },
                cancellationToken))?.MatchYn == "Y";
        if (!matched)
        {
            var failed = await FailAsync(user.UserId, LoginResultCodes.FailMfa, userAgent, cancellationToken, mfaMethod);
            return LoginResult.Fail(failed?.LockYn == "Y" ? AuthMessageKeys.Locked : AuthMessageKeys.OtpInvalid);
        }

        if (enroll)
        {
            return new LoginResult(false, null, UserId: user.UserId, EnrollConfirmed: true);
        }

        // 인증 앱을 등록하지 않아도 되고, 등록된 TOTP 단계(MFA_LAST_STEP)는 건드리지 않는다
        return await CreateSessionAsync(user, mfaMethod, null, userAgent, cancellationToken);
    }

    /// <summary>
    /// 이메일 인증번호 허용 여부: 2단계 인증 대상이면서 이메일이 있고, 해당 구분의 설정을 켠 경우
    /// (협력사 <c>AUTH.PARTNER_EMAIL_OTP</c>, 관리자 역할 <c>AUTH.ADMIN_EMAIL_OTP</c>).
    /// </summary>
    private bool AllowsEmailOtp(AuthUser user) =>
        user.HasEmail == "Y"
        && ((user.UserTypeCd == "PARTNER" && config.GetBool(ConfigKeys.AuthPartnerMfa) && config.GetBool(ConfigKeys.AuthPartnerEmailOtp))
            || (user.AdminYn == "Y" && config.GetBool(ConfigKeys.AuthAdminMfa) && config.GetBool(ConfigKeys.AuthAdminEmailOtp)));

    /// <summary>
    /// 인증 앱을 처음 등록하기 전에 이메일로 본인을 확인해야 하는지 (<c>AUTH.MFA_ENROLL_EMAIL</c>). 비밀번호만 아는 사람이 먼저 등록하지 못하게 한다.
    /// 이메일이 없는 계정이나 메일을 보내지 않는 서버에서는 확인할 방법이 없어 적용하지 않는다.
    /// </summary>
    private bool RequiresEnrollEmail(AuthUser user) =>
        user.MfaSecretEnc is null && user.HasEmail == "Y"
        && config.GetBool(ConfigKeys.MailEnabled) && config.GetBool(ConfigKeys.AuthMfaEnrollEmail);

    private string StampOf(AuthUser user, string? userAgent) => MfaStamp.Create(
        user.LastLoginDt, user.PwdChgDt, user.PwdHash, user.MfaSecretEnc,
        config.GetBool(ConfigKeys.SessionBindUa) ? userAgent : null,
        config.GetBool(ConfigKeys.SessionBindIp) ? currentUser.ClientIp : null);

    // 화면에서 온 대기표에는 항상 표시가 있다(MfaTicketProtector). 없는 것은 코드가 직접 만든 대기표뿐이다
    private bool IsTicketValid(Mfa.MfaTicket ticket, AuthUser user, string? userAgent) =>
        ticket.Stamp is null || string.Equals(ticket.Stamp, StampOf(user, userAgent), StringComparison.Ordinal);

    /// <summary>
    /// 2단계 인증 대상인지. AD 비밀번호는 <c>AUTH.AD_MFA</c>, SSO는 <c>AUTH.SSO_MFA</c>, 포털 ID/PW 협력사는 <c>AUTH.PARTNER_MFA</c>를 따른다.
    /// 관리자 역할(<c>AUTH.ADMIN_MFA</c>)은 어느 방식으로 로그인하든 따로 적용한다. <c>USP_AUTH_SESSION_CHECK_EXEC</c>의 정책과 같아야 한다.
    /// </summary>
    private bool RequiresMfa(AuthUser user, string method) =>
        method switch
        {
            AuthMethods.Ad => config.GetBool(ConfigKeys.AuthAdMfa),
            AuthMethods.Sso => config.GetString(ConfigKeys.AuthSsoMfa) != "N", // 설정이 없으면 안전하게 2단계 인증을 거친다
            _ => user.UserTypeCd == "PARTNER" && config.GetBool(ConfigKeys.AuthPartnerMfa),
        }
        || (user.AdminYn == "Y" && config.GetBool(ConfigKeys.AuthAdminMfa));

    /// <summary>
    /// 이 사용자를 맡을 외부 검증기. 설정 <c>AUTH.MODE</c>가 FORM이면 검증기를 쓰지 않고 항상 포털 비밀번호로 확인한다.
    /// 검증기가 등록되지 않았으면 null(기존 동작 그대로).
    /// </summary>
    private async Task<IExternalCredentialValidator?> FindExternalValidatorAsync(string userId, CancellationToken cancellationToken)
    {
        if (externalValidators is null || config.GetString(ConfigKeys.AuthMode) == "FORM")
        {
            return null;
        }

        foreach (var validator in externalValidators)
        {
            if (await validator.CanHandleAsync(userId, cancellationToken))
            {
                return validator;
            }
        }

        return null;
    }

    private async Task<LoginResult> CreateSessionAsync(AuthUser user, string authMethod, long? mfaStep, string? userAgent, CancellationToken cancellationToken)
    {
        var (token, hash) = SessionToken.Create();
        LoginSession? session;
        try
        {
            session = await sp.QuerySingleAsync<LoginSession>(
                AuthSp.LoginSuccess,
                new { P_LOGIN_USER_ID = user.UserId, P_SESSION_HASH = hash, P_AUTH_METHOD_CD = authMethod, P_USER_AGENT = userAgent, P_MFA_STEP = mfaStep },
                cancellationToken);
        }
        catch (BizException ex) when (ex.SqlErrorNumber == AuthSp.ConcurrentDeniedError)
        {
            await FailAsync(user.UserId, LoginResultCodes.FailDuplicate, userAgent, cancellationToken, authMethod);
            return LoginResult.Fail(AuthMessageKeys.ConcurrentDenied);
        }
        catch (BizException ex) when (ex.SqlErrorNumber == AuthSp.MfaReplayError)
        {
            // 같은 코드가 동시에 두 번 들어왔다
            await FailAsync(user.UserId, LoginResultCodes.FailMfa, userAgent, cancellationToken, authMethod);
            return LoginResult.Fail(AuthMessageKeys.MfaInvalid);
        }

        return new LoginResult(
            true,
            null,
            token,
            user.UserId,
            IsPasswordChangeRequired(user.PwdChgReqYn, user.PwdChgDt, authMethod),
            session!.ExpireDt);
    }

    /// <summary>요청마다 세션을 확인하고 비활동 만료 시각을 연장한다.</summary>
    public Task<SessionCheckResult> CheckSessionAsync(string? token, CancellationToken cancellationToken = default) =>
        CheckSessionAsync(token, extend: true, cancellationToken);

    /// <summary>
    /// 세션 확인. <paramref name="extend"/>가 false면 비활동 만료 시각을 늘리지 않는다
    /// (헤더 알림 배지처럼 사용자가 하지 않은 백그라운드 요청이 자동 로그아웃을 막지 않도록).
    /// </summary>
    public Task<SessionCheckResult> CheckSessionAsync(string? token, bool extend, CancellationToken cancellationToken = default) =>
        CheckSessionAsync(token, extend, null, cancellationToken);

    /// <summary>
    /// 세션 확인. <paramref name="userAgent"/>는 지금 요청의 브라우저로, 로그인 때와 다르면 SP가 세션을 끝낸다(<c>SESSION.BIND_UA</c>).
    /// IP는 공통 파라미터 <c>@P_CLIENT_IP</c>로 함께 넘어가 <c>SESSION.BIND_IP</c>로 비교한다.
    /// </summary>
    public async Task<SessionCheckResult> CheckSessionAsync(string? token, bool extend, string? userAgent, CancellationToken cancellationToken = default)
    {
        if (!SessionToken.IsWellFormed(token))
        {
            return new SessionCheckResult(null, null);
        }

        var row = await sp.QuerySingleAsync<SessionUser>(
            AuthSp.SessionCheck,
            new { P_SESSION_HASH = SessionToken.Hash(token!), P_TOUCH_YN = extend ? "Y" : "N", P_USER_AGENT = Truncate(userAgent, MaxUserAgentLength) },
            cancellationToken);
        return row switch
        {
            null => new SessionCheckResult(null, null),
            { EndReasonCd: not null } => new SessionCheckResult(null, row.EndReasonCd),
            _ => new SessionCheckResult(row, null),
        };
    }

    /// <summary>
    /// 세션 토큰을 새로 발급한다(<see cref="SessionUser.RotateDueYn"/>가 Y일 때). 새 쿠키 값을 돌려주고,
    /// 다른 요청이 먼저 교체했거나 세션이 끝났으면 null(쿠키를 바꾸지 않는다).
    /// </summary>
    public async Task<string?> RotateSessionAsync(string? token, CancellationToken cancellationToken = default)
    {
        if (!SessionToken.IsWellFormed(token))
        {
            return null;
        }

        var (newToken, newHash) = SessionToken.Create();
        var rotated = await sp.QuerySingleAsync<int>(
            AuthSp.SessionRotate,
            new { P_SESSION_HASH = SessionToken.Hash(token!), P_NEW_SESSION_HASH = newHash },
            cancellationToken);
        return rotated > 0 ? newToken : null;
    }

    /// <summary>로그아웃. 이미 끝난 세션이어도 오류 없이 끝난다.</summary>
    public async Task LogoutAsync(string? token, string? userAgent, CancellationToken cancellationToken = default)
    {
        if (!SessionToken.IsWellFormed(token))
        {
            return;
        }

        await sp.ExecuteAsync(
            AuthSp.Logout,
            new { P_SESSION_HASH = SessionToken.Hash(token!), P_USER_AGENT = Truncate(userAgent, MaxUserAgentLength) },
            cancellationToken);
    }

    /// <summary>비밀번호 변경이 필요한지: 강제 표시, 변경 이력 없음, 변경 주기(<c>PWD.EXPIRE_DAYS</c>, 0이면 만료 없음) 경과.</summary>
    public bool IsPasswordChangeRequired(string pwdChgReqYn, DateTime? pwdChgDt, string? authMethodCd = null)
    {
        // AD·SSO로 로그인한 세션은 포털 비밀번호를 쓰지 않으므로 변경을 강제하지 않는다
        if (authMethodCd is AuthMethods.Ad or AuthMethods.AdMfa or AuthMethods.Sso or AuthMethods.SsoMfa)
        {
            return false;
        }

        if (pwdChgReqYn == "Y" || pwdChgDt is null)
        {
            return true;
        }

        var expireDays = config.GetInt(ConfigKeys.PwdExpireDays);
        var changedUtc = DateTime.SpecifyKind(pwdChgDt.Value, DateTimeKind.Utc);
        return expireDays > 0 && changedUtc.AddDays(expireDays) < time.GetUtcNow().UtcDateTime;
    }

    private (string ResultCd, string MessageKey)? Deny(AuthUser user, string method)
    {
        switch (user.AccountStat)
        {
            case "OK":
                break;
            case "LOCKED":
                return (LoginResultCodes.FailLocked, AuthMessageKeys.Locked);
            default:
                return (LoginResultCodes.FailExpired, AuthMessageKeys.Expired);
        }

        // 시스템 유형 계정은 지정한 ID(기본: 설치 관리자 sysadmin)만 화면 로그인 (2026-12 보안 점검 #7). SSO로는 어떤 시스템 계정도 들어올 수 없다
        if (user.UserTypeCd == "SYSTEM" && (method == AuthMethods.Sso || !IsAllowedSystemLogin(user.UserId)))
        {
            return (LoginResultCodes.FailExpired, AuthMessageKeys.Expired);
        }

        // 비밀번호를 확인한 뒤 2단계 인증 화면에 있는 동안 ID/PW 로그인을 막은 경우
        if (method != AuthMethods.Sso && IsFormLoginRestricted && !IsAllowedSystemLogin(user.UserId))
        {
            return (LoginResultCodes.FailMethod, MessageKeys.LoginFailed);
        }

        // 점검 모드에는 관리자 역할만 (2026-12 보안 점검 #12). 이미 로그인한 세션은 세션 확인 SP가 끊는다
        if (user.AdminYn != "Y" && config.GetString(ConfigKeys.SysMaintenanceMode) == "Y")
        {
            return (LoginResultCodes.Maintenance, AuthMessageKeys.Maintenance);
        }

        try
        {
            var ip = IPAddress.TryParse(currentUser.ClientIp, out var parsed) ? parsed : null;
            return IpAllowList.Parse(user.AllowIpList).Allows(ip) ? null : (LoginResultCodes.FailIp, AuthMessageKeys.IpDenied);
        }
        catch (FormatException ex)
        {
            // 목록이 잘못되었으면 모두 허용하지 않고 막는다(관리자가 회사 관리 화면에서 고친다)
            LogBadAllowList(logger, user.CompanyCd, ex);
            return (LoginResultCodes.FailIp, AuthMessageKeys.IpDenied);
        }
    }

    /// <summary>ID/PW 로그인을 <c>AUTH.SYSTEM_LOGIN_IDS</c>의 계정으로 제한했는지 (<c>AUTH.FORM_LOGIN = SYSTEM_ONLY</c>). 이미 열린 세션은 끊지 않는다.</summary>
    public bool IsFormLoginRestricted => string.Equals(config.GetString(ConfigKeys.AuthFormLogin), "SYSTEM_ONLY", StringComparison.OrdinalIgnoreCase);

    private bool IsAllowedSystemLogin(string userId) =>
        (config.GetString(ConfigKeys.AuthSystemLoginIds) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(userId, StringComparer.OrdinalIgnoreCase);

    private Task<LoginFailResult?> FailAsync(string loginId, string resultCd, string? userAgent, CancellationToken cancellationToken, string authMethod = AuthMethods.Form) =>
        sp.QuerySingleAsync<LoginFailResult>(
            AuthSp.LoginFail,
            new { P_LOGIN_USER_ID = loginId, P_LOGIN_RESULT_CD = resultCd, P_AUTH_METHOD_CD = authMethod, P_USER_AGENT = userAgent },
            cancellationToken);

    private static string? Truncate(string? value, int max) =>
        value is { Length: > 0 } v && v.Length > max ? v[..max] : value;

    [LoggerMessage(Level = LogLevel.Error, Message = "회사 {CompanyCd}의 허용 IP 목록 형식이 잘못되어 로그인을 막았습니다")]
    private static partial void LogBadAllowList(ILogger logger, string companyCd, Exception ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "사용자 {UserId}의 외부 인증(AD) 확인에 실패했습니다: {Error}")]
    private static partial void LogExternalFailed(ILogger logger, string userId, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "사용자 {UserId}에게 이메일 인증번호를 보내지 못했습니다: {Error}")]
    private static partial void LogOtpMailFailed(ILogger logger, string userId, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "사용자 {UserId}의 2단계 인증 비밀키를 풀 수 없습니다 (Data Protection 키 확인, 관리자가 초기화하면 다시 등록)")]
    private static partial void LogBadMfaSecret(ILogger logger, string userId, Exception ex);
}
