using System.Text.Json;
using Portal.Core.Errors;
using Portal.Data;
using Portal.IntegrationTests.Infrastructure;
using Portal.Web.Areas.Sys.Models;
using static Portal.IntegrationTests.Auth.AuthTestContext;

namespace Portal.IntegrationTests.Auth;

/// <summary>
/// 권한을 주는 규칙 (fw-v1.18.0, 2026-12 종합 점검 V-01, V-02): 스스로 역할을 늘릴 수 없고,
/// 자기에게 없는 관리 권한이나 더 넓은 데이터 범위는 남에게도 줄 수 없다. 권한을 쓰는 SP마다 같은 규칙이어야 한다.
/// </summary>
[Collection(DbTests.Name)]
[Trait("Category", "Integration")]
public sealed class GrantRuleTests(DbFixture fixture)
{
    private const string Beyond = "MSG.GRANT_BEYOND";
    private const string Low = "it.low";
    private const string LowRole = "IT_LOW";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>관리 화면 하나만 다룰 수 있는 본사 사용자(회사 범위)로 시작한다.</summary>
    private async Task<TestDb> BeginAsync(string program, string scope = "COMPANY", string? dept = null)
    {
        var db = await fixture.BeginAsync();
        await SeedRoleAsync(db, LowRole, scope, (program, "READ"), (program, "UPDATE"));
        if (dept is not null)
        {
            await db.SeedDeptAsync(dept, "HQ");
        }

        await db.SeedUserAsync(Low, "HQ", "EMP", dept, LowRole);
        db.AsUser(Low, "HQ", "EMP");
        return db;
    }

    private static async Task SeedRoleAsync(TestDb db, string roleId, string scope, params (string Program, string Func)[] funcs)
    {
        await db.ExecAsync("INSERT INTO FW.TB_ROLE (ROLE_ID, ROLE_NM, DATA_SCOPE_CD, COMPANY_TYPE_CD) VALUES (@R, @R, @S, 'HQ')", ("@R", roleId), ("@S", scope));
        foreach (var (program, func) in funcs)
        {
            await db.ExecAsync("INSERT INTO FW.TB_ROLE_PROGRAM_FUNC (ROLE_ID, PROGRAM_ID, FUNC_CD) VALUES (@R, @P, @F)", ("@R", roleId), ("@P", program), ("@F", func));
        }
    }

    private static async Task<SaveResult> SaveDeptAsync(TestDb db, string dept, string? parent, string useYn, params (string Role, string Inherit)[] roles)
    {
        var rowVer = await db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_DEPT WHERE DEPT_ID = @D", ("@D", dept));
        return await db.Sp.ExecuteAsync(
            "FW.USP_DEPT_SAVE",
            new
            {
                P_DEPT_ID = dept, P_ROW_VER = rowVer, P_COMPANY_CD = "HQ", P_PARENT_DEPT_ID = parent, P_DEPT_NM = dept, P_SORT_NO = 0, P_USE_YN = useYn,
                P_ROLES = JsonSerializer.Serialize(roles.Select(r => new { roleId = r.Role, inheritYn = r.Inherit })),
            },
            Ct);
    }

    private static async Task<SaveResult> SaveUserAsync(TestDb db, string target, string? dept, params string[] roles)
    {
        var rowVer = await db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_USER WHERE USER_ID = @U", ("@U", target));
        return await db.Sp.ExecuteAsync(
            "FW.USP_USER_SAVE",
            new
            {
                P_PROGRAM_ID = "SYS_USER_MGT", P_TARGET_USER_ID = target, P_ROW_VER = rowVer, P_USER_NM = target, P_USER_STAT_CD = "ACTIVE",
                P_ACCOUNT_END_DT = (DateOnly?)null, P_DEPT_ID = dept, P_ROLE_IDS = JsonSerializer.Serialize(roles),
            },
            Ct);
    }

