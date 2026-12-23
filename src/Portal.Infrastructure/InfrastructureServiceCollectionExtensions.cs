using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Portal.Core.Config;
using Portal.Core.Localization;
using Portal.Data;
using Portal.Infrastructure.Caching;
using Portal.Infrastructure.Config;
using Portal.Infrastructure.Ldap;
using Portal.Infrastructure.Files;
using Portal.Infrastructure.Localization;
using Portal.Infrastructure.Messaging;
using Portal.Infrastructure.Pdf;
using Portal.Infrastructure.Ui;

namespace Portal.Infrastructure;

/// <summary>Portal.Infrastructure 서비스 등록.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>설정·다국어 캐시, 캐시 버전 감시, 첨부 저장소, HTML→PDF 변환, 메일 발송(대기열 발송기는 <c>ISecretProtector</c>·<c>IPersonalDataProtector</c>가 필요하다)을 등록한다. <c>ICurrentUser</c>는 호스트가 등록한다.</summary>
    public static IServiceCollection AddPortalInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CacheOptions>().Bind(configuration.GetSection(CacheOptions.SectionName));
        services.AddSingleton<PortalConfig>();
        services.AddSingleton<IPortalConfig>(sp => sp.GetRequiredService<PortalConfig>());
        services.AddSingleton<ICacheVersionListener>(sp => sp.GetRequiredService<PortalConfig>());
        services.AddSingleton<LangResources>();
        services.AddSingleton<ICacheVersionListener>(sp => sp.GetRequiredService<LangResources>());
        services.AddScoped<IPortalLocalizer, PortalLocalizer>();
        services.AddHostedService<CacheVersionMonitor>();
        services.AddOptions<FileStorageOptions>().Bind(configuration.GetSection(FileStorageOptions.SectionName));
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddScoped<FileService>();
        services.AddSingleton<ILdapSearcher, LdapSearcher>();
        services.AddSingleton<ILdapDirectory, LdapDirectory>();
        services.AddSingleton<IMailTransport, SmtpMailTransport>();
        services.AddScoped<MailQueueSender>();
        services.AddScoped<NotificationService>();
        services.AddOptions<PdfOptions>().Bind(configuration.GetSection(PdfOptions.SectionName));
        services.AddSingleton<IPdfConverter, BrowserPdfConverter>();

        // 디자인 프로필(Portal:Ui): 설치할 때 정하고 기동할 때 한 번 읽는다. 웹 호스트는 UsePortalWeb에서 바로 읽어 잘못된 프로필이면 기동을 멈춘다.
        services.AddOptions<UiProfileOptions>().Bind(configuration.GetSection(UiProfileOptions.SectionName));
        services.AddSingleton(sp => UiProfileLoader.Load(sp.GetRequiredService<IOptions<UiProfileOptions>>().Value, AppContext.BaseDirectory));
        return services;
    }

    /// <summary>
    /// 업무 기록 첨부의 기록 단위 권한 SP를 묶음 프로그램에 잇는다 (<see cref="IFileGroupAccessPolicy"/>).
    /// SP는 <c>@P_FILE_GROUP_ID</c>, <c>@P_MANAGER_YN</c>을 받아 <c>VIEW_YN</c>(Y/N) 한 행을 돌려준다. 0행이거나 오류면 볼 수 없다.
    /// </summary>
    /// <param name="services">서비스 모음.</param>
    /// <param name="programId">묶음 프로그램 (<c>USP_FILE_GROUP_CONFIRM_EXEC</c>에 넘기는 값).</param>
    /// <param name="spName">업무 SP 이름 (예: <c>GAT.USP_CARRY_REQ_FILE_ACCESS_GET</c>).</param>
    public static IServiceCollection AddFileGroupAccessSp(this IServiceCollection services, string programId, string spName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(programId);
        ArgumentException.ThrowIfNullOrWhiteSpace(spName);
        return services.AddScoped<IFileGroupAccessPolicy>(sp => new SpFileGroupAccessPolicy(sp.GetRequiredService<ISpExecutor>(), programId, spName));
    }
}
