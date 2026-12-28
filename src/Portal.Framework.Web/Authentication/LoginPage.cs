using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Portal.Core.Config;
using Portal.Core.Context;
using Portal.Core.Keys;
using Portal.Infrastructure.Localization;
using Portal.Security.Authentication;

namespace Portal.Framework.Web.Authentication;

/// <summary>
/// 로그인 화면에 버튼을 더하는 확장 지점 (Entra ID 등 SSO). 업무 저장소가 구현해 <c>AddScoped&lt;ILoginMethodProvider, …&gt;()</c>로 등록한다.
/// 등록한 순서대로 ID/PW 입력칸 위에 나온다. 등록하지 않거나 모두 꺼져 있으면 화면은 예전과 같다.
/// </summary>
public interface ILoginMethodProvider
{
    /// <summary>지금 쓸 수 있는지. false면 버튼을 숨긴다.</summary>
    bool Enabled { get; }

    /// <summary>버튼 문구의 다국어 키.</summary>
    string LabelKey { get; }

    /// <summary>누르면 GET으로 여는 같은 사이트 경로 (예: <c>/Gat/Entra/Start</c>). <c>returnUrl</c>은 프레임워크가 붙인다. 다른 사이트 주소면 버튼을 숨기고 오류 로그를 남긴다.</summary>
    string StartUrl { get; }
}

/// <summary>로그인 화면에 보일 SSO 버튼.</summary>
/// <param name="LabelKey">문구의 다국어 키.</param>
/// <param name="Url">returnUrl까지 붙인 주소.</param>
public sealed record LoginMethodButton(string LabelKey, string Url);

/// <summary>로그인 화면에 무엇을 보일지 정한다: SSO 버튼, ID/PW 제한(<c>AUTH.FORM_LOGIN</c>), 협력사 로그인·가입 신청 사용 여부, 주소로 받은 사유.</summary>
public sealed partial class LoginPage(
    IEnumerable<ILoginMethodProvider> providers, AuthService auth, IPortalConfig config, LangResources langs, ICurrentUser currentUser, ILogger<LoginPage> logger)
{
    /// <summary>업무 저장소가 등록해 쓰는 사유 키의 머리글.</summary>
    public const string BusinessReasonPrefix = "SSO.";

    // 주소창으로 넘어온 reason은 이 키만 보여 준다 (임의 문구 주입 방지)
    private static readonly string[] ReasonKeys =
        [AuthMessageKeys.SessionExpired, AuthMessageKeys.SessionKicked, AuthMessageKeys.Expired, MessageKeys.LoginRequired, AuthMessageKeys.MfaExpired,
         AuthMessageKeys.SessionPasswordChanged, AuthMessageKeys.SessionMfaRequired, AuthMessageKeys.Maintenance,
         AuthMessageKeys.SessionHijack, AuthMessageKeys.Locked, AuthMessageKeys.IpDenied, AuthMessageKeys.ConcurrentDenied];

    /// <summary>협력사 전용 로그인 화면을 쓰는지 (<c>AUTH.PARTNER_LOGIN</c>). ID/PW를 시스템 계정으로 제한하면 들어올 수 있는 협력사가 없으므로 함께 닫는다.</summary>
    public bool PartnerLoginEnabled => config.GetString(ConfigKeys.AuthPartnerLogin) != "N" && !auth.IsFormLoginRestricted;

    /// <summary>협력사 가입 신청을 받는지 (<c>PARTNER.JOIN_ENABLED</c>).</summary>
    public bool JoinEnabled => config.GetString(ConfigKeys.PartnerJoinEnabled) != "N";

    /// <summary>ID/PW 입력칸을 접어 둘지. SSO 버튼이 하나도 없으면 비상용 계정이 들어올 수 있게 펼친다.</summary>
    public bool CollapseForm(IReadOnlyCollection<LoginMethodButton> buttons) => auth.IsFormLoginRestricted && buttons.Count > 0;

    /// <summary>켜진 SSO 버튼 목록.</summary>
    public IReadOnlyList<LoginMethodButton> Buttons(string? returnUrl)
    {
        var buttons = new List<LoginMethodButton>();
        foreach (var provider in providers.Where(p => p.Enabled))
        {
            if (!RedirectHttpResult.IsLocalUrl(provider.StartUrl))
            {
                LogNotLocal(logger, provider.GetType().Name);
                continue;
            }

            buttons.Add(new(provider.LabelKey, QueryHelpers.AddQueryString(provider.StartUrl, "returnUrl", LoginCompletion.SafeReturnUrl(returnUrl))));
        }

        return buttons;
    }

    /// <summary>주소로 받은 사유 중 보여 줘도 되는 것만 돌려준다: 프레임워크가 정한 키, 또는 다국어에 등록된 <c>SSO.</c> 키.</summary>
    public string? AllowedReason(string? reason) =>
        reason is not null
        && (ReasonKeys.Contains(reason) || (reason.StartsWith(BusinessReasonPrefix, StringComparison.Ordinal) && langs.Contains(currentUser.LangCd, reason)))
            ? reason
            : null;

    [LoggerMessage(Level = LogLevel.Error, Message = "로그인 버튼을 숨겼습니다. StartUrl이 같은 사이트 경로가 아닙니다: {Provider}")]
    private static partial void LogNotLocal(ILogger logger, string provider);
}
