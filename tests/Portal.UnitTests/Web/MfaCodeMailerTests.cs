using Portal.Web.Infrastructure;

namespace Portal.UnitTests.Web;

public sealed class MfaCodeMailerTests
{
    [Theory]
    [InlineData("[포털] 인증 번호", "[포털] 인증 번호")]
    [InlineData("[포털] 인증 번호\r\nBcc: admin@example.com", "[포털] 인증 번호  Bcc: admin@example.com")]
    [InlineData(" \t제목\n", "제목")]
    public void 제목은_제어문자를_지워_한줄로_만든다(string subject, string expected)
    {
        // 2026-12 보안 점검: 다국어 문구 MAIL.OTP_SUBJECT에 줄바꿈을 넣어 메일 헤더를 더하지 못하게
        var line = MfaCodeMailer.OneLine(subject);

        Assert.Equal(expected, line);
        Assert.DoesNotContain('\n', line);
        Assert.DoesNotContain('\r', line);
    }

    [Fact]
    public void 제목은_200자까지() =>
        Assert.Equal(200, MfaCodeMailer.OneLine(new string('가', 300)).Length);
}
