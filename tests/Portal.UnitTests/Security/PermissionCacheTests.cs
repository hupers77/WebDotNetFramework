using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Internal;
using Portal.Framework.Web.Authorization;
using Portal.Security.Authorization;

namespace Portal.UnitTests.Security;

public sealed class PermissionCacheTests
{
    private sealed class Clock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task 계속쓰고있어도_정한시간이_지나면_다시_계산한다()
    {
        // 역할 종료일이 지나는 것은 저장이 아니라 캐시 버전이 오르지 않는다 (2026-12 종합 점검 V-03)
        var clock = new Clock();
#pragma warning disable CS0618 // 시각을 바꾸려면 이 속성뿐이다
        using var memory = new MemoryCache(new MemoryCacheOptions { Clock = clock, SizeLimit = 10 });
#pragma warning restore CS0618
        var cache = new PermissionCache(memory);
        var loads = 0;
        Task<PermissionSet> Load()
        {
            loads++;
            return Task.FromResult(PermissionSet.Empty);
        }

        for (var minute = 0; minute < 10; minute++) // 1분마다 사용
        {
            await cache.GetOrLoadAsync("hong", Load);
            clock.UtcNow = clock.UtcNow.AddMinutes(1);
        }

        Assert.Equal(TimeSpan.FromMinutes(5), PermissionCache.Lifetime);
        Assert.Equal(2, loads);
    }
}
