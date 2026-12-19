using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Portal.Framework.Web.Security;

namespace Portal.UnitTests.Web;

public sealed class ForwardedHeadersSetupTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

    private static async Task<HttpContext> Run(ForwardedHeadersOptions options, string peer, string? forwardedFor)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        if (forwardedFor is not null)
        {
            context.Request.Headers["X-Forwarded-For"] = forwardedFor;
            context.Request.Headers["X-Forwarded-Proto"] = "https";
        }

        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options));
        await middleware.Invoke(context);
        return context;
    }

    [Fact]
    public void 설정이_없으면_붙이지_않는다()
    {
        Assert.Null(ForwardedHeadersSetup.Build(Config()));
        Assert.Null(ForwardedHeadersSetup.Build(Config(("Portal:ForwardedHeaders:KnownProxies:0", " "))));
    }

    [Fact]
    public async Task 믿는_프록시에서_온_요청만_실제_클라이언트_IP로_바꾼다()
    {
        var options = ForwardedHeadersSetup.Build(Config(("Portal:ForwardedHeaders:KnownProxies:0", "10.0.0.5")))!;

        var viaProxy = await Run(options, "10.0.0.5", "203.0.113.7");
        Assert.Equal(IPAddress.Parse("203.0.113.7"), viaProxy.Connection.RemoteIpAddress);
        Assert.Equal("https", viaProxy.Request.Scheme);

        // 프록시를 거치지 않고 헤더를 직접 넣은 요청은 무시 (허용 IP 우회 방지)
        var direct = await Run(options, "198.51.100.9", "203.0.113.7");
        Assert.Equal(IPAddress.Parse("198.51.100.9"), direct.Connection.RemoteIpAddress);
    }

    [Fact]
    public async Task 기본으로_믿던_루프백도_설정하지_않으면_믿지_않는다()
    {
        var options = ForwardedHeadersSetup.Build(Config(("Portal:ForwardedHeaders:KnownNetworks:0", "10.1.0.0/16")))!;

        var loopback = await Run(options, "127.0.0.1", "203.0.113.7");
        Assert.Equal(IPAddress.Loopback, loopback.Connection.RemoteIpAddress);

        var inNetwork = await Run(options, "10.1.2.3", "203.0.113.7");
        Assert.Equal(IPAddress.Parse("203.0.113.7"), inNetwork.Connection.RemoteIpAddress);
    }

    [Fact]
    public async Task 클라이언트가_앞에_끼운_값은_쓰지_않고_프록시가_붙인_마지막_값만_쓴다()
    {
        var options = ForwardedHeadersSetup.Build(Config(("Portal:ForwardedHeaders:KnownProxies", "10.0.0.5, 10.0.0.6")))!;

        var context = await Run(options, "10.0.0.6", "1.2.3.4, 203.0.113.7");

        Assert.Equal(IPAddress.Parse("203.0.113.7"), context.Connection.RemoteIpAddress);
    }

    [Theory]
    [InlineData("Portal:ForwardedHeaders:KnownProxies:0", "proxy.local")]
    [InlineData("Portal:ForwardedHeaders:KnownNetworks:0", "10.0.0.0")]
    public void 잘못된_주소는_기동을_멈춘다(string key, string value) =>
        Assert.Throws<InvalidOperationException>(() => ForwardedHeadersSetup.Build(Config((key, value))));
}
