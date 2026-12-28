using System.Globalization;
using Portal.Core.Config;

namespace Portal.Testing;

/// <summary>
/// <see cref="IPortalConfig"/> 대역. 기본값은 초기 데이터(<c>db/seed/FW/05_CONFIG.sql</c>)와 같게 두고, 테스트에서 필요한 키만 바꾼다.
/// </summary>
public sealed class FakePortalConfig : IPortalConfig
{
    private readonly Dictionary<string, string?> _values = new(StringComparer.Ordinal)
    {
        ["PWD.MIN_LEN_3TYPES"] = "8",
        ["PWD.MIN_LEN_2TYPES"] = "10",
        ["PWD.HISTORY_COUNT"] = "3",
        ["PWD.EXPIRE_DAYS"] = "90",
        ["PWD.LOCK_COUNT"] = "5",
        ["PWD.LOCK_MINUTES"] = "30",
        ["SESSION.IDLE_MINUTES"] = "30",
        ["SESSION.CONCURRENT_POLICY"] = "KICK_OLD",
        ["UI.TAB_MODE"] = "Y",
        ["UI.MAX_TABS"] = "10",
        ["FILE.MAX_SIZE_MB"] = "20",
        ["FILE.MAX_COUNT"] = "10",
        ["FILE.VERIFY_HASH"] = "Y",
        ["FILE.RECORD_VIEW_STRICT"] = "N",
        ["FILE.ZIP_INSPECT"] = "Y",
        ["FILE.ZIP_MAX_ENTRIES"] = "10000",
        ["FILE.ZIP_MAX_UNCOMPRESSED_MB"] = "1024",
        ["AUTH.PARTNER_MFA"] = "Y",
        ["AUTH.ADMIN_MFA"] = "Y",
        ["AUTH.AD_MFA"] = "Y",
        ["AUTH.SSO_MFA"] = "Y",
        ["AUTH.FORM_LOGIN"] = "ALL",
        ["AUTH.PARTNER_LOGIN"] = "Y",
        ["PARTNER.JOIN_ENABLED"] = "Y",
        ["AUTH.MFA_ENROLL_EMAIL"] = "Y",
        ["SESSION.BIND_UA"] = "Y",
        ["SESSION.BIND_IP"] = "Y",
        ["AUTH.SYSTEM_LOGIN_IDS"] = "sysadmin",
        ["SYS.MAINTENANCE_MODE"] = "N",
        ["MAIL.ENABLED"] = "N",
        ["MAIL.ALLOW_USER_FROM"] = "N",
        ["MAIL.SMTP_PORT"] = "587",
        ["MAIL.SMTP_SSL"] = "Y",
        ["NOTIFY.POLL_SECONDS"] = "60",
        ["NOTIFY.KEEP_DAYS"] = "90",
    };

    private readonly Dictionary<string, string?> _protected = new(StringComparer.Ordinal);

    /// <summary>값을 바꾼다.</summary>
    public FakePortalConfig Set(string key, string? value)
    {
        _values[key] = value;
        _protected.Remove(key);
        return this;
    }

    /// <summary>암호화 저장된 비밀값(보호된 문자열)을 넣는다. 실제 설정처럼 <see cref="GetString"/>으로는 읽을 수 없다.</summary>
    public FakePortalConfig SetProtected(string key, string? protectedValue)
    {
        _protected[key] = protectedValue;
        _values.Remove(key);
        return this;
    }

    public string? GetString(string key) =>
        _protected.ContainsKey(key) ? throw new ConfigValueException(key, "암호화된 값은 비밀값 전용 API로 읽어야 합니다") : _values.GetValueOrDefault(key);

    public string? GetProtected(string key) =>
        _values.ContainsKey(key) ? throw new ConfigValueException(key, "암호화되지 않은 값입니다") : _protected.GetValueOrDefault(key) is { Length: > 0 } v ? v : null;

    public int GetInt(string key) =>
        int.TryParse(GetString(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : throw new ConfigValueException(key, "정수 값이 없습니다");

    public bool GetBool(string key) => GetString(key) switch
    {
        "Y" => true,
        "N" => false,
        _ => throw new ConfigValueException(key, "Y/N 값이 없습니다"),
    };
}
