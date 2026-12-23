using System.Text.Json;
using Portal.Core.Errors;
using Portal.IntegrationTests.Infrastructure;

namespace Portal.IntegrationTests.Auth;

/// <summary>
/// 누가 어떤 역할을 줄 수 있는지 전부 확인하는 표 (fw-v1.20.0). 초기 역할마다 사용자 관리·부서 관리 권한을 더해 주고
/// 본사 역할 하나하나를 줘 본다. 새 초기 역할이 생기면 이 표에 넣어야 테스트가 통과한다.
/// </summary>
[Collection(DbTests.Name)]
[Trait("Category", "Integration")]
public sealed class GrantMatrixTests(DbFixture fixture)
{
    /// <summary>주는 사람의 역할 → 줄 수 있는 본사 역할. 나머지는 모두 거부되어야 한다.</summary>
    private static readonly Dictionary<string, string[]> Allowed = new(StringComparer.Ordinal)
    {
        ["SYS_ADMIN"] = ["SYS_ADMIN", "PORTAL_ADMIN", "SECURITY_AUDITOR", "EMP_USER", "API_CLIENT"],
        ["PORTAL_ADMIN"] = ["PORTAL_ADMIN", "EMP_USER", "API_CLIENT"],
        ["SECURITY_AUDITOR"] = ["SECURITY_AUDITOR", "EMP_USER", "API_CLIENT"],
        ["EMP_USER"] = ["EMP_USER", "API_CLIENT"],
        ["API_CLIENT"] = ["EMP_USER", "API_CLIENT"],
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string, bool> Cases()
    {
        var data = new TheoryData<string, bool>();
        foreach (var grantor in Allowed.Keys)
        {
            data.Add(grantor, false);
            data.Add(grantor, true);
        }

        return data;
    }

    [Fact]
    public async Task 표에_본사역할이_모두있다()
    {
        await using var db = await fixture.BeginAsync();

        var roles = await db.ColumnAsync<string>("SELECT ROLE_ID FROM FW.TB_ROLE WHERE SYSTEM_YN = 'Y' AND COMPANY_TYPE_CD = 'HQ'");

        Assert.Equal(roles.Order(StringComparer.Ordinal), Allowed.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task 줄수있는역할은_표와같다(string grantor, bool byDept)
    {
        var granted = new List<string>();
        foreach (var role in Allowed.Keys)
        {
            // SP가 오류에서 ROLLBACK하면 테스트 트랜잭션도 끝나므로 경우마다 새로 준비한다
            await using var db = await fixture.BeginAsync();
            await db.ExecAsync("INSERT INTO FW.TB_ROLE (ROLE_ID, ROLE_NM, DATA_SCOPE_CD, COMPANY_TYPE_CD) VALUES ('IT_GRANT', 'IT_GRANT', 'COMPANY', 'HQ')");
            await db.ExecAsync("INSERT INTO FW.TB_ROLE_PROGRAM_FUNC (ROLE_ID, PROGRAM_ID, FUNC_CD) VALUES ('IT_GRANT', 'SYS_USER_MGT', 'READ'), ('IT_GRANT', 'SYS_USER_MGT', 'UPDATE'), ('IT_GRANT', 'SYS_DEPT_MGT', 'READ'), ('IT_GRANT', 'SYS_DEPT_MGT', 'UPDATE')");
            await db.SeedDeptAsync("IT_G", "HQ");
            await db.SeedUserAsync("it.giver", "HQ", "EMP", roles: [grantor, "IT_GRANT"]);
            await db.SeedUserAsync("it.taker", "HQ", "EMP", "IT_G");
            db.AsUser("it.giver", "HQ", "EMP");
            try
            {
                await (byDept ? GrantByDeptAsync(db, role) : GrantByUserAsync(db, role));
                Assert.Contains(role, await db.ColumnAsync<string>("SELECT ROLE_ID FROM FW.UFN_USER_ROLES('it.taker')"));
                granted.Add(role);
            }
            catch (BizException ex)
            {
                // 시스템 관리자 역할은 부서로는 누구도 줄 수 없고, 사람에게는 시스템 관리자만 준다
                Assert.Equal(role != "SYS_ADMIN" ? "MSG.GRANT_BEYOND" : byDept ? "MSG.DEPT_ROLE_TYPE" : "MSG.USER_SYS_ADMIN_ONLY", ex.MessageKey);
            }
        }

        var expected = byDept ? Allowed[grantor].Where(r => r != "SYS_ADMIN") : Allowed[grantor];
        Assert.Equal(expected.Order(StringComparer.Ordinal), granted.Order(StringComparer.Ordinal));
    }

    private static async Task GrantByUserAsync(TestDb db, string role) =>
        await db.Sp.ExecuteAsync(
            "FW.USP_USER_SAVE",
            new
            {
                P_PROGRAM_ID = "SYS_USER_MGT", P_TARGET_USER_ID = "it.taker", P_USER_NM = "it.taker", P_USER_STAT_CD = "ACTIVE",
                P_ACCOUNT_END_DT = (DateOnly?)null, P_DEPT_ID = "IT_G", P_ROLE_IDS = JsonSerializer.Serialize(new[] { role }),
                P_ROW_VER = await db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_USER WHERE USER_ID = 'it.taker'"),
            },
            Ct);

    private static async Task GrantByDeptAsync(TestDb db, string role) =>
        await db.Sp.ExecuteAsync(
            "FW.USP_DEPT_SAVE",
            new
            {
                P_DEPT_ID = "IT_G", P_COMPANY_CD = "HQ", P_PARENT_DEPT_ID = (string?)null, P_DEPT_NM = "IT_G", P_SORT_NO = 0, P_USE_YN = "Y",
                P_ROLES = JsonSerializer.Serialize(new[] { new { roleId = role, inheritYn = "N" } }),
                P_ROW_VER = await db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_DEPT WHERE DEPT_ID = 'IT_G'"),
            },
            Ct);
}
