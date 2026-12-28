using Microsoft.AspNetCore.DataProtection;

namespace Portal.Security.Mfa;

/// <summary>TOTP 비밀키 암호화 (<c>TB_USER.MFA_SECRET_ENC</c>). 설정 비밀값·개인정보와 다른 용도 키를 쓴다.</summary>
public interface IMfaSecretProtector
{
    /// <summary>비밀키를 DB에 저장할 바이트로 암호화한다.</summary>
    byte[] Protect(byte[] secret);

    /// <summary>저장된 값을 비밀키로 되돌린다. 키가 바뀌었거나 값이 손상되면 예외.</summary>
    byte[] Unprotect(byte[] protectedSecret);
}

/// <inheritdoc />
internal sealed class DataProtectionMfaSecretProtector(IDataProtectionProvider provider) : IMfaSecretProtector
{
    /// <summary>용도 문자열. 바꾸면 등록한 인증 앱을 모두 다시 등록해야 한다.</summary>
    internal const string Purpose = "Portal.Mfa.Secret.v1";

    private readonly IDataProtector _protector = provider.CreateProtector(Purpose);

    /// <inheritdoc />
    public byte[] Protect(byte[] secret) => _protector.Protect(secret);

    /// <inheritdoc />
    public byte[] Unprotect(byte[] protectedSecret) => _protector.Unprotect(protectedSecret);
}

/// <summary>
/// 2단계 인증 대기표: 비밀번호(또는 SSO)로 본인을 확인한 뒤 코드를 받을 때까지 브라우저 쿠키에 두는 값.
/// 처음 등록하는 계정은 확인 전까지 새 비밀키를 DB에 저장하지 않고 이 안에(암호화해) 둔다.
/// </summary>
/// <param name="UserId">비밀번호를 확인한 사용자.</param>
/// <param name="PendingSecret">등록 중인 새 비밀키. 이미 등록한 계정이면 null.</param>
/// <param name="Stamp">비밀번호를 확인한 때의 계정·브라우저 표시(<see cref="MfaStamp"/>). 그 뒤 로그인이 끝났거나 다른 브라우저면 달라져 대기표가 무효가 된다.</param>
/// <param name="EmailVerified">인증 앱 등록 전 이메일 본인 확인을 마쳤는지.</param>
/// <param name="Method">본인을 확인한 방식 (<see cref="Authentication.AuthMethods"/>의 FORM/AD/SSO). 2단계 인증 뒤 세션의 로그인 방식이 된다.</param>
public sealed record MfaTicket(string UserId, byte[]? PendingSecret, string? Stamp = null, bool EmailVerified = false, string Method = Authentication.AuthMethods.Form);

/// <summary>
/// 대기표를 한 번만, 받은 브라우저에서만 쓰게 하는 표시 (fw-v1.19.0). 마지막 로그인 시각·비밀번호·인증 앱 등록 상태와
/// 브라우저(<c>SESSION.BIND_UA</c>)·IP(<c>SESSION.BIND_IP</c>)를 해시한다. 로그인이 끝나면 마지막 로그인 시각이 바뀌므로 같은 대기표를 다시 쓸 수 없다.
/// </summary>
internal static class MfaStamp
{
    public static string Create(DateTime? lastLoginDt, DateTime? pwdChgDt, byte[]? pwdHash, byte[]? mfaSecretEnc, string? userAgent, string? clientIp)
    {
        var text = string.Join('\n',
            lastLoginDt?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
            pwdChgDt?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
            pwdHash is null ? "" : Convert.ToHexString(pwdHash),
            mfaSecretEnc is null ? "" : Convert.ToHexString(mfaSecretEnc),
            clientIp, userAgent);
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }
}

/// <summary>대기표 암호화 (만료 시각 포함). 만료되었거나 바뀐 값은 null로 돌려준다.</summary>
public sealed class MfaTicketProtector(IDataProtectionProvider provider)
{
    /// <summary>대기표 유효 시간: 이 안에 코드를 입력하지 않으면 비밀번호부터 다시 입력한다.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    internal const string Purpose = "Portal.Mfa.Ticket.v3";

    private readonly ITimeLimitedDataProtector _protector = provider.CreateProtector(Purpose).ToTimeLimitedDataProtector();

    /// <summary>쿠키에 담을 문자열. 표시(<see cref="MfaTicket.Stamp"/>)가 없는 대기표는 내보내지 않는다.</summary>
    public string Protect(MfaTicket ticket)
    {
        ArgumentException.ThrowIfNullOrEmpty(ticket.Stamp);
        var secret = ticket.PendingSecret is null ? "" : Convert.ToBase64String(ticket.PendingSecret);
        return _protector.Protect($"{ticket.UserId}\n{secret}\n{ticket.Stamp}\n{(ticket.EmailVerified ? "Y" : "N")}\n{ticket.Method}", Lifetime);
    }

    /// <summary>쿠키 값을 대기표로 되돌린다. 없거나, 만료되었거나, 위조되었으면 null.</summary>
    public MfaTicket? Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        try
        {
            var parts = _protector.Unprotect(value).Split('\n');
            return parts is [{ Length: > 0 } userId, var secret, { Length: > 0 } stamp, var verified, { Length: > 0 } method]
                ? new MfaTicket(userId, secret.Length == 0 ? null : Convert.FromBase64String(secret), stamp, verified == "Y", method)
                : null;
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException)
        {
            return null;
        }
    }
}
