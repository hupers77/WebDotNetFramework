using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;

namespace Portal.Framework.Web.Security;

/// <summary>
/// 앞단 프록시·부하 분산기 뒤에서 실제 클라이언트 IP를 쓰기 위한 설정 (<c>Portal:ForwardedHeaders</c>, 2026-12 보안 점검 #18, #19).
/// <para>
/// <c>KnownProxies</c>(IP 목록)나 <c>KnownNetworks</c>(CIDR 목록)를 하나라도 적으면, 그 주소에서 온 요청만
/// <c>X-Forwarded-For</c>·<c>X-Forwarded-Proto</c>를 믿고 <c>Connection.RemoteIpAddress</c>를 바꾼다.
/// 그러면 협력사 허용 IP, API 클라이언트 허용 IP, 로그인·토큰 횟수 제한, 접근 기록이 모두 실제 클라이언트 IP를 본다.
/// 비워 두면(기본) 헤더를 무시하고 TCP 연결 주소를 그대로 쓴다. 프록시 없이 직접 받는 서버는 비워 둔다.
/// </para>
/// </summary>
public static class ForwardedHeadersSetup
{
    /// <summary>설정 위치.</summary>
    public const string SectionName = "Portal:ForwardedHeaders";

    /// <summary>
    /// 설정을 읽어 옵션을 만든다. 믿을 프록시가 하나도 없으면 null(미들웨어를 붙이지 않음).
    /// 주소를 해석할 수 없으면 기동을 멈춘다(잘못된 설정으로 모든 IP 제한이 풀리거나 막히는 것을 막기 위해).
    /// </summary>
    public static ForwardedHeadersOptions? Build(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var proxies = Values(section.GetSection("KnownProxies"));
        var networks = Values(section.GetSection("KnownNetworks"));
        if (proxies.Count == 0 && networks.Count == 0)
        {
            return null;
        }

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            // 믿는 프록시 한 단계만 벗긴다. 클라이언트가 직접 넣은 X-Forwarded-For 앞쪽 값은 쓰지 않는다
            ForwardLimit = 1,
        };

        // 기본값(루프백)도 지우고 설정한 주소만 믿는다
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var p in proxies)
        {
            if (!IPAddress.TryParse(p, out var ip))
            {
                throw new InvalidOperationException($"{SectionName}:KnownProxies 값 '{p}'은(는) IP 주소가 아닙니다.");
            }

            options.KnownProxies.Add(ip);
        }

        foreach (var n in networks)
        {
            if (!System.Net.IPNetwork.TryParse(n, out var network))
            {
                throw new InvalidOperationException($"{SectionName}:KnownNetworks 값 '{n}'은(는) CIDR(예: 10.0.0.0/24)이 아닙니다.");
            }

            options.KnownIPNetworks.Add(network);
        }

        return options;
    }

    private static List<string> Values(IConfigurationSection section)
    {
        var list = new List<string>();
        foreach (var child in section.GetChildren())
        {
            if (child.Value is { } v && v.Trim() is { Length: > 0 } t)
            {
                list.Add(t);
            }
        }

        // "10.0.0.1,10.0.0.2"처럼 한 줄로 적은 값(환경 변수)도 받는다
        if (section.Value is { Length: > 0 } single)
        {
            list.AddRange(single.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        return list;
    }
}