    // SP가 오류에서 ROLLBACK하면 테스트 트랜잭션도 끝나므로, 거부되는 경우는 하나마다 준비부터 새로 한다
    private static async Task DeniedAsync(string messageKey, Func<Task<TestDb>> arrange, Func<TestDb, Task> act)
    {
        await using var db = await arrange();
        Assert.Equal(messageKey, (await Assert.ThrowsAsync<BizException>(() => act(db))).MessageKey);
    }

    private async Task<TestDb> BeginPortalAdminAsync()
    {
        var db = await fixture.BeginAsync();
        await db.SeedDeptAsync("IT_R1", "HQ");
        await db.SeedUserAsync("it.pa", "HQ", "EMP", "IT_R1", "PORTAL_ADMIN");
        await db.SeedUserAsync("it.new", "HQ", "EMP");
        db.AsUser("it.pa", "HQ", "EMP");
        return db;
    }

    [Fact]
    public Task 포털관리자는_자기부서에_감사자역할을_붙일수없다() =>
        DeniedAsync(Beyond, BeginPortalAdminAsync, db => SaveDeptAsync(db, "IT_R1", null, "Y", ("SECURITY_AUDITOR", "Y")));

    [Fact]
    public async Task 포털관리자는_포털관리자까지_줄수있고_감사자는_시스템관리자만_준다()
    {
        await using (var db = await BeginPortalAdminAsync())
        {
            Assert.Equal(1, (await SaveUserAsync(db, "it.new", null, "PORTAL_ADMIN")).AffectedCnt);
            await db.SeedUserAsync("it.sys", "HQ", "EMP", roles: "SYS_ADMIN");
            db.AsUser("it.sys", "HQ", "EMP");
            Assert.Equal(1, (await SaveUserAsync(db, "it.new", null, "PORTAL_ADMIN", "SECURITY_AUDITOR")).AffectedCnt);
        }

        await DeniedAsync(Beyond, BeginPortalAdminAsync, db => SaveUserAsync(db, "it.new", null, "SECURITY_AUDITOR"));
    }

    /// <summary>
    /// 부서 관리만 있는 사용자(IT_R1 소속). IT_TOP: 업무 역할을 물려줌, IT_ADM: 포털 관리자 역할이 있으나 물려주지 않음,
    /// IT_ADM2: 포털 관리자 역할을 물려줌, IT_OFF: 포털 관리자 역할이 붙은 꺼진 부서, IT_R2: 빈 부서.
    /// </summary>
    private async Task<TestDb> BeginDeptAsync()
    {
        var db = await BeginAsync("SYS_DEPT_MGT", dept: "IT_R1");
        await SeedRoleAsync(db, "IT_BIZ", "SELF", ("BRD_NOTICE", "CREATE"));
        foreach (var dept in new[] { "IT_R2", "IT_TOP", "IT_ADM", "IT_ADM2", "IT_OFF" })
        {
            await db.SeedDeptAsync(dept, "HQ");
        }

        await db.ExecAsync(
            "INSERT INTO FW.TB_DEPT_ROLE (DEPT_ID, ROLE_ID, INHERIT_YN) VALUES ('IT_TOP', 'IT_BIZ', 'Y'), ('IT_ADM', 'PORTAL_ADMIN', 'N'), ('IT_ADM2', 'PORTAL_ADMIN', 'Y'), ('IT_OFF', 'PORTAL_ADMIN', 'Y'); " +
            "UPDATE FW.TB_DEPT SET USE_YN = 'N' WHERE DEPT_ID = 'IT_OFF'");
        return db;
    }

    [Fact]
    public async Task 자기부서로_자기역할을_늘릴수없다()
    {
        await DeniedAsync("MSG.DEPT_SELF", BeginDeptAsync, db => SaveDeptAsync(db, "IT_R1", null, "Y", ("IT_BIZ", "Y")));
        await DeniedAsync("MSG.DEPT_SELF", BeginDeptAsync, db => SaveDeptAsync(db, "IT_R1", "IT_TOP", "Y")); // 역할을 물려주는 부서 아래로 옮기기
        await DeniedAsync(Beyond, BeginDeptAsync, db => SaveDeptAsync(db, "IT_R1", null, "Y", ("PORTAL_ADMIN", "Y")));
    }

