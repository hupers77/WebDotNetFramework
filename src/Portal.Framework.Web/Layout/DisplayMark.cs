using System.Globalization;
using Portal.Core.Config;
using Portal.Core.Keys;

namespace Portal.Framework.Web.Layout;

/// <summary>상단 바의 글자 표시: 로고가 없을 때의 사이트 표시 글자(<c>SITE.MARK_TEXT</c>)와 사용자 이름 표시(<c>UI.AVATAR_TEXT</c>).</summary>
public static class DisplayMark
{
    /// <summary>이름 앞 한 글자 (기본값).</summary>
    public const string First1 = "FIRST1";

    /// <summary>이름 앞 두 글자.</summary>
    public const string First2 = "FIRST2";

    /// <summary>이름 뒤 두 글자 (예: 홍길동 → 길동).</summary>
    public const string Last2 = "LAST2";

    /// <summary>사이트 표시 글자 최대 글자 수. 사각형 안에 들어가는 길이다.</summary>
    public const int SiteMaxLength = 3;

    /// <summary>사이트 표시 글자. 설정이 비었으면 사이트명 첫 글자, 세 글자를 넘으면 앞 세 글자만 쓴다.</summary>
    public static string Site(IPortalConfig config, string siteName)
    {
        var text = config.GetString(ConfigKeys.SiteMarkText)?.Trim();
        return string.IsNullOrEmpty(text) ? Take(siteName.Trim(), 1, "P") : Take(text, SiteMaxLength, "P");
    }

    /// <summary>
    /// 사용자 표시 글자. 이름 뒤 괄호(소속 등)는 빼고 센다. 두 글자 방식에서 <c>John Smith</c>처럼 띄어 쓴 영문 이름은 머리글자(JS)로 쓴다.
    /// 설정이 비었거나 모르는 값이면 앞 한 글자.
    /// </summary>
    public static string User(IPortalConfig config, string userName)
    {
        var name = userName.Split('(', 2)[0].Trim();
        if (name.Length == 0)
        {
            name = userName.Trim();
        }

        var mode = config.GetString(ConfigKeys.UiAvatarText);
        if (mode is not (First2 or Last2))
        {
            return Take(name, 1, "?");
        }

        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length > 1 && char.IsAsciiLetter(words[0][0]) && char.IsAsciiLetter(words[^1][0]))
        {
            return string.Concat(words[0][..1], words[^1][..1]).ToUpperInvariant();
        }

        if (mode == First2)
        {
            return Take(name, 2, "?");
        }

        var info = new StringInfo(name);
        return info.LengthInTextElements <= 2 ? Take(name, 2, "?") : info.SubstringByTextElements(info.LengthInTextElements - 2);
    }

    /// <summary>글자 수에 맞는 CSS 클래스 (두 글자 이상이면 글자를 줄인다). 한 글자면 빈 값.</summary>
    public static string SizeClass(string text) => new StringInfo(text).LengthInTextElements switch
    {
        <= 1 => "",
        2 => "mark-2",
        _ => "mark-3",
    };

    // 이모지·조합 글자를 반으로 자르지 않게 화면 글자 단위로 센다
    private static string Take(string text, int count, string empty)
    {
        var info = new StringInfo(text);
        return info.LengthInTextElements == 0 ? empty : info.SubstringByTextElements(0, Math.Min(count, info.LengthInTextElements));
    }
}
