using System.Text.Json;
using Portal.Core.Errors;
using Portal.Data;
using Portal.IntegrationTests.Infrastructure;

namespace Portal.IntegrationTests.Auth;

/// <summary>
/// 관리 화면의 데이터 범위와 시스템 관리자 전용 값 (fw-v1.19.0, 2026-12 종합 점검 V-10과 설계 권고):
/// 부서·회사 관리도 역할의 데이터 범위를 따르고, 보안 설정과 개인정보 화면 표시는 시스템 관리자만 바꾼다.
/// </summary>
[Collection(DbTests.Name)]
[Trait("Category", "Integration")]
public sealed class AdminScopeRuleTests(DbFixture fixture)
{
    private const string NotFound = "MSG.NOT_FOUND";
    private const string Low = "it.low";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>본사 부서 IT_A(하위 IT_A1)와 IT_B, 협력사 P9001. 사용자는 IT_A 소속이고 프로그램 하나를 주어진 범위로 관리한다.</summary>
    private async Task<TestDb> BeginAsync(string program, string scope)
    {
        var db = await fixture.BeginAsync();
        await db.SeedCompanyAsync("P9001");
        await db.SeedDeptAsync("IT_A", "HQ");
        await db.SeedDeptAsync("IT_A1", "HQ", "IT_A");
        await db.SeedDeptAsync("IT_B", "HQ");
        await db.ExecAsync("INSERT INTO FW.TB_ROLE (ROLE_ID, ROLE_NM, DATA_SCOPE_CD, COMPANY_TYPE_CD) VALUES ('IT_LOW', 'IT_LOW', @S, 'HQ')", ("@S", scope));
        await db.ExecAsync("INSERT INTO FW.TB_ROLE_PROGRAM_FUNC (ROLE_ID, PROGRAM_ID, FUNC_CD) VALUES ('IT_LOW', @P, 'READ'), ('IT_LOW', @P, 'UPDATE')", ("@P", program));
        await db.SeedUserAsync(Low, "HQ", "EMP", "IT_A", "IT_LOW");
        db.AsUser(Low, "HQ", "EMP");
        return db;
    }

    // SP가 오류에서 ROLLBACK하면 테스트 트랜잭션도 끝나므로, 거부되는 경우는 하나마다 준비부터 새로 한다
    private static async Task DeniedAsync(string messageKey, Func<Task<TestDb>> arrange, Func<TestDb, Task> act)
    {
        await using var db = await arrange();
        Assert.Equal(messageKey, (await Assert.ThrowsAsync<BizException>(() => act(db))).MessageKey);
    }

    private static Task<byte[]> DeptVerAsync(TestDb db, string dept) =>
        db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_DEPT WHERE DEPT_ID = @D", ("@D", dept));

    private static async Task<SaveResult> SaveDeptAsync(TestDb db, string? dept, string? parent) =>
        await db.Sp.ExecuteAsync(
            "FW.USP_DEPT_SAVE",
            new
            {
                P_DEPT_ID = dept, P_ROW_VER = dept is null ? null : await DeptVerAsync(db, dept), P_COMPANY_CD = "HQ", P_PARENT_DEPT_ID = parent,
                P_DEPT_NM = "새 이름", P_SORT_NO = 0, P_USE_YN = "Y", P_ROLES = "[]",
            },
            Ct);

    private sealed class DeptRow
    {
        public string DeptId { get; set; } = "";
    }

    [Fact]
    public async Task 부서범위_관리자는_자기부서와_하위만_보고_고친다()
    {
        Task<TestDb> Arrange() => BeginAsync("SYS_DEPT_MGT", "DEPT_SUB");
        await using (var db = await Arrange())
        {
            var list = await db.Sp.QueryAsync<DeptRow>("FW.USP_DEPT_GET_LIST", new { P_COMPANY_CD = "HQ" }, Ct);
            Assert.Equal(["IT_A", "IT_A1"], list.Select(d => d.DeptId).Order(StringComparer.Ordinal));
            Assert.Equal(1, (await SaveDeptAsync(db, "IT_A1", "IT_A")).AffectedCnt);
            Assert.Equal(1, (await SaveDeptAsync(db, null, "IT_A")).AffectedCnt); // 새 부서도 범위 안에
        }

        await DeniedAsync(NotFound, Arrange, db => SaveDeptAsync(db, "IT_B", null));
        await DeniedAsync(NotFound, Arrange, db => SaveDeptAsync(db, "IT_A1", "IT_B")); // 범위 밖으로 옮기기
        await DeniedAsync(NotFound, Arrange, async db => await db.Sp.ExecuteAsync("FW.USP_DEPT_DEL", new { P_DEPT_ID = "IT_B", P_ROW_VER = await DeptVerAsync(db, "IT_B") }, Ct));

        await using var other = await Arrange();
        var error = await Record.ExceptionAsync(() => SaveDeptAsync(other, null, null)); // 최상위에 새 부서
        Assert.IsType<BizException>(error);
    }

    private sealed class CompanyRow
    {
        public string CompanyCd { get; set; } = "";
    }

    private static async Task<SaveResult> SaveCompanyAsync(TestDb db, string company, bool isNew = false) =>
        await db.Sp.ExecuteAsync(
            "FW.USP_COMPANY_SAVE",
            new
            {
                P_COMPANY_CD = company, P_COMPANY_NM = "협력사", P_COMPANY_TYPE_CD = "PARTNER", P_BIZ_REG_NO = "999-88-" + company[^4..] + "1", P_SORT_NO = 0, P_USE_YN = "Y",
                P_ROW_VER = isNew ? null : await db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_COMPANY WHERE COMPANY_CD = @C", ("@C", company)),
            },
            Ct);