    [Fact]
    public async Task 남의부서로_강한역할을_돌려줄수없다()
    {
        await DeniedAsync(Beyond, BeginDeptAsync, db => SaveDeptAsync(db, "IT_R2", null, "Y", ("PORTAL_ADMIN", "N")));
        await DeniedAsync(Beyond, BeginDeptAsync, db => SaveDeptAsync(db, "IT_R2", "IT_ADM2", "Y"));                    // 강한 역할을 물려주는 부서 아래로
        await DeniedAsync(Beyond, BeginDeptAsync, db => SaveDeptAsync(db, "IT_ADM", null, "Y", ("PORTAL_ADMIN", "Y"))); // 하위 부서에 물려주게
        await DeniedAsync(Beyond, BeginDeptAsync, db => SaveDeptAsync(db, "IT_R2", null, "N", ("PORTAL_ADMIN", "Y")));  // 꺼진 부서에 미리 붙이기
        await DeniedAsync(Beyond, BeginDeptAsync, db => SaveDeptAsync(db, "IT_OFF", null, "Y", ("PORTAL_ADMIN", "Y"))); // 꺼진 부서 다시 켜기
    }

    [Fact]
    public async Task 부서의_정상저장은_그대로된다()
    {
        await using var db = await BeginDeptAsync();

        Assert.Equal(1, (await SaveDeptAsync(db, "IT_R1", null, "Y")).AffectedCnt);
        Assert.Equal(1, (await SaveDeptAsync(db, "IT_R2", "IT_TOP", "Y", ("IT_BIZ", "Y"))).AffectedCnt);
        Assert.Equal(1, (await SaveDeptAsync(db, "IT_ADM", null, "Y", ("PORTAL_ADMIN", "N"))).AffectedCnt); // 원래 있던 역할은 두고 저장
        Assert.Equal(1, (await SaveDeptAsync(db, "IT_ADM2", null, "Y")).AffectedCnt);                       // 빼는 것은 된다
    }

    private async Task<TestDb> BeginUserAsync()
    {
        var db = await BeginAsync("SYS_USER_MGT");
        await SeedRoleAsync(db, "IT_WIDE", "ALL", ("BRD_NOTICE", "READ"));
        await db.SeedDeptAsync("IT_ADM", "HQ");
        await db.ExecAsync("INSERT INTO FW.TB_DEPT_ROLE (DEPT_ID, ROLE_ID, INHERIT_YN) VALUES ('IT_ADM', 'PORTAL_ADMIN', 'Y')");
        await db.SeedUserAsync("it.pal", "HQ", "EMP");
        return db;
    }

    [Fact]
    public async Task 사용자관리만있으면_관리자역할을_직접도_부서이동으로도_줄수없다()
    {
        await DeniedAsync(Beyond, BeginUserAsync, db => SaveUserAsync(db, "it.pal", null, "PORTAL_ADMIN"));
        await DeniedAsync(Beyond, BeginUserAsync, db => SaveUserAsync(db, "it.pal", "IT_ADM"));
        await DeniedAsync(Beyond, BeginUserAsync, db => SaveUserAsync(db, "it.pal", null, "IT_WIDE")); // 내 범위(회사)보다 넓다

        await using var db = await BeginUserAsync();
        Assert.Equal(1, (await SaveUserAsync(db, "it.pal", null, "EMP_USER", LowRole)).AffectedCnt);
    }

    private async Task<TestDb> BeginRoleAsync(string program)
    {
        var db = await BeginAsync(program);
        await SeedRoleAsync(db, "IT_DST", "SELF");
        return db;
    }

    private static async Task<SaveResult> SaveRoleAuthAsync(TestDb db, params (string P, string F)[] funcs)
    {
        var rowVer = await db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_ROLE WHERE ROLE_ID = 'IT_DST'");
        return await db.Sp.ExecuteAsync(
            "FW.USP_ROLE_AUTH_SAVE",
            new { P_ROLE_ID = "IT_DST", P_ROW_VER = rowVer, P_FUNCS = JsonSerializer.Serialize(funcs.Select(f => new { programId = f.P, funcCd = f.F })) },
            Ct);
    }

