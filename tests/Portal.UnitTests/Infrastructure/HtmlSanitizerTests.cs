using Portal.Infrastructure.Html;

namespace Portal.UnitTests.Infrastructure;

/// <summary>처리 시간을 재는 테스트가 다른 테스트와 CPU를 나눠 쓰지 않도록 병렬 실행에서 뺀다.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimingSensitiveTests
{
    public const string Name = "TimingSensitive";
}

[Collection(TimingSensitiveTests.Name)]
public sealed class HtmlSanitizerTests
{
    [Theory]
    [InlineData("<p>안녕</p>", "<p>안녕</p>")]
    [InlineData("<b>굵게</b> <i>기울임</i>", "<b>굵게</b> <i>기울임</i>")]
    [InlineData("줄<br>바꿈", "줄<br />바꿈")]
    [InlineData("<ul><li>하나</li><li>둘</li></ul>", "<ul><li>하나</li><li>둘</li></ul>")]
    [InlineData("<table><tr><td colspan=\"2\">값</td></tr></table>", "<table><tr><td colspan=\"2\">값</td></tr></table>")]
    public void 허용태그는_그대로(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.Sanitize(input));

    [Theory]
    [InlineData("<script>alert(1)</script>본문", "본문")]
    [InlineData("<SCRIPT SRC=//evil/x.js></SCRIPT>본문", "본문")]
    [InlineData("<style>body{display:none}</style>본문", "본문")]
    [InlineData("<iframe src=\"https://evil\"></iframe>본문", "본문")]
    [InlineData("<svg onload=alert(1)><circle/></svg>본문", "본문")]
    [InlineData("<script>alert(1)", "")]
    public void 위험한태그는_내용까지_지운다(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.Sanitize(input));

    [Theory]
    [InlineData("<p onclick=\"alert(1)\">글</p>", "<p>글</p>")]
    [InlineData("<p style=\"background:url(javascript:alert(1))\">글</p>", "<p>글</p>")]
    [InlineData("<img src=x onerror=alert(1)>글", "글")]
    [InlineData("<b onmouseover=alert(1)>글</b>", "<b>글</b>")]
    [InlineData("<div class=\"x\" id=\"y\">글</div>", "<div>글</div>")]
    public void 허용하지않은_속성과_태그는_지운다(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.Sanitize(input));

    [Theory]
    [InlineData("<a href=\"javascript:alert(1)\">링크</a>")]
    [InlineData("<a href=\"JaVaScRiPt:alert(1)\">링크</a>")]
    [InlineData("<a href=\"java\tscript:alert(1)\">링크</a>")]
    [InlineData("<a href=\"&#106;avascript:alert(1)\">링크</a>")]
    [InlineData("<a href=\"vbscript:msgbox(1)\">링크</a>")]
    [InlineData("<a href=\"//evil.example/x\">링크</a>")]
    public void 위험한링크는_주소를_뺀다(string input) =>
        Assert.Equal("<a>링크</a>", HtmlSanitizer.Sanitize(input));

    [Theory]
    [InlineData("https://example.com/a?b=1&c=2", "https://example.com/a?b=1&amp;c=2")]
    [InlineData("mailto:a@example.com", "mailto:a@example.com")]
    [InlineData("/Board/Notice/View/3", "/Board/Notice/View/3")]
    public void 허용한링크는_새창과_rel을_붙인다(string href, string expectedHref) =>
        Assert.Equal($"<a href=\"{expectedHref}\" rel=\"noopener noreferrer\" target=\"_blank\">글</a>", HtmlSanitizer.Sanitize($"<a href=\"{href}\">글</a>"));

    [Fact]
    public void 닫히지않은_태그는_닫는다() =>
        Assert.Equal("<p><b>굵게</b></p>", HtmlSanitizer.Sanitize("<p><b>굵게"));

    [Fact]
    public void 짝이없는_닫는태그는_버린다() =>
        Assert.Equal("글", HtmlSanitizer.Sanitize("</b>글</div>"));

    [Fact]
    public void 서로엇갈린_태그는_바깥을_닫으면서_안쪽도_닫는다() =>
        Assert.Equal("<b><i>글</i></b>글", HtmlSanitizer.Sanitize("<b><i>글</b>글</i>"));

    [Theory]
    [InlineData("1 < 2", "1 &lt; 2")]
    [InlineData("a > b", "a &gt; b")]
    [InlineData("A & B", "A &amp; B")]
    [InlineData("&lt;script&gt;", "&lt;script&gt;")]
    [InlineData("&nbsp;&#65;", "&nbsp;&#65;")]
    [InlineData("<<script>alert(1)</script>", "&lt;")]
    public void 글자의_특수문자는_인코딩한다(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.Sanitize(input));

