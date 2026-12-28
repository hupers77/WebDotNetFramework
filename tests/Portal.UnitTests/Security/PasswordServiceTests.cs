using Portal.Core.Errors;
using Portal.Security.Authentication;
using Portal.Security.Passwords;
using Portal.Testing;

namespace Portal.UnitTests.Security;

public sealed class PasswordServiceTests
{
    private readonly FakeSpExecutor _sp = new();
    private readonly FakePasswordHasher _hasher = new();
    private readonly FakePortalConfig _config = new();

    private PasswordService Service => new(_sp, _hasher, new PasswordPolicy(_config), _config, new FakeCurrentUser { UserId = "hong" });

    public PasswordServiceTests() =>
        _sp.Returns(AuthSp.PasswordHistory, new[]
        {
            Row(0, "Current!2026"),
            Row(2, "Older!2026a"),
            Row(1, "Oldest!2026"),
        });

    private static PasswordHistoryRow Row(int seq, string pwd)
    {
        var h = FakePasswordHasher.Make(pwd);
        return new PasswordHistoryRow { SeqNo = seq, PwdHash = h.Hash, PwdSalt = h.Salt };
    }

    [Fact]
    public async Task 정상변경_새해시저장()
    {
        await Service.ChangeAsync("Current!2026", "Brand#New2026");

        var call = _sp.LastCall(AuthSp.PasswordChange);
        Assert.Equal(FakePasswordHasher.Make("Brand#New2026").Hash, call.Parameters["P_PWD_HASH"]);
    }

    [Fact]
    public async Task 현재비밀번호불일치()
    {
        var ex = await Assert.ThrowsAsync<BizException>(() => Service.ChangeAsync("wrong", "Brand#New2026"));

        Assert.Equal(PasswordMessageKeys.CurrentMismatch, ex.MessageKey);
        var fail = _sp.LastCall(AuthSp.LoginFail); // 로그인 실패와 같은 횟수로 센다
        Assert.Equal("hong", fail.Parameters["P_LOGIN_USER_ID"]);
        Assert.Equal(LoginResultCodes.FailPassword, fail.Parameters["P_LOGIN_RESULT_CD"]);
    }

    [Fact]
    public async Task 비밀번호없는계정은_안내만하고_실패로_세지않는다()
    {
        _sp.Returns(AuthSp.PasswordHistory, new[] { Row(1, "Oldest!2026") });

        var ex = await Assert.ThrowsAsync<BizException>(() => Service.ChangeAsync("wrong", "Brand#New2026"));

        Assert.Equal(PasswordMessageKeys.NotSet, ex.MessageKey);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.LoginFail);
    }

    [Fact]
    public async Task 현재비밀번호를_틀려_잠기면_잠김안내()
    {
        _sp.Returns(AuthSp.LoginFail, new LoginFailResult { LockYn = "Y" });

        var ex = await Assert.ThrowsAsync<BizException>(() => Service.ChangeAsync("wrong", "Brand#New2026"));

        Assert.Equal(AuthMessageKeys.Locked, ex.MessageKey);
    }

    [Fact]
    public async Task 규칙위반_첫위반을인자와함께()
    {
        var ex = await Assert.ThrowsAsync<BizException>(() => Service.ChangeAsync("Current!2026", "short1"));

        Assert.Equal(PasswordMessageKeys.Weak, ex.MessageKey);
        Assert.Equal([8, 10], ex.Args);
    }

    [Theory]
    [InlineData("Current!2026")]
    [InlineData("Oldest!2026")]
    public async Task 현재와최근비밀번호_재사용금지(string reused)
    {
        var ex = await Assert.ThrowsAsync<BizException>(() => Service.ChangeAsync("Current!2026", reused));

        Assert.Equal(PasswordMessageKeys.Reused, ex.MessageKey);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == AuthSp.PasswordChange);
    }

    [Fact]
    public async Task 로그인전_권한없음()
    {
        var service = new PasswordService(_sp, _hasher, new PasswordPolicy(_config), _config, FakeCurrentUser.Anonymous());

        await Assert.ThrowsAsync<BizException>(() => service.ChangeAsync("a", "b"));
    }

    [Fact]
    public async Task 지금세션토큰은_해시로넘겨_남기고_없으면_모든세션을끊는다()
    {
        // 2026-12 보안 점검 #8: SP가 이 해시만 남기고 같은 사용자의 다른 세션을 끊는다
        var token = SessionToken.Create().Token;

        await Service.ChangeAsync("Current!2026", "Brand#New2026", token);
        var kept = _sp.LastCall(AuthSp.PasswordChange).Parameters["P_KEEP_SESSION_HASH"];
        await Service.ChangeAsync("Current!2026", "Brand#New2027");
        var none = _sp.LastCall(AuthSp.PasswordChange).Parameters["P_KEEP_SESSION_HASH"];

        Assert.Equal(SessionToken.Hash(token), kept);
        Assert.Null(none);
    }
}
