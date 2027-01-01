using Portal.Framework.Web.Layout;
using Portal.Testing;

namespace Portal.UnitTests.Web;

/// <summary>상단 바의 사이트·사용자 표시 글자 (<c>SITE.MARK_TEXT</c>, <c>UI.AVATAR_TEXT</c>).</summary>
public sealed class DisplayMarkTests
{
    [Theory]
    [InlineData(null, "정보광장", "정")]
    [InlineData("  ", "정보광장", "정")]
    [InlineData("IV", "정보광장", "IV")]
    [InlineData(" 포털 ", "정보광장", "포털")]
    [InlineData("정보광장", "정보광장", "정보광")]
    [InlineData("🏢", "정보광장", "🏢")]
    [InlineData(null, "", "P")]
    public void 사이트표시(string? setting, string siteName, string expected) =>
        Assert.Equal(expected, DisplayMark.Site(new FakePortalConfig().Set("SITE.MARK_TEXT", setting), siteName));

    [Theory]
    [InlineData(null, "홍길동", "홍")]
    [InlineData("WRONG", "홍길동", "홍")]
    [InlineData("FIRST1", "홍길동", "홍")]
    [InlineData("FIRST2", "홍길동", "홍길")]
    [InlineData("LAST2", "홍길동", "길동")]
    [InlineData("LAST2", "이산", "이산")]
    [InlineData("LAST2", "김", "김")]
    [InlineData("LAST2", "홍길동(협력사)", "길동")]
    [InlineData("LAST2", "(주)협력", "협력")]
    [InlineData("LAST2", "John Smith", "JS")]
    [InlineData("FIRST2", "sysadmin", "sy")]
    [InlineData("LAST2", "", "?")]
    [InlineData("FIRST1", "", "?")]
    public void 사용자표시(string? setting, string userName, string expected) =>
        Assert.Equal(expected, DisplayMark.User(new FakePortalConfig().Set("UI.AVATAR_TEXT", setting), userName));

    [Theory]
    [InlineData("정", "")]
    [InlineData("🏢", "")]
    [InlineData("IV", "mark-2")]
    [InlineData("포털A", "mark-3")]
    public void 글자수별_크기클래스(string text, string expected) => Assert.Equal(expected, DisplayMark.SizeClass(text));
}
