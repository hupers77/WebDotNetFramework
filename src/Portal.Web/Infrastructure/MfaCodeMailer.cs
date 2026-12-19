using System.Net.Mail;
using Portal.Core.Config;
using Portal.Core.Keys;
using Portal.Core.Security;
using Portal.Infrastructure.Html;
using Portal.Infrastructure.Localization;
using Portal.Infrastructure.Messaging;
using Portal.Infrastructure.Ui;
using Portal.Security.Mfa;

namespace Portal.Web.Infrastructure;

/// <summary>
/// 2단계 인증 이메일 인증번호 발송. 번호를 메일 대기열(<c>TB_MSG_QUEUE</c>)에 남기지 않으려고 로그인 도중 바로 보낸다.
/// 제목·본문은 받는 사람 언어의 리소스 <c>MAIL.OTP_SUBJECT</c>({0} = 사이트명)·<c>MAIL.OTP_BODY</c>({0} = 번호)를 쓴다.
/// 디자인 프로필에 메일 레이아웃이 있으면 대기열 메일과 같은 머리말·꼬리말로 감싼다.
/// 메일 발송을 끈 환경(<c>MAIL.ENABLED = N</c>)에서는 보내지 않고 예외를 던져 화면에 실패로 보인다.
/// </summary>
internal sealed class MfaCodeMailer(IMailTransport transport, IPersonalDataProtector personalData, IPortalConfig config, LangResources langs, UiProfile profile) : IMfaCodeMailer
{
    /// <inheritdoc />
    public async Task SendAsync(byte[] toEmailEnc, string langCd, string code, CancellationToken cancellationToken = default)
    {
        if (!config.GetBool(ConfigKeys.MailEnabled))
        {
            throw new InvalidOperationException("메일 발송이 꺼져 있습니다 (MAIL.ENABLED).");
        }

        var to = personalData.Unprotect(toEmailEnc);
        if (!MailAddress.TryCreate(to, out _))
        {
            throw new FormatException("받는 주소가 올바르지 않습니다.");
        }

        var siteName = langs.Get(langCd, ConfigKeys.SiteName, []);
        if (siteName == ConfigKeys.SiteName)
        {
            siteName = config.GetString(ConfigKeys.SiteName) ?? "";
        }

        // 사이트명은 제목과 레이아웃(치환할 때 HTML 인코딩)에만 들어간다. 본문에는 숫자로만 된 번호만 넣는다
        var layoutValues = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["SITE_NM"] = siteName,
            ["LINK"] = config.GetString(ConfigKeys.SiteBaseUrl) is { } baseUrl ? baseUrl.TrimEnd('/') + "/" : "",
        };
        // 문구는 다국어 관리 화면에서 고칠 수 있으므로 메일 HTML 화이트리스트로 거르고(2026-12 보안 점검 #3),
        // 제목은 제어 문자(CR/LF 등)를 지워 메일 헤더 주입을 막는다
        var body = profile.WrapMailBody(HtmlSanitizer.SanitizeMail(langs.Get(langCd, "MAIL.OTP_BODY", [code])), layoutValues);
        await transport.SendAsync(
            new MailMessageData(to, OneLine(langs.Get(langCd, "MAIL.OTP_SUBJECT", [siteName])), body),
            cancellationToken);
    }

    /// <summary>제목을 한 줄로: 제어 문자는 공백으로 바꾸고 앞뒤 공백을 지운다. 200자를 넘으면 자른다.</summary>
    internal static string OneLine(string subject)
    {
        var line = new string(subject.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return line.Length > 200 ? line[..200] : line;
    }
}