    [Fact]
    public async Task 역할권한은_내게있는_관리기능과_업무기능만_줄수있다()
    {
        await DeniedAsync(Beyond, () => BeginRoleAsync("SYS_ROLE_AUTH_MGT"), db => SaveRoleAuthAsync(db, ("SYS_CONFIG_MGT", "READ")));
        await DeniedAsync(Beyond, () => BeginRoleAsync("SYS_ROLE_AUTH_MGT"), db => SaveRoleAuthAsync(db, ("LOG_AUDIT_INQ", "READ")));

        await using var db = await BeginRoleAsync("SYS_ROLE_AUTH_MGT");
        Assert.Equal(2, (await SaveRoleAuthAsync(db, ("SYS_ROLE_AUTH_MGT", "READ"), ("BRD_NOTICE", "READ"))).AffectedCnt);
    }

    private async Task<TestDb> BeginUserAuthAsync()
    {
        var db = await BeginAsync("SYS_USER_AUTH_MGT");
        await db.SeedUserAsync("it.pal", "HQ", "EMP");
        return db;
    }

    private static async Task<SaveResult> SaveUserAuthAsync(TestDb db, params (string P, string F, string G)[] rows)
    {
        var version = await db.ScalarAsync<byte[]>("SELECT [VERSION] FROM FW.UFN_USER_AUTH_VERSION('it.pal')");
        return await db.Sp.ExecuteAsync(
            "FW.USP_USER_AUTH_SAVE",
            new { P_TARGET_USER_ID = "it.pal", P_VERSION = version, P_ROWS = JsonSerializer.Serialize(rows.Select(r => new { programId = r.P, funcCd = r.F, grantType = r.G, endDt = "2099-12-31" })) },
            Ct);
    }

    [Fact]
    public async Task 예외권한은_내게없는_관리기능을_허용하거나_차단을풀수없다()
    {
        await DeniedAsync(Beyond, BeginUserAuthAsync, db => SaveUserAuthAsync(db, ("SYS_CONFIG_MGT", "READ", "GRANT")));

        await using var db = await BeginUserAuthAsync();
        Assert.Equal(2, (await SaveUserAuthAsync(db, ("SYS_CONFIG_MGT", "READ", "DENY"), ("BRD_NOTICE", "READ", "GRANT"))).AffectedCnt);
        var unblock = await Assert.ThrowsAsync<BizException>(() => SaveUserAuthAsync(db, ("BRD_NOTICE", "READ", "GRANT")));
        Assert.Equal(Beyond, unblock.MessageKey);
    }

    private static async Task<SaveResult> SaveRoleAsync(TestDb db, string roleId, string scope, bool isNew = false)
    {
        var rowVer = isNew ? null : await db.ScalarAsync<byte[]>("SELECT CAST(ROW_VER AS BINARY(8)) FROM FW.TB_ROLE WHERE ROLE_ID = @R", ("@R", roleId));
        return await db.Sp.ExecuteAsync(
            "FW.USP_ROLE_SAVE",
            new { P_ROLE_ID = roleId, P_ROW_VER = rowVer, P_ROLE_NM = roleId, P_COMPANY_TYPE_CD = "HQ", P_DATA_SCOPE_CD = scope, P_SORT_NO = 0, P_USE_YN = "Y" },
            Ct);
    }

    [Fact]
    public async Task 역할의_데이터범위는_내범위까지만_넓힐수있다()
    {
        await DeniedAsync(Beyond, () => BeginRoleAsync("SYS_ROLE_MGT"), db => SaveRoleAsync(db, "IT_DST", "ALL"));
        await DeniedAsync(Beyond, () => BeginRoleAsync("SYS_ROLE_MGT"), db => SaveRoleAsync(db, "IT_NEW", "ALL", isNew: true));

        await using var db = await BeginRoleAsync("SYS_ROLE_MGT");
        Assert.Equal(1, (await SaveRoleAsync(db, "IT_DST", "COMPANY")).AffectedCnt);
    }
}
