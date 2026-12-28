using Portal.Core.Config;
using Portal.Core.Context;
using Portal.Core.Errors;
using Portal.Core.Keys;
using Portal.Data;
using Portal.Security.Passwords;

namespace Portal.Security.Authentication;

/// <summary>본인 비밀번호 변경 (프로그램 <c>MY_PWD_CHG</c>). 현재 비밀번호 확인, 규칙, 재사용 금지를 모두 통과해야 저장한다.
/// 현재 비밀번호를 틀리면 로그인 실패로 세고 <c>PWD.LOCK_COUNT</c>에 이르면 계정을 잠근다.</summary>
public sealed class PasswordService(
    ISpExecutor sp,
    IPasswordHasher hasher,
    PasswordPolicy policy,
    IPortalConfig config,
    ICurrentUser currentUser)
{
    /// <summary>비밀번호를 바꾼다. 이 사용자의 열린 세션은 모두 끊는다(지금 화면도 다시 로그인).</summary>
    /// <exception cref="BizException">현재 비밀번호 불일치, 규칙 위반(첫 번째 위반), 재사용.</exception>
    public Task ChangeAsync(string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
        ChangeAsync(currentPassword, newPassword, null, cancellationToken);

    /// <summary>
    /// 비밀번호를 바꾼다. 같은 사용자의 다른 세션은 끊고 <paramref name="keepSessionToken"/>(지금 화면의 세션 쿠키 값)만 남긴다.
    /// </summary>
    /// <exception cref="BizException">현재 비밀번호 불일치, 비밀번호가 없는 계정, 규칙 위반(첫 번째 위반), 재사용.</exception>
    public async Task ChangeAsync(string currentPassword, string newPassword, string? keepSessionToken, CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId ?? throw new BizException(MessageKeys.Forbidden);
        var history = await sp.QueryAsync<PasswordHistoryRow>(AuthSp.PasswordHistory, null, cancellationToken);

        var current = history.FirstOrDefault(h => h.SeqNo == 0);
        if (current is null)
        {
            // SSO·AD 전용 계정은 바꿀 비밀번호가 없다. 틀린 것이 아니므로 실패 횟수에 넣지 않는다
            throw new BizException(PasswordMessageKeys.NotSet);
        }

        if (!hasher.Verify(currentPassword, current.PwdHash, current.PwdSalt))
        {
            // 열려 있는 화면에서 현재 비밀번호를 계속 넣어 보지 못하게 로그인 실패와 같은 횟수로 센다. 잠기면 다음 요청에서 세션도 끝난다
            var failed = await sp.QuerySingleAsync<LoginFailResult>(
                AuthSp.LoginFail,
                new { P_LOGIN_USER_ID = userId, P_LOGIN_RESULT_CD = LoginResultCodes.FailPassword, P_AUTH_METHOD_CD = AuthMethods.Form, P_USER_AGENT = (string?)null },
                cancellationToken);
            throw new BizException(failed is { LockYn: "Y" } ? AuthMessageKeys.Locked : PasswordMessageKeys.CurrentMismatch);
        }

        var violations = policy.Validate(newPassword, userId);
        if (violations.Count > 0)
        {
            var violation = violations[0];
            throw new BizException(violation.MessageKey, [.. violation.Args]);
        }

        if (history.Any(h => hasher.Verify(newPassword, h.PwdHash, h.PwdSalt)))
        {
            throw new BizException(PasswordMessageKeys.Reused, config.GetInt(ConfigKeys.PwdHistoryCount));
        }

        var hash = hasher.Hash(newPassword);
        await sp.ExecuteAsync(
            AuthSp.PasswordChange,
            new
            {
                P_PWD_HASH = hash.Hash,
                P_PWD_SALT = hash.Salt,
                P_KEEP_SESSION_HASH = SessionToken.IsWellFormed(keepSessionToken) ? SessionToken.Hash(keepSessionToken!) : null,
            },
            cancellationToken);
    }
}
