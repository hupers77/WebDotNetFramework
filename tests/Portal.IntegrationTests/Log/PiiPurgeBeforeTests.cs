using Portal.IntegrationTests.Infrastructure;

namespace Portal.IntegrationTests.Log;

/// <summary>
/// 개인정보 파기 기준 함수 <c>FW.UFN_PII_PURGE_BEFORE</c> (2026-12 보안 점검 #32): 업무 키 → <c>PII.RETENTION_DAYS</c> 순서, 0 이하면 파기 안 함.
/// </summary>
[Collection(DbTests.Name)]
[Trait("Category", "Integration")]
public sealed class PiiPurgeBeforeTests(DbFixture fixture)
{
    private const string Sql = "SELECT DATEDIFF(DAY, FW.UFN_PII_PURGE_BEFORE(@K), SYSUTCDATETIME())";

    private static async Task SetAsync(TestDb db, string key, string value) =>
        await db.ExecAsync(
            "MERGE FW.TB_CONFIG AS T USING (SELECT @K AS K) AS S ON T.CONFIG_KEY = S.K "
            + "WHEN MATCHED THEN UPDATE SET CONFIG_VAL = @V "
            + "WHEN NOT MATCHED THEN INSERT (CONFIG_KEY, CONFIG_VAL, VAL_TYPE_CD, ENC_YN, CATEGORY_CD, DESCRIPTION, RESTART_YN) "
            + "VALUES (@K, @V, 'INT', 'N', 'LOG', N'test', 'N');",
            ("@K", key), ("@V", value));

    [Fact]
    public async Task 기본값_0이면_파기하지_않는다()
    {
        await using var db = await fixture.BeginAsync();
        await SetAsync(db, "PII.RETENTION_DAYS", "0");

        Assert.Null(await db.ScalarAsync<int?>(Sql, ("@K", DBNull.Value)));
    }

    [Fact]
    public async Task 업무키가_있으면_그값_없으면_기본값()
    {
        await using var db = await fixture.BeginAsync();
        await SetAsync(db, "PII.RETENTION_DAYS", "365");
        await SetAsync(db, "IT.PII_DAYS", "30");

        Assert.Equal(30, await db.ScalarAsync<int?>(Sql, ("@K", "IT.PII_DAYS")));
        Assert.Equal(365, await db.ScalarAsync<int?>(Sql, ("@K", "IT.NO_SUCH_KEY")));
        Assert.Equal(365, await db.ScalarAsync<int?>(Sql, ("@K", DBNull.Value)));
    }
}