    [Fact]
    public async Task 회사범위_관리자는_다른회사를_보거나_고치거나_만들수없다()
    {
        Task<TestDb> Arrange() => BeginAsync("SYS_COMPANY_MGT", "COMPANY");
        await using (var db = await Arrange())
        {
            var page = await db.Sp.QueryPageAsync<CompanyRow>("FW.USP_COMPANY_GET_LIST", new { P_PAGE_NO = 1, P_PAGE_SIZE = 50 }, Ct);
            Assert.Equal(["HQ"], page.Items.Select(c => c.CompanyCd));
            Assert.Equal(1, page.TotalCount);
        }

        await DeniedAsync(NotFound, Arrange, db => SaveCompanyAsync(db, "P9001"));
        await DeniedAsync("MSG.FORBIDDEN", Arrange, db => SaveCompanyAsync(db, "P9002", isNew: true));

        await using var all = await BeginAsync("SYS_COMPANY_MGT", "ALL");
        Assert.True((await SaveCompanyAsync(all, "P9001")).AffectedCnt >= 1);
        Assert.True((await SaveCompanyAsync(all, "P9002", isNew: true)).AffectedCnt >= 1);
    }

    private async Task<TestDb> BeginAdminAsync(string role)
    {
        var db = await fixture.BeginAsync();
        await db.SeedUserAsync("it.adm", "HQ", "EMP", roles: [role]);
        db.AsUser("it.adm", "HQ", "EMP");
        return db;
    }

    private static async Task<int> SaveConfigAsync(TestDb db, string key, string value)
    {
        var rowVer = await db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_CONFIG WHERE CONFIG_KEY = @K", ("@K", key));
        return (await db.Sp.ExecuteAsync("FW.USP_CONFIG_SAVE", new { P_ROWS = Tvp.From("FW.TVP_CONFIG", [new Fw.ConfigSpTests.SaveRow { ConfigKey = key, ConfigVal = value, RowVer = rowVer }]) }, Ct)).AffectedCnt;
    }

    [Theory]
    [InlineData("AUTH.PARTNER_MFA", "N")]
    [InlineData("PWD.LOCK_COUNT", "9")]
    [InlineData("SESSION.BIND_IP", "N")]
    [InlineData("FILE.VERIFY_HASH", "N")]
    [InlineData("LOG.RETENTION_YEARS", "2")]
    [InlineData("AUTH.FORM_LOGIN", "SYSTEM_ONLY")]
    [InlineData("PARTNER.JOIN_ENABLED", "N")]
    public async Task 보안설정은_시스템관리자만_바꾼다(string key, string value)
    {
        await DeniedAsync("MSG.CONFIG_SYS_ADMIN", () => BeginAdminAsync("PORTAL_ADMIN"), db => SaveConfigAsync(db, key, value));

        await using var db = await BeginAdminAsync("SYS_ADMIN");
        Assert.Equal(1, await SaveConfigAsync(db, key, value));
    }

    [Theory]
    [InlineData("PWD.LOCK_COUNT", "0")]
    [InlineData("PWD.LOCK_COUNT", "100000")]
    [InlineData("SESSION.IDLE_MINUTES", "9999")]
    [InlineData("LOG.RETENTION_YEARS", "1")]
    [InlineData("AUTH.FORM_LOGIN", "SSO_ONLY")]
    [InlineData("AUTH.FORM_LOGIN", "")]
    public Task 보안설정은_시스템관리자도_허용범위안에서만(string key, string value) =>
        DeniedAsync("MSG.CONFIG_RANGE", () => BeginAdminAsync("SYS_ADMIN"), db => SaveConfigAsync(db, key, value));

    private static async Task<SaveResult> SavePiiAsync(TestDb db, string piiYn)
    {
        const string id = "SYS_USER_MGT";
        var funcs = await db.ColumnAsync<string>("SELECT FUNC_CD FROM FW.TB_PROGRAM_FUNC WHERE PROGRAM_ID = @P", ("@P", id));
        return await db.Sp.ExecuteAsync(
            "FW.USP_PROGRAM_SAVE",
            new
            {
                P_PROGRAM_ID = id, P_PROGRAM_NM = "사용자 관리", P_PII_YN = piiYn, P_USE_YN = "Y", P_FUNCS = JsonSerializer.Serialize(funcs),
                P_MODULE_CD = await db.ScalarAsync<string>("SELECT MODULE_CD FROM FW.TB_PROGRAM WHERE PROGRAM_ID = @P", ("@P", id)),
                P_URL = await db.ScalarAsync<string>("SELECT URL FROM FW.TB_PROGRAM WHERE PROGRAM_ID = @P", ("@P", id)),
                P_ROW_VER = await db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_PROGRAM WHERE PROGRAM_ID = @P", ("@P", id)),
            },
            Ct);
    }

    [Fact]
    public async Task 개인정보화면표시는_시스템관리자만_끈다()
    {
        async Task<TestDb> Arrange(string role)
        {
            var db = await BeginAdminAsync(role);
            await db.ExecAsync("UPDATE FW.TB_PROGRAM SET PII_YN = 'Y' WHERE PROGRAM_ID = 'SYS_USER_MGT'");
            return db;
        }

        await DeniedAsync("MSG.PROGRAM_PII_OFF", () => Arrange("PORTAL_ADMIN"), db => SavePiiAsync(db, "N"));

        await using var db = await Arrange("SYS_ADMIN");
        Assert.Equal(1, (await SavePiiAsync(db, "N")).AffectedCnt);
    }
}