    [Fact]
    public void 주석과_제어문자는_버린다() =>
        Assert.Equal("글", HtmlSanitizer.Sanitize("<!-- 숨김 -->글\0\u0001"));

    [Fact]
    public void 속성_따옴표를_닫고_이벤트를_끼우는_시도는_통하지않는다()
    {
        var result = HtmlSanitizer.Sanitize("<a href=\"https://a.example\" onclick=\"x\" \"onfocus=alert(1)\">글</a>");

        Assert.DoesNotContain("onclick", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onfocus", result, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("<a href=\"https://a.example\" rel=\"noopener noreferrer\" target=\"_blank\">글</a>", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void 빈값은_빈문자열(string? input) => Assert.Equal("", HtmlSanitizer.Sanitize(input));

    [Fact]
    public void 평문으로_바꾸면_태그가_빠지고_엔티티가_풀린다() =>
        Assert.Equal("제목 본문 A & B", HtmlSanitizer.ToPlainText("<h1>제목</h1><p>본문 <b>A &amp; B</b></p><script>x</script>"));

    [Theory]
    [InlineData("<span class=\"fs-lg fc-red\">글</span>", "<span class=\"fs-lg fc-red\">글</span>")]
    [InlineData("<p class=\"ta-center\">글</p>", "<p class=\"ta-center\">글</p>")]
    [InlineData("<span class=\"fs-lg evil fs-lg\">글</span>", "<span class=\"fs-lg\">글</span>")]
    [InlineData("<span class=\"evil\">글</span>", "<span>글</span>")]
    [InlineData("<span class=\"fs-lg\" style=\"color:red\">글</span>", "<span class=\"fs-lg\">글</span>")]
    public void 서식클래스는_정해진_이름만_남긴다(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.Sanitize(input));

    [Theory]
    [InlineData("<img src=\"/File/Image/12\" alt=\"사진\">", "<img src=\"/File/Image/12\" alt=\"사진\" />")]
    [InlineData("<img class=\"img-md\" src=\"/portal/File/Image/7\">", "<img class=\"img-md\" src=\"/portal/File/Image/7\" alt=\"\" />")]
    [InlineData("<img src=\"/File/Image/3\" onerror=\"alert(1)\" alt=\"&quot; onload=&quot;x\">", "<img src=\"/File/Image/3\" alt=\"&quot; onload=&quot;x\" />")]
    public void 첨부사진_주소의_img는_남긴다(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.Sanitize(input));

    [Theory]
    [InlineData("<img src=\"https://evil.example/x.png\">글")]
    [InlineData("<img src=\"//evil.example/File/Image/1\">글")]
    [InlineData("<img src=\"data:image/png;base64,AAAA\">글")]
    [InlineData("<img src=\"/File/Download?id=1\">글")]
    [InlineData("<img src=\"/File/Image/1?x=javascript:1\">글")]
    [InlineData("<img>글")]
    public void 그밖의_img는_태그를_지운다(string input) =>
        Assert.Equal("글", HtmlSanitizer.Sanitize(input));

    [Theory]
    [InlineData("<a")]
    [InlineData("<a \"<a '")]
    [InlineData("<script></script>")]
    [InlineData("<a title=\"x")]
    public void 닫히지않은_태그가_많아도_길이에_비례한_시간에_끝난다(string unit)
    {
        // 글 내용 한도(20만 자)를 채우는 입력. 예전 정규식은 '<a' 반복 8만 자에 수십 초가 걸렸다(서비스 거부).
        var input = string.Concat(Enumerable.Repeat(unit, 200_000 / unit.Length));
        var (output, elapsed) = FastestOf3(input);

        Assert.True(elapsed < TimeSpan.FromSeconds(2), $"{elapsed.TotalMilliseconds:0}ms");
        Assert.DoesNotContain("<a", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<a title=\"x<b\" href=\"/x\">글</a>", "&lt;a title=&quot;x&lt;b&quot; href=&quot;/x&quot;&gt;글")]
    [InlineData("<a href=\"data:text/html,<script>alert(1)</script>\">링크</a>", "&lt;a href=&quot;data:text/html,&quot;&gt;링크")]
    [InlineData("<a href=\"/x\" title='1 > 0'>글</a>", "<a href=\"/x\" rel=\"noopener noreferrer\" target=\"_blank\">글</a>")]
    [InlineData("<script >x</script >본문", "본문")]
    [InlineData("<script>x</scriptx><b>남은 글</b>", "")]
    public void 따옴표안에_꺾쇠가_있으면_태그로_보지않고_글자로_남긴다(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.Sanitize(input));

    [Fact]
    public void 짝없는_닫는태그가_많아도_길이에_비례한_시간에_끝난다()
    {
        // 2026-12 보안 점검 #2: 여는 태그 m개 + 열려 있지 않은 닫는 태그 m개. 예전에는 닫는 태그마다 스택 전체를 훑어 m² 시간이 걸렸다.
        var input = string.Concat(Enumerable.Repeat("<div>", 300_000)) + string.Concat(Enumerable.Repeat("</p>", 300_000));
        var (output, elapsed) = FastestOf3(input);

        Assert.True(elapsed < TimeSpan.FromSeconds(2), $"{elapsed.TotalMilliseconds:0}ms");
        Assert.DoesNotContain("</p>", output, StringComparison.Ordinal);
    }

    [Fact]
    public void 중첩한도를_넘는_여는태그는_지우고_글자는_남긴다()
    {
        var depth = HtmlSanitizer.MaxDepth + 20;
        var input = string.Concat(Enumerable.Repeat("<b>", depth)) + "글" + string.Concat(Enumerable.Repeat("</b>", depth));

        var output = HtmlSanitizer.Sanitize(input);

        Assert.Equal(HtmlSanitizer.MaxDepth, CountOf(output, "<b>"));
        Assert.Equal(HtmlSanitizer.MaxDepth, CountOf(output, "</b>"));
        Assert.Contains("글", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<b><i>글</b>뒤</i>", "<b><i>글</i></b>뒤")]
    [InlineData("<div><p>a<div>b</p>c</div>", "<div><p>a<div>b</div></p>c</div>")]
    [InlineData("<p>a</b>b</p>", "<p>ab</p>")]
    public void 엇갈린_닫는태그는_열린순서대로_닫는다(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.Sanitize(input));

    private static int CountOf(string text, string value)
    {
        var count = 0;
        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    [Theory]
    [InlineData("<p style=\"font-size:24px;letter-spacing:4px\"><strong>{0}</strong></p>", "<p style=\"font-size:24px;letter-spacing:4px\"><strong>{0}</strong></p>")]
    [InlineData("<p><a href=\"{{LINK}}\">{{LINK}}</a></p>", "<p><a href=\"{{LINK}}\" rel=\"noopener noreferrer\" target=\"_blank\">{{LINK}}</a></p>")]
    [InlineData("<p style=\"color:red;background:url(https://x/y)\">a</p>", "<p style=\"color:red\">a</p>")]
    [InlineData("<p style=\"width:expression(alert(1))\">a</p>", "<p>a</p>")]
    [InlineData("<p style=\"color:red&quot;;x:y\">a</p>", "<p>a</p>")]
    public void 메일본문은_정해진_style과_치환자리_주소를_허용한다(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.SanitizeMail(input));

    [Theory]
    [InlineData("<img src=x onerror&#61;alert(1)>글")]
    [InlineData("<a href=\"javascript&#58;alert(1)\">글</a>")]
    [InlineData("<a href=\"&#106;avascript:alert(1)\">글</a>")]
    [InlineData("<img src=x\nonerror=alert(1)>글")]
    [InlineData("<a href=\"jav\tascript:alert(1)\">글</a>")]
    [InlineData("<a href=\"{{LINK}}x\">글</a>")]
    [InlineData("&lt;script&gt;alert(1)&lt;/script&gt;글")]
    public void 메일본문_엔티티_줄바꿈_탭으로_감춘_스크립트도_남지않는다(string input)
    {
        // 2026-12 보안 점검 #4·#6: 금지어 목록을 우회하던 입력
        var output = HtmlSanitizer.SanitizeMail(input);

        Assert.DoesNotContain("onerror", output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href", output, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("글", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<p style=\"color:red\">a</p>", "<p>a</p>")]
    [InlineData("<a href=\"{{LINK}}\">a</a>", "<a>a</a>")]
    public void 일반_게시글은_style과_치환자리_주소를_허용하지않는다(string input, string expected) =>
        Assert.Equal(expected, HtmlSanitizer.Sanitize(input));

    /// <summary>3번 돌려 가장 빠른 시간. 선형이면 수백 ms, 예전 m² 처리는 몇 분이 걸려 부하가 있어도 구분된다.</summary>
    private static (string Output, TimeSpan Elapsed) FastestOf3(string input)
    {
        var output = "";
        var best = TimeSpan.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            output = HtmlSanitizer.Sanitize(input);
            watch.Stop();
            if (watch.Elapsed < best)
            {
                best = watch.Elapsed;
            }
        }

        return (output, best);
    }
}
