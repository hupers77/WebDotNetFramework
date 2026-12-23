using Portal.Core.Errors;
using Portal.Core.Keys;
using Microsoft.AspNetCore.DataProtection;
using Portal.Security.Authentication;
using Portal.Security.Mfa;
using Portal.Testing;

namespace Portal.UnitTests.Security;

public sealed class AuthServiceTests
{
    private const string Pwd = "Portal!2026";

    private readonly FakeSpExecutor _sp = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakePortalConfig _config = new();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Anonymous();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 21, 0, 0, 0, TimeSpan.Zero));

    private readonly FakeMfaCodeMailer _mailer = new();
    private readonly DataProtectionMfaSecretProtector _mfa = new(new EphemeralDataProtectionProvider());

    private AuthService Service => new(_sp, _hasher, _config, _user, _time, _mfa, _mailer, Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthService>.Instance);

    public AuthServiceTests()
    {
        _user.ClientIp = "10.1.2.3";
        // 기본 테스트는 비밀번호만 본다. 2단계 인증은 아래 MFA 테스트에서 켠다.
        _config.Set(ConfigKeys.AuthPartnerMfa, "N");
        _sp.Returns(AuthSp.LoginSuccess, new LoginSession { ExpireDt = new DateTime(2026, 10, 21, 0, 30, 0, DateTimeKind.Utc) })
           .Returns(AuthSp.LoginFail, new LoginFailResult());
    }

    private static AuthUser User(string stat = "OK", string? allowIp = null, string chgReq = "N", DateTime? chgDt = null)
    {
        var hash = FakePasswordHasher.Make(Pwd);
        return new AuthUser
        {
            UserId = "hong",
            CompanyCd = "P0001",
            UserTypeCd = "PARTNER",
            PwdHash = hash.Hash,
            PwdSalt = hash.Salt,
            PwdChgReqYn = chgReq,
            PwdChgDt = chgDt ?? new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
            AllowIpList = allowIp,
            AccountStat = stat,
        };
    }

    private void Given(AuthUser? user) => _sp.Returns(AuthSp.GetUser, user);

    private string? LoggedResult() =>
        _sp.Calls.Any(c => c.SpName == AuthSp.LoginFail) ? (string?)_sp.LastCall(AuthSp.LoginFail).Parameters["P_LOGIN_RESULT_CD"] : null;

    [Fact]
    public async Task 성공_새세션토큰_해시만DB로_로그는SP가()
    {
        Given(User());

        var result = await Service.LoginAsync(new LoginRequest(" HONG ", Pwd, "Edge"));

        Assert.True(result.Succeeded);
        Assert.Equal("hong", result.UserId);
        Assert.False(result.PasswordChangeRequired);
        var call = _sp.LastCall(AuthSp.LoginSuccess);
        Assert.Equal(SessionToken.Hash(result.SessionToken!), call.Parameters["P_SESSION_HASH"]);
        Assert.Equal("hong", call.Parameters["P_LOGIN_USER_ID"]);
        Assert.Equal("HONG", _sp.LastCall(AuthSp.GetUser).Parameters["P_LOGIN_USER_ID"]);
        Assert.Null(LoggedResult());
    }

    [Fact]
    public async Task 없는ID_비밀번호오류와같은메시지_비교도한다()
    {
        Given(null);

        var result = await Service.LoginAsync(new LoginRequest("nobody", Pwd, null));

        Assert.False(result.Succeeded);
        Assert.Equal(MessageKeys.LoginFailed, result.MessageKey);
        Assert.Equal(1, _hasher.VerifyCount);
        Assert.Equal(LoginResultCodes.FailPassword, LoggedResult());
        Assert.Equal("nobody", _sp.LastCall(AuthSp.LoginFail).Parameters["P_LOGIN_USER_ID"]);
    }

    [Fact]
    public async Task 비밀번호오류_실패처리()
    {
        Given(User());

        var result = await Service.LoginAsync(new LoginRequest("hong", "wrong", null));

        Assert.Equal(MessageKeys.LoginFailed, result.MessageKey);
        Assert.Equal(LoginResultCodes.FailPassword, LoggedResult());
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.LoginSuccess);
    }

    [Fact]
    public async Task 잠긴계정_비밀번호가틀리면_잠김을알리지않는다()
    {
        Given(User(stat: "LOCKED"));

        var result = await Service.LoginAsync(new LoginRequest("hong", "wrong", null));

        Assert.Equal(MessageKeys.LoginFailed, result.MessageKey);
    }

    [Theory]
    [InlineData("LOCKED", MessageKeys.LoginFailed, // 비밀번호가 맞았는지 드러나지 않게
        LoginResultCodes.FailLocked)]
    [InlineData("EXPIRED", AuthMessageKeys.Expired, LoginResultCodes.FailExpired)]
    public async Task 비밀번호가맞아도_사용불가계정은거부(string stat, string messageKey, string resultCd)
    {
        Given(User(stat: stat));

        var result = await Service.LoginAsync(new LoginRequest("hong", Pwd, null));

        Assert.False(result.Succeeded);
        Assert.Equal(messageKey, result.MessageKey);
        Assert.Equal(resultCd, LoggedResult());
    }

    [Theory]
    [InlineData("10.1.0.0/16", true)]
    [InlineData("192.168.0.0/24", false)]
    [InlineData("잘못된값", false)] // 형식 오류는 막는다
    public async Task 협력사허용IP(string allowIp, bool expected)
    {
        Given(User(allowIp: allowIp));

        var result = await Service.LoginAsync(new LoginRequest("hong", Pwd, null));

        Assert.Equal(expected, result.Succeeded);
        if (!expected)
        {
            Assert.Equal(AuthMessageKeys.IpDenied, result.MessageKey);
            Assert.Equal(LoginResultCodes.FailIp, LoggedResult());
        }
    }

    [Fact]
    public async Task 중복로그인거부정책_SP오류를메시지로()
    {
        Given(User());
        _sp.Throws(AuthSp.LoginSuccess, new BizException(AuthMessageKeys.ConcurrentDenied, AuthSp.ConcurrentDeniedError, new InvalidOperationException()));

        var result = await Service.LoginAsync(new LoginRequest("hong", Pwd, null));

        Assert.Equal(AuthMessageKeys.ConcurrentDenied, result.MessageKey);
        Assert.Equal(LoginResultCodes.FailDuplicate, LoggedResult());
    }

    [Theory]
    [InlineData("", Pwd)]
    [InlineData("hong", "")]
    public async Task 빈입력_DB조회없이실패(string id, string pwd)
    {
        var result = await Service.LoginAsync(new LoginRequest(id, pwd, null));

        Assert.Equal(MessageKeys.LoginFailed, result.MessageKey);
        Assert.Empty(_sp.Calls);
    }

    [Fact]
    public async Task 긴입력_ID는30자_브라우저정보는300자로잘라기록()
    {
        Given(null);

        await Service.LoginAsync(new LoginRequest(new string('a', 50), Pwd, new string('b', 400)));

        var call = _sp.LastCall(AuthSp.LoginFail);
        Assert.Equal(30, ((string)call.Parameters["P_LOGIN_USER_ID"]!).Length);
        Assert.Equal(300, ((string)call.Parameters["P_USER_AGENT"]!).Length);
    }

    [Theory]
    [InlineData("Y", 1, true)]    // 강제 표시
    [InlineData("N", 89, false)]
    [InlineData("N", 91, true)]   // 90일 경과
    public void 비밀번호변경필요(string chgReq, int daysAgo, bool expected) =>
        Assert.Equal(expected, Service.IsPasswordChangeRequired(chgReq, _time.GetUtcNow().UtcDateTime.AddDays(-daysAgo)));

    [Fact]
    public void 비밀번호변경필요_변경이력없음_또는_만료없음설정()
    {
        Assert.True(Service.IsPasswordChangeRequired("N", null));
        _config.Set("PWD.EXPIRE_DAYS", "0");
        Assert.False(Service.IsPasswordChangeRequired("N", new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public async Task 세션확인_정상_종료_모름()
    {
        var (token, hash) = SessionToken.Create();
        _sp.Returns(AuthSp.SessionCheck, p => (string)p["P_SESSION_HASH"]! == hash
            ? new SessionUser { UserId = "hong" }
            : new SessionUser { EndReasonCd = LoginResultCodes.Kicked });

        var ok = await Service.CheckSessionAsync(token);
        var kicked = await Service.CheckSessionAsync(SessionToken.Create().Token);
        var malformed = await Service.CheckSessionAsync("bad");

        Assert.Equal("hong", ok.User!.UserId);
        Assert.Null(kicked.User);
        Assert.Equal(AuthMessageKeys.SessionKicked, kicked.EndMessageKey);
        Assert.Null(malformed.User);
        Assert.Equal(2, _sp.Calls.Count);
    }

    [Fact]
    public async Task 세션확인_브라우저를_300자까지_넘겨_SP가_바인딩을_비교한다()
    {
        var (token, _) = SessionToken.Create();
        _sp.Returns(AuthSp.SessionCheck, _ => new SessionUser { UserId = "hong" });

        await Service.CheckSessionAsync(token, extend: true, new string('a', 400));
        await Service.CheckSessionAsync(token, extend: false, cancellationToken: default);

        Assert.Equal(new string('a', 300), _sp.Calls[0].Parameters["P_USER_AGENT"]);
        Assert.Equal("Y", _sp.Calls[0].Parameters["P_TOUCH_YN"]);
        Assert.Null(_sp.Calls[1].Parameters["P_USER_AGENT"]);
        Assert.Equal("N", _sp.Calls[1].Parameters["P_TOUCH_YN"]);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task 토큰교체_교체됐을때만_새토큰(int rotated, bool expectToken)
    {
        var (token, hash) = SessionToken.Create();
        _sp.Returns(AuthSp.SessionRotate, rotated);

        var newToken = await Service.RotateSessionAsync(token);

        Assert.Equal(expectToken, newToken is not null);
        Assert.Equal(hash, _sp.Calls[0].Parameters["P_SESSION_HASH"]);
        var newHash = (string)_sp.Calls[0].Parameters["P_NEW_SESSION_HASH"]!;
        Assert.NotEqual(hash, newHash);
        if (newToken is not null)
        {
            Assert.True(SessionToken.IsWellFormed(newToken));
            Assert.Equal(SessionToken.Hash(newToken), newHash);
        }

        Assert.Null(await Service.RotateSessionAsync("bad"));
        Assert.Single(_sp.Calls);
    }

    [Fact]
    public async Task 로그아웃_형식이맞는토큰만_해시로()
    {
        var (token, hash) = SessionToken.Create();

        await Service.LogoutAsync("bad", null);
        await Service.LogoutAsync(token, "Edge");

        var call = Assert.Single(_sp.Calls);
        Assert.Equal(hash, call.Parameters["P_SESSION_HASH"]);
    }

    // ---- 2단계 인증 ----

    private static readonly DateTimeOffset Now = new(2026, 10, 21, 0, 0, 0, TimeSpan.Zero);

    private AuthUser MfaUser(byte[]? enrolledSecret = null, long? lastStep = null, string type = "PARTNER", string adminYn = "N")
    {
        var user = User();
        user.UserTypeCd = type;
        user.AdminYn = adminYn;
        user.MfaSecretEnc = enrolledSecret is null ? null : _mfa.Protect(enrolledSecret);
        user.MfaLastStep = lastStep;
        return user;
    }

    [Theory]
    [InlineData("PARTNER", "N", "Y", "N", true)]
    [InlineData("PARTNER", "N", "N", "Y", false)]
    [InlineData("EMP", "Y", "N", "Y", true)]
    [InlineData("EMP", "Y", "N", "N", false)]
    [InlineData("EMP", "N", "Y", "Y", false)]
    public async Task 대상이면_비밀번호가맞아도_세션없이_MFA요구(string type, string adminYn, string partnerMfa, string adminMfa, bool required)
    {
        _config.Set(ConfigKeys.AuthPartnerMfa, partnerMfa).Set(ConfigKeys.AuthAdminMfa, adminMfa);
        Given(MfaUser(type: type, adminYn: adminYn));

        var result = await Service.LoginAsync(new LoginRequest("hong", Pwd, null));

        Assert.Equal(required, result.MfaRequired);
        Assert.Equal(!required, result.Succeeded);
        Assert.Equal(required ? 0 : 1, _sp.Calls.Count(c => c.SpName == AuthSp.LoginSuccess));
        if (required)
        {
            Assert.Null(result.SessionToken);
            Assert.False(result.MfaEnrolled);
            Assert.Equal("hong", result.UserId);
        }
    }

    [Fact]
    public async Task 등록한계정은_MfaEnrolled()
    {
        _config.Set(ConfigKeys.AuthPartnerMfa, "Y");
        Given(MfaUser(Totp.NewSecret()));

        var result = await Service.LoginAsync(new LoginRequest("hong", Pwd, null));

        Assert.True(result.MfaRequired);
        Assert.True(result.MfaEnrolled);
    }

    [Fact]
    public async Task 비밀번호가틀리면_MFA로가지않는다()
    {
        _config.Set(ConfigKeys.AuthPartnerMfa, "Y");
        Given(MfaUser());

        var result = await Service.LoginAsync(new LoginRequest("hong", "wrong", null));

        Assert.False(result.MfaRequired);
        Assert.Equal(MessageKeys.LoginFailed, result.MessageKey);
    }

    [Fact]
    public async Task 처음등록_코드가맞으면_비밀키를암호화저장하고_세션()
    {
        _time.SetUtcNow(Now);
        Given(MfaUser());
        var secret = Totp.NewSecret();

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("hong", secret), Totp.Code(secret, Totp.StepOf(Now)), "Edge"));

        Assert.True(result.Succeeded);
        var save = _sp.LastCall(AuthSp.MfaSave);
        Assert.Equal(secret, _mfa.Unprotect((byte[])save.Parameters["P_MFA_SECRET_ENC"]!));
        Assert.Equal(Totp.StepOf(Now), save.Parameters["P_MFA_STEP"]);
        var login = _sp.LastCall(AuthSp.LoginSuccess);
        Assert.Equal(AuthMethods.FormMfa, login.Parameters["P_AUTH_METHOD_CD"]);
        Assert.Null(login.Parameters["P_MFA_STEP"]); // 등록 SP가 이미 단계를 적었다
    }

    [Fact]
    public async Task 등록한계정_저장된키로확인하고_단계를세션SP로()
    {
        _time.SetUtcNow(Now);
        var secret = Totp.NewSecret();
        Given(MfaUser(secret, lastStep: Totp.StepOf(Now) - 5));

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("hong", null), Totp.Code(secret, Totp.StepOf(Now)), null));

        Assert.True(result.Succeeded);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.MfaSave);
        Assert.Equal(Totp.StepOf(Now), _sp.LastCall(AuthSp.LoginSuccess).Parameters["P_MFA_STEP"]);
    }

    [Fact]
    public async Task 대기표의새키로는_등록한계정을통과할수없다()
    {
        _time.SetUtcNow(Now);
        Given(MfaUser(Totp.NewSecret()));
        var other = Totp.NewSecret();

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("hong", other), Totp.Code(other, Totp.StepOf(Now)), null));

        Assert.Equal(AuthMessageKeys.MfaInvalid, result.MessageKey);
    }

    [Fact]
    public async Task 이미쓴코드는_재사용거부()
    {
        _time.SetUtcNow(Now);
        var secret = Totp.NewSecret();
        Given(MfaUser(secret, lastStep: Totp.StepOf(Now)));

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("hong", null), Totp.Code(secret, Totp.StepOf(Now)), null));

        Assert.Equal(AuthMessageKeys.MfaInvalid, result.MessageKey);
        Assert.Equal(LoginResultCodes.FailMfa, LoggedResult());
    }

    [Fact]
    public async Task 틀린코드_실패로세고_잠기면잠김안내()
    {
        _time.SetUtcNow(Now);
        Given(MfaUser(Totp.NewSecret()));
        _sp.Returns(AuthSp.LoginFail, new LoginFailResult { LockYn = "Y" });

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("hong", null), "000000", null));

        Assert.False(result.Succeeded);
        Assert.Equal(AuthMessageKeys.Locked, result.MessageKey);
        Assert.Equal(LoginResultCodes.FailMfa, LoggedResult());
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.LoginSuccess);
    }

    [Fact]
    public async Task 코드입력사이에_잠긴계정은_거부()
    {
        _time.SetUtcNow(Now);
        var secret = Totp.NewSecret();
        var user = MfaUser(secret);
        user.AccountStat = "LOCKED";
        Given(user);

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("hong", null), Totp.Code(secret, Totp.StepOf(Now)), null));

        Assert.Equal(AuthMessageKeys.Locked, result.MessageKey);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.LoginSuccess);
    }

    [Fact]
    public async Task 다른창에서먼저등록했으면_만료로_다시로그인()
    {
        _time.SetUtcNow(Now);
        Given(MfaUser());
        _sp.Throws(AuthSp.MfaSave, new BizException(MessageKeys.Concurrency));
        var secret = Totp.NewSecret();

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("hong", secret), Totp.Code(secret, Totp.StepOf(Now)), null));

        Assert.Equal(AuthMessageKeys.MfaExpired, result.MessageKey);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.LoginSuccess);
    }

    [Fact]
    public async Task 같은코드가동시에들어오면_SP가막고_코드오류()
    {
        _time.SetUtcNow(Now);
        var secret = Totp.NewSecret();
        Given(MfaUser(secret));
        _sp.Throws(AuthSp.LoginSuccess, new BizException(AuthMessageKeys.MfaInvalid, AuthSp.MfaReplayError, new InvalidOperationException()));

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("hong", null), Totp.Code(secret, Totp.StepOf(Now)), null));

        Assert.Equal(AuthMessageKeys.MfaInvalid, result.MessageKey);
        Assert.Equal(LoginResultCodes.FailMfa, LoggedResult());
    }

    [Fact]
    public async Task 저장된비밀키를풀수없으면_만료로_예외없이()
    {
        var user = MfaUser();
        user.MfaSecretEnc = new DataProtectionMfaSecretProtector(new EphemeralDataProtectionProvider()).Protect(Totp.NewSecret());
        Given(user);

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(new MfaTicket("hong", null), "123456", null));

        Assert.Equal(AuthMessageKeys.MfaExpired, result.MessageKey);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.LoginSuccess);
    }

    private async Task<MfaTicket> LoginTicketAsync(string? userAgent = "Edge") =>
        new("hong", null, (await Service.LoginAsync(new LoginRequest("hong", Pwd, userAgent))).MfaStamp);

    [Fact]
    public async Task 대기표는_받은브라우저에서_로그인이끝나기전까지만_쓸수있다()
    {
        _time.SetUtcNow(Now);
        _config.Set(ConfigKeys.AuthPartnerMfa, "Y");
        var secret = Totp.NewSecret();
        var user = MfaUser(secret);
        Given(user);
        var code = Totp.Code(secret, Totp.StepOf(Now));
        var ticket = await LoginTicketAsync();
        Assert.False(string.IsNullOrEmpty(ticket.Stamp));

        Assert.Equal(AuthMessageKeys.MfaExpired, (await Service.VerifyMfaAsync(new MfaVerifyRequest(ticket, code, "Chrome"))).MessageKey);
        _user.ClientIp = "10.9.9.9";
        Assert.Equal(AuthMessageKeys.MfaExpired, (await Service.VerifyMfaAsync(new MfaVerifyRequest(ticket, code, "Edge"))).MessageKey);
        _user.ClientIp = "10.1.2.3";
        Assert.True((await Service.VerifyMfaAsync(new MfaVerifyRequest(ticket, code, "Edge"))).Succeeded);

        user.LastLoginDt = Now.UtcDateTime; // 로그인이 끝나면 SP가 적는 값
        Assert.Equal(AuthMessageKeys.MfaExpired, (await Service.VerifyMfaAsync(new MfaVerifyRequest(ticket, code, "Edge"))).MessageKey);
        Assert.Equal(AuthMessageKeys.MfaExpired, (await Service.SendMfaEmailAsync(ticket, "Edge")).MessageKey);
    }

    [Theory]
    [InlineData("Y", "Y", "Y", true)]
    [InlineData("Y", "N", "Y", false)] // 메일을 보내지 않는 서버
    [InlineData("N", "Y", "Y", false)] // 설정 끔
    [InlineData("Y", "Y", "N", false)] // 이메일 없음
    public async Task 인증앱첫등록은_메일을쓰는서버에서_이메일확인을거친다(string enrollEmail, string mail, string hasEmail, bool required)
    {
        _time.SetUtcNow(Now);
        var user = MfaUser();
        user.HasEmail = hasEmail;
        _config.Set(ConfigKeys.AuthPartnerMfa, "Y").Set(ConfigKeys.AuthPartnerEmailOtp, "N").Set(ConfigKeys.AuthMfaEnrollEmail, enrollEmail).Set(ConfigKeys.MailEnabled, mail);
        Given(user);
        var secret = Totp.NewSecret();
        var ticket = new MfaTicket("hong", secret);
        var code = Totp.Code(secret, Totp.StepOf(Now));

        Assert.Equal(new MfaEmailOptions(CanLogin: false, required), await Service.GetMfaEmailOptionsAsync(ticket));
        Assert.Equal(!required, (await Service.VerifyMfaAsync(new MfaVerifyRequest(ticket, code, null))).Succeeded);
        Assert.True((await Service.VerifyMfaAsync(new MfaVerifyRequest(ticket with { EmailVerified = true }, code, null))).Succeeded);
    }

    [Fact]
    public async Task 등록전이메일확인_로그인은안되고_등록으로만이어진다()
    {
        var user = MfaUser();
        user.HasEmail = "Y";
        _config.Set(ConfigKeys.AuthPartnerMfa, "Y").Set(ConfigKeys.AuthPartnerEmailOtp, "N").Set(ConfigKeys.MailEnabled, "Y");
        Given(user);
        _sp.Returns(AuthSp.OtpVerify, new OtpVerified { MatchYn = "Y" });

        var login = await Service.VerifyMfaAsync(new MfaVerifyRequest(Ticket, "123456", null, Email: true));
        var enroll = await Service.VerifyMfaAsync(new MfaVerifyRequest(Ticket, "123456", null, Email: true, Enroll: true));

        Assert.False(login.Succeeded);
        Assert.False(login.EnrollConfirmed);
        Assert.False(enroll.Succeeded);
        Assert.True(enroll.EnrollConfirmed);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.LoginSuccess);
    }

    private static readonly byte[] EmailEnc = [1, 2, 3];

    private AuthUser OtpUser(string hasEmail = "Y", string type = "PARTNER", string adminYn = "N")
    {
        var user = MfaUser(type: type, adminYn: adminYn);
        user.HasEmail = hasEmail;
        _config.Set(ConfigKeys.AuthPartnerMfa, "Y").Set(ConfigKeys.AuthPartnerEmailOtp, "Y");
        return user;
    }

    private static MfaTicket Ticket => new("hong", null);

    [Theory]
    [InlineData("PARTNER", "N", "Y", "Y", "N", "Y", true)]
    [InlineData("PARTNER", "N", "Y", "N", "N", "Y", false)] // 협력사 이메일 인증번호를 끔
    [InlineData("PARTNER", "N", "N", "Y", "N", "Y", false)] // 협력사 2단계 인증 자체를 끔
    [InlineData("PARTNER", "N", "Y", "Y", "N", "N", false)] // 이메일 없음
    [InlineData("EMP", "Y", "N", "N", "Y", "Y", false)] // 관리자 2단계 인증을 끔
    public async Task 이메일인증번호허용_대상과설정과이메일이모두맞을때만(string type, string adminYn, string partnerMfa, string partnerOtp, string adminOtp, string hasEmail, bool expected)
    {
        _config.Set(ConfigKeys.AuthPartnerMfa, partnerMfa).Set(ConfigKeys.AuthPartnerEmailOtp, partnerOtp)
               .Set(ConfigKeys.AuthAdminMfa, "N").Set(ConfigKeys.AuthAdminEmailOtp, adminOtp);
        var user = MfaUser(type: type, adminYn: adminYn);
        user.HasEmail = hasEmail;
        Given(user);

        Assert.Equal(expected, await Service.CanUseEmailOtpAsync("hong"));
    }

    [Fact]
    public async Task 관리자는_관리자설정이_켜졌을때만_이메일인증번호()
    {
        var user = MfaUser(type: "EMP", adminYn: "Y");
        user.HasEmail = "Y";
        Given(user);
        _config.Set(ConfigKeys.AuthAdminMfa, "Y").Set(ConfigKeys.AuthAdminEmailOtp, "N");
        Assert.False(await Service.CanUseEmailOtpAsync("hong"));

        _config.Set(ConfigKeys.AuthAdminEmailOtp, "Y");
        Assert.True(await Service.CanUseEmailOtpAsync("hong"));
    }

    [Fact]
    public async Task 이메일발송_6자리번호를메일로_DB에는해시만()
    {
        Given(OtpUser());
        _sp.Returns(AuthSp.OtpIssue, new OtpIssued { EmailEnc = EmailEnc, LangCd = "en" });

        var result = await Service.SendMfaEmailAsync(Ticket);

        Assert.True(result.Sent);
        Assert.Equal(AuthMessageKeys.OtpSent, result.MessageKey);
        var (to, lang, code) = Assert.Single(_mailer.Sent);
        Assert.Equal(EmailEnc, to);
        Assert.Equal("en", lang);
        Assert.True(EmailOtp.IsWellFormed(code));
        var hash = (byte[])_sp.LastCall(AuthSp.OtpIssue).Parameters["P_CODE_HASH"]!;
        Assert.Equal(EmailOtp.Hash("hong", code), hash);
        Assert.DoesNotContain(code, string.Join(',', _sp.LastCall(AuthSp.OtpIssue).Parameters.Values.Select(v => v?.ToString())), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AuthSp.OtpTooSoonError, AuthMessageKeys.OtpTooSoon)]
    [InlineData(AuthSp.OtpLimitError, AuthMessageKeys.OtpLimit)]
    public async Task 이메일발송_간격과시간당한도는_메일없이_사유(int sqlError, string expectedKey)
    {
        Given(OtpUser());
        _sp.Throws(AuthSp.OtpIssue, new BizException(expectedKey, sqlError, new InvalidOperationException()));

        var result = await Service.SendMfaEmailAsync(Ticket);

        Assert.False(result.Sent);
        Assert.Equal(expectedKey, result.MessageKey);
        Assert.Empty(_mailer.Sent);
    }

    [Fact]
    public async Task 이메일발송_메일서버오류는_실패사유로()
    {
        Given(OtpUser());
        _sp.Returns(AuthSp.OtpIssue, new OtpIssued { EmailEnc = EmailEnc });
        _mailer.Fail = true;

        var result = await Service.SendMfaEmailAsync(Ticket);

        Assert.False(result.Sent);
        Assert.Equal(AuthMessageKeys.OtpMailFailed, result.MessageKey);
    }

    [Fact]
    public async Task 이메일발송_허용되지않은계정은_DB도메일도건드리지않는다()
    {
        Given(OtpUser(hasEmail: "N"));

        var result = await Service.SendMfaEmailAsync(Ticket);

        Assert.False(result.Sent);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.OtpIssue);
        Assert.Empty(_mailer.Sent);
    }

    [Fact]
    public async Task 이메일번호가맞으면_인증앱등록없이_세션()
    {
        Given(OtpUser());
        _sp.Returns(AuthSp.OtpVerify, new OtpVerified { MatchYn = "Y" });

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(Ticket, "123456", "Edge", Email: true));

        Assert.True(result.Succeeded);
        Assert.Equal(EmailOtp.Hash("hong", "123456"), (byte[])_sp.LastCall(AuthSp.OtpVerify).Parameters["P_CODE_HASH"]!);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.MfaSave);
        var login = _sp.LastCall(AuthSp.LoginSuccess);
        Assert.Equal(AuthMethods.FormMfa, login.Parameters["P_AUTH_METHOD_CD"]);
        Assert.Null(login.Parameters["P_MFA_STEP"]);
    }

    [Theory]
    [InlineData("N", "123456")]
    [InlineData("Y", "12345")] // 자릿수 오류는 DB를 거치지 않고 틀린 것으로
    [InlineData("Y", "12345a")]
    public async Task 이메일번호가틀리면_로그인실패로세고_세션없음(string match, string code)
    {
        Given(OtpUser());
        _sp.Returns(AuthSp.OtpVerify, new OtpVerified { MatchYn = match });

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(Ticket, code, null, Email: true));

        Assert.False(result.Succeeded);
        Assert.Equal(AuthMessageKeys.OtpInvalid, result.MessageKey);
        Assert.Equal(LoginResultCodes.FailMfa, LoggedResult());
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.LoginSuccess);
    }

    [Fact]
    public async Task 이메일번호가틀려서_잠기면_잠김메시지()
    {
        Given(OtpUser());
        _sp.Returns(AuthSp.OtpVerify, new OtpVerified { MatchYn = "N" }).Returns(AuthSp.LoginFail, new LoginFailResult { LockYn = "Y" });

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(Ticket, "000000", null, Email: true));

        Assert.Equal(AuthMessageKeys.Locked, result.MessageKey);
    }

    [Fact]
    public async Task 이메일번호가허용되지않으면_번호가맞아도_받지않는다()
    {
        Given(OtpUser());
        _config.Set(ConfigKeys.AuthPartnerEmailOtp, "N");
        _sp.Returns(AuthSp.OtpVerify, new OtpVerified { MatchYn = "Y" });

        var result = await Service.VerifyMfaAsync(new MfaVerifyRequest(Ticket, "123456", null, Email: true));

        Assert.False(result.Succeeded);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.OtpVerify);
    }

    [Fact]
    public void 번호는_6자리숫자_해시는사용자마다다르다()
    {
        for (var i = 0; i < 50; i++)
        {
            Assert.True(EmailOtp.IsWellFormed(EmailOtp.NewCode()));
        }

        Assert.NotEqual(EmailOtp.Hash("a", "123456"), EmailOtp.Hash("b", "123456"));
        Assert.Equal(32, EmailOtp.Hash("a", "123456").Length);
    }

    [Theory]
    [InlineData("PARTNER", true, true)]
    [InlineData("EMP", true, false)]
    [InlineData("EMP", false, true)]
    [InlineData("PARTNER", false, true)]
    public async Task 협력사화면은_협력사계정만_본사화면은_모두(string type, bool partnerPage, bool allowed)
    {
        _config.Set(ConfigKeys.AuthPartnerMfa, "N").Set(ConfigKeys.AuthAdminMfa, "N");
        var user = User();
        user.UserTypeCd = type;
        Given(user);

        var result = await Service.LoginAsync(new LoginRequest("hong", Pwd, null, partnerPage));

        Assert.Equal(allowed, result.Succeeded);
        if (!allowed)
        {
            Assert.Equal(MessageKeys.LoginFailed, result.MessageKey);
            Assert.Equal(LoginResultCodes.FailPassword, LoggedResult());
            Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.LoginSuccess);
        }
    }

    [Theory]
    [InlineData("sysadmin", "sysadmin", true)]
    [InlineData("SYSADMIN", "sysadmin, ops.admin", true)]
    [InlineData("ops.admin", "sysadmin, ops.admin", true)]
    [InlineData("batch", "sysadmin", false)]
    [InlineData("sysadmin", "", false)]
    public async Task 시스템유형계정은_허용목록의ID만_로그인(string userId, string allowed, bool expected)
    {
        // 2026-12 보안 점검 #7
        var user = User();
        user.UserId = userId;
        user.UserTypeCd = "SYSTEM";
        Given(user);
        _config.Set(ConfigKeys.AuthSystemLoginIds, allowed).Set(ConfigKeys.AuthAdminMfa, "N");

        var result = await Service.LoginAsync(new LoginRequest(userId, Pwd, "UA"));

        Assert.Equal(expected, result.Succeeded);
        if (!expected)
        {
            Assert.Equal(AuthMessageKeys.Expired, result.MessageKey);
            Assert.Equal(LoginResultCodes.FailExpired, LoggedResult());
        }
    }

    [Theory]
    [InlineData("N", true)]
    [InlineData("Y", false)]
    public async Task 점검모드에는_관리자역할만_로그인(string adminYn, bool blocked)
    {
        // 2026-12 보안 점검 #12
        var user = User();
        user.AdminYn = adminYn;
        Given(user);
        _config.Set(ConfigKeys.SysMaintenanceMode, "Y").Set(ConfigKeys.AuthAdminMfa, "N");

        var result = await Service.LoginAsync(new LoginRequest("hong", Pwd, "UA"));

        Assert.Equal(!blocked, result.Succeeded);
        if (blocked)
        {
            Assert.Equal(AuthMessageKeys.Maintenance, result.MessageKey);
            Assert.Equal(LoginResultCodes.Maintenance, LoggedResult());
        }
    }

    [Theory]
    [InlineData(LoginResultCodes.PasswordChanged, AuthMessageKeys.SessionPasswordChanged)]
    [InlineData(LoginResultCodes.MfaRequired, AuthMessageKeys.SessionMfaRequired)]
    [InlineData(LoginResultCodes.Maintenance, AuthMessageKeys.Maintenance)]
    [InlineData(LoginResultCodes.Hijack, AuthMessageKeys.SessionHijack)]
    public void 세션종료사유별_안내메시지(string endReason, string messageKey) =>
        Assert.Equal(messageKey, new SessionCheckResult(null, endReason).EndMessageKey);
}
