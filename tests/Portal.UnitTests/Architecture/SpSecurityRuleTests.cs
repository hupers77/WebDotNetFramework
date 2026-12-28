using System.Text.RegularExpressions;

namespace Portal.UnitTests.Architecture;

/// <summary>
/// 저장 프로시저 보안 규칙 (fw-v1.20.0, 2026-12 종합 점검의 재발 방지). 같은 규칙을 SP마다 따로 쓰면 하나씩 빠지므로,
/// 위험한 일을 하는 SP가 공통 검사를 부르는지 소스로 확인한다. 새 SP가 규칙에 걸리면 공통 검사를 넣는다.
/// </summary>
/// <remarks>
/// 검사가 필요 없는 SP는 이유와 함께 예외로 둔다. 프레임워크 SP(FW·LOG)는 아래 표에, 업무 SP는 그 SP 파일에
/// <c>-- SECURITY-OK(규칙이름): 이유</c> 주석으로 적는다. SP를 실제로 불러 확인하는 테스트는 통합 테스트의 GrantMatrixTests·AdminScopeRuleTests에 있다.
/// </remarks>
public sealed partial class SpSecurityRuleTests
{
    private const string User = @"\[?FW\]?\.\[?TB_USER\]?(?!\w)";

    /// <param name="Name">규칙 이름 (업무 SP의 예외 주석에 쓴다).</param>
    /// <param name="Applies">이 일을 하는 SP인지.</param>
    /// <param name="Satisfied">필요한 검사가 들어 있는지.</param>
    /// <param name="Guide">걸렸을 때 할 일.</param>
    /// <param name="Exceptions">프레임워크 SP 예외와 이유.</param>
    internal sealed record Rule(string Name, Func<string, bool> Applies, Func<string, bool> Satisfied, string Guide, Dictionary<string, string> Exceptions);

    internal static readonly Rule[] Rules =
    [
        new("권한부여",
            sql => WritesTo(sql, "TB_ROLE", "TB_USER_ROLE", "TB_DEPT_ROLE", "TB_ROLE_PROGRAM_FUNC", "TB_USER_PROGRAM_FUNC", "TB_AD_GROUP_ROLE", "TB_ROLE_DELEGATE"),
            sql => Has(sql, @"UFN_GRANT_BLOCKED_(ROLES|FUNCS)"),
            "역할·권한 표에 쓰기 전에 FW.UFN_GRANT_BLOCKED_ROLES 또는 FW.UFN_GRANT_BLOCKED_FUNCS로 줄 수 있는 권한인지 확인합니다",
            new()
            {
                ["FW.USP_AUTH_ADMIN_INIT_EXEC"] = "설치할 때 서버에서 한 번 부르는 비상 계정 초기화. 웹에서 부르지 않는다",
                ["FW.USP_PARTNER_JOIN_APPROVE_EXEC"] = "새 협력사 계정에 정해진 역할 PARTNER_USER만 준다",
                ["FW.USP_DEPT_DEL"] = "지우기만 한다. 사용자가 없는 부서만 지울 수 있다",
                ["FW.USP_ROLE_DEL"] = "지우기만 한다. 아무도 쓰지 않는 역할만 지울 수 있다",
                ["FW.USP_PROGRAM_SAVE"] = "프로그램에서 뺀 기능의 권한을 지우기만 한다",
                ["FW.USP_PROGRAM_DEL"] = "프로그램과 함께 그 권한을 지우기만 한다",
            }),
        new("데이터범위",
            sql => Has(sql, @"^\s*@P_(TARGET_USER_ID|DEPT_ID|COMPANY_CD)\b", RegexOptions.Multiline),
            sql => Has(sql, @"UFN_DATA_SCOPE"),
            "화면이 고른 사용자·부서·회사를 다루는 SP는 FW.UFN_DATA_SCOPE(@P_USER_ID, '프로그램 ID') 범위 안인지 확인합니다",
            []),
        new("인증정보변경",
            sql => Has(sql, $@"UPDATE\s+{User}[^;]*?\bSET\b[^;]*?\[?(PWD_HASH|MFA_SECRET_ENC)\]?\s*="),
            sql => Has(sql, @"UPDATE\s+\[?FW\]?\.\[?TB_USER_SESSION\]?[^;]*?\[?END_DT\]?\s*="),
            "비밀번호나 2단계 인증 키를 바꾸면 같은 SP에서 그 사용자의 열린 세션(FW.TB_USER_SESSION)을 끝냅니다",
            new() { ["FW.USP_AUTH_MFA_SAVE_EXEC"] = "로그인 도중 첫 등록이다. 이미 등록한 계정은 바꿀 수 없다" }),
        new("첨부연결",
            sql => Has(sql, @"^\s*@P_\w*(FILE|IMAGE)_GROUP_ID\b", RegexOptions.Multiline) && Has(sql, @"\b(INSERT\s+INTO|UPDATE|MERGE(\s+INTO)?)\s+[\w\[]"),
            sql => Has(sql, @"USP_FILE_GROUP_CONFIRM_EXEC") && Has(sql, @"@P_RECORD_GROUP_ID\s*=|\[?FW\]?\.\[?TB_FILE_GROUP\]?"),
            "화면이 넘긴 첨부 묶음을 저장하는 SP는 USP_FILE_GROUP_CONFIRM_EXEC에 @P_RECORD_GROUP_ID(그 행이 지금 가진 묶음, 없으면 0)를 넘깁니다",
            new()
            {
                ["FW.USP_FILE_SAVE"] = "묶음에 파일을 더하는 SP. 묶음 권한은 FileController가 USP_FILE_GROUP_ACCESS_GET과 업무 정책으로 먼저 확인한다",
            }),
        new("비밀값읽기",
            sql => Has(sql, @"\[?(PWD_HASH|PWD_SALT|MFA_SECRET_ENC|SECRET_HASH|SECRET_SALT)\]?(?!\w)"),
            _ => false,
            "비밀번호·2단계 인증 키·클라이언트 비밀값 열은 정해진 인증 SP만 다룹니다",
            new()
            {
                ["FW.USP_AUTH_GET_USER"] = "로그인 확인용. 웹 서버 안에서만 쓰고 화면으로 내보내지 않는다",
                ["FW.USP_AUTH_SESSION_CHECK_EXEC"] = "비밀번호가 있는지(HAS_PWD_YN)만 돌려주고 해시는 돌려주지 않는다",
                ["FW.USP_AUTH_PWD_HIST_GET_LIST"] = "비밀번호 재사용 확인용. 본인 이력만",
                ["FW.USP_AUTH_PWD_CHANGE_EXEC"] = "비밀번호 변경",
                ["FW.USP_AUTH_MFA_SAVE_EXEC"] = "2단계 인증 키 등록",
                ["FW.USP_AUTH_ADMIN_INIT_EXEC"] = "비상 계정 초기화",
                ["FW.USP_USER_ACCOUNT_RESET_EXEC"] = "2단계 인증 키를 지운다",
                ["FW.USP_PARTNER_JOIN_SAVE"] = "가입 신청에 넣은 비밀번호 해시 저장",
                ["FW.USP_PARTNER_JOIN_APPROVE_EXEC"] = "승인하면 해시를 계정으로 옮기고 신청에서 지운다",
                ["FW.USP_API_CLIENT_GET"] = "외부 API 토큰 발급 확인용. 웹 서버 안에서만 쓴다",
                ["FW.USP_API_CLIENT_SECRET_SET"] = "외부 API 비밀값 재발급",
                ["FW.USP_API_CLIENT_ADMIN_GET_LIST"] = "발급 여부(Y/N)만 돌려준다",
                ["FW.USP_USER_GET_LIST"] = "2단계 인증 등록 여부(Y/N)만 돌려준다",
                ["FW.USP_MY_PROFILE_GET"] = "본인의 등록 여부(Y/N)만 돌려준다",
                ["FW.USP_JOB_PWD_EXPIRE_NOTICE_EXEC"] = "비밀번호가 있는 계정인지만 조건으로 쓴다",
            }),
        new("보안표쓰기",
            sql => WritesTo(sql, "TB_CONFIG", "TB_USER_SESSION", "TB_USER_SESSION_OLD", "TB_AUTH_OTP", "TB_API_CLIENT"),
            _ => false,
            "보안 설정, 세션, 인증번호, 외부 API 클라이언트 표는 정해진 프레임워크 SP만 씁니다",
            new()
            {
                ["FW.USP_CONFIG_SAVE"] = "설정 저장. 보안 설정은 시스템 관리자만",
                ["FW.USP_AUTH_LOGIN_SUCCESS_EXEC"] = "로그인 성공",
                ["FW.USP_AUTH_LOGOUT_EXEC"] = "로그아웃",
                ["FW.USP_AUTH_SESSION_CHECK_EXEC"] = "세션 확인과 만료",
                ["FW.USP_AUTH_SESSION_ROTATE_EXEC"] = "세션 토큰 교체",
                ["FW.USP_AUTH_PWD_CHANGE_EXEC"] = "비밀번호 변경 뒤 다른 세션 종료",
                ["FW.USP_AUTH_ADMIN_INIT_EXEC"] = "비상 계정 초기화 뒤 세션 종료",
                ["FW.USP_AUTH_OTP_ISSUE_EXEC"] = "이메일 인증번호 발급",
                ["FW.USP_AUTH_OTP_VERIFY_EXEC"] = "이메일 인증번호 확인",
                ["FW.USP_USER_ACCOUNT_RESET_EXEC"] = "2단계 인증 초기화 뒤 세션 종료",
                ["FW.USP_JOB_SESSION_CLEANUP_EXEC"] = "끝난 세션 정리",
                ["FW.USP_API_CLIENT_SAVE"] = "클라이언트 관리 화면",
                ["FW.USP_API_CLIENT_SECRET_SET"] = "비밀값 재발급",
            }),
        new("로그변경",
            sql => Has(sql, @"\b(UPDATE|DELETE(\s+FROM)?|MERGE(\s+INTO)?|TRUNCATE\s+TABLE)\s+\[?LOG\]?\."),
            _ => false,
            "로그 표는 추가만 합니다(접속 기록 보관). 바꾸거나 지우는 SP를 만들지 않습니다",
            new()
            {
                ["LOG.USP_LOGIN_LOG_WRITE"] = "해시 체인의 마지막 값 갱신",
                ["LOG.USP_ACCESS_LOG_WRITE"] = "해시 체인의 마지막 값 갱신",
                ["LOG.USP_AUDIT_WRITE"] = "해시 체인의 마지막 값 갱신",
                ["LOG.USP_PII_ACCESS_LOG_WRITE"] = "해시 체인의 마지막 값 갱신",
                ["LOG.USP_JOB_LOG_PARTITION_EXEC"] = "보관 기간(LOG.RETENTION_YEARS)이 지난 달만 비운다",
            }),
        new("동적SQL",
            sql => Has(sql, @"\bsp_executesql\b|\bEXEC(UTE)?\s*\("),
            _ => false,
            "동적 SQL을 쓰지 않습니다(SQL 삽입)",
            new() { ["LOG.USP_JOB_LOG_PARTITION_EXEC"] = "파티션 번호와 QUOTENAME한 표 이름만 넣는다. 화면 입력이 없다" }),
    ];

    private static readonly (string Name, string Sql)[] Procedures = LoadProcedures();

    public static TheoryData<string> RuleNames() => new(Rules.Select(r => r.Name));

    [Theory]
    [MemberData(nameof(RuleNames))]
    public void SP는_위험한일을하면_공통검사를_부른다(string name)
    {
        var rule = Rules.Single(r => r.Name == name);

        var violations = Procedures.Where(p => Violates(rule, p.Name, p.Sql)).Select(p => p.Name).ToList();

        Assert.True(violations.Count == 0,
            $"[{name}] {rule.Guide}\n검사가 필요 없으면 이유를 적습니다(프레임워크 SP는 이 테스트의 예외 표, 업무 SP는 파일에 '-- SECURITY-OK({name}): 이유').\n{string.Join("\n", violations)}");
    }

    /// <summary>쓸모없어진 예외가 남아 있으면 나중에 생긴 진짜 문제를 가린다.</summary>
    [Theory]
    [MemberData(nameof(RuleNames))]
    public void 예외는_아직필요한것만_남긴다(string name)
    {
        var rule = Rules.Single(r => r.Name == name);
        var needed = Procedures.Where(p => IsUnchecked(rule, p.Sql)).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        Assert.Equal([], rule.Exceptions.Keys.Where(k => !needed.Contains(k)));
        Assert.All(rule.Exceptions.Values, reason => Assert.True(reason.Length >= 4));
    }

    /// <summary>규칙이 실제로 잡는지: 2026-12 점검에서 나온 것과 같은 모양의 SP.</summary>
    [Theory]
    [InlineData("권한부여", "INSERT INTO [FW].[TB_USER_ROLE] ([USER_ID], [ROLE_ID]) VALUES (@A, @B);")]
    [InlineData("권한부여", "DELETE R\n  FROM [FW].[TB_DEPT_ROLE] R WHERE R.[DEPT_ID] = @D;")]
    [InlineData("권한부여", "MERGE FW.TB_ROLE_PROGRAM_FUNC AS T USING @R AS S ON 1 = 1;")]
    [InlineData("데이터범위", "CREATE PROCEDURE [ORD].[USP_X_SAVE]\n  @P_COMPANY_CD VARCHAR(10),\n  @P_USER_ID VARCHAR(30)\nAS SELECT 1;")]
    [InlineData("인증정보변경", "UPDATE [FW].[TB_USER] SET [UPD_ID] = @U, [MFA_SECRET_ENC] = NULL WHERE [USER_ID] = @T;")]
    [InlineData("첨부연결", "CREATE PROCEDURE [ORD].[USP_X_SAVE]\n  @P_FILE_GROUP_ID BIGINT\nAS UPDATE [ORD].[TB_X] SET [FILE_GROUP_ID] = @P_FILE_GROUP_ID;")]
    [InlineData("첨부연결", "CREATE PROCEDURE [ORD].[USP_X_SAVE]\n  @P_FILE_GROUP_ID BIGINT\nAS UPDATE [ORD].[TB_X] SET [N] = 1; EXEC [FW].[USP_FILE_GROUP_CONFIRM_EXEC] @P_FILE_GROUP_ID = @P_FILE_GROUP_ID;")]
    [InlineData("비밀값읽기", "SELECT U.[PWD_HASH] FROM [FW].[TB_USER] U;")]
    [InlineData("보안표쓰기", "UPDATE C SET C.[CONFIG_VAL] = 'N' FROM [FW].[TB_CONFIG] C;")]
    [InlineData("로그변경", "DELETE FROM [LOG].[TB_LOGIN_LOG] WHERE [USER_ID] = @U;")]
    [InlineData("보안표쓰기", "DELETE TOP (100) FROM [FW].[TB_USER_SESSION] WHERE [USER_ID] = @T;")]
    [InlineData("동적SQL", "EXEC (@SQL);")]
    public void 빠진검사를_잡는다(string name, string sql)
    {
        var rule = Rules.Single(r => r.Name == name);

        Assert.True(Violates(rule, "ORD.USP_X_SAVE", sql));
        Assert.True(Violates(rule, "ORD.USP_X_SAVE", $"-- SECURITY-OK({name}):\n{sql}")); // 이유 없는 예외는 받지 않는다
        Assert.False(Violates(rule, "ORD.USP_X_SAVE", $"-- SECURITY-OK({name}): 업무 담당과 확인한 이유\n{sql}"));
        Assert.True(Violates(rule, "FW.USP_X_SAVE", $"-- SECURITY-OK({name}): 프레임워크 SP는 주석으로 뺄 수 없다\n{sql}"));
    }

    [Theory]
    [InlineData("권한부여", "SELECT * FROM [FW].[TB_USER_ROLE]; UPDATE [FW].[TB_USER] SET [DEPT_ID] = 1;")]
    [InlineData("권한부여", "-- INSERT INTO [FW].[TB_USER_ROLE]\nSELECT 1; /* DELETE FROM [FW].[TB_ROLE] */")]
    [InlineData("인증정보변경", "UPDATE [FW].[TB_USER] SET [PWD_HASH] = @H; UPDATE [FW].[TB_USER_SESSION] SET [END_DT] = @N;")]
    [InlineData("첨부연결", "  @P_FILE_GROUP_ID BIGINT\nUPDATE [ORD].[TB_X] SET [N] = 1; EXEC [FW].[USP_FILE_GROUP_CONFIRM_EXEC] @P_RECORD_GROUP_ID = @OLD;")]
    [InlineData("동적SQL", "EXEC [LOG].[USP_AUDIT_WRITE] @P_TABLE_NM = 'X';")]
    public void 정상SP는_잡지않는다(string name, string sql) =>
        Assert.False(Violates(Rules.Single(r => r.Name == name), "ORD.USP_X_SAVE", sql));

    private static bool Violates(Rule rule, string name, string sql) =>
        IsUnchecked(rule, sql) && !rule.Exceptions.ContainsKey(name)
        && !(!IsFramework(name) && Regex.IsMatch(sql, $@"^\s*--\s*SECURITY-OK\({Regex.Escape(rule.Name)}\):[ \t]*\S.{{4,}}", RegexOptions.Multiline));

    private static bool IsUnchecked(Rule rule, string sql)
    {
        var code = Comments().Replace(sql, " ");
        return rule.Applies(code) && !rule.Satisfied(code);
    }

    private static bool IsFramework(string name) =>
        name.StartsWith("FW.", StringComparison.Ordinal) || name.StartsWith("LOG.", StringComparison.Ordinal);

    private static bool Has(string sql, string pattern, RegexOptions options = RegexOptions.None) =>
        Regex.IsMatch(sql, pattern, options | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string Top = @"(\s+TOP\s*\([^)]*\))?";

    /// <summary>FW 표에 쓰는지. 표 이름을 바로 쓴 문장과 별칭으로 쓴 문장(<c>UPDATE T ... FROM 표 T</c>)을 모두 본다.</summary>
    private static bool WritesTo(string sql, params string[] tables)
    {
        var table = $@"\[?FW\]?\.\[?({string.Join('|', tables)})\]?(?!\w)";
        return Has(sql, $@"\b(INSERT|UPDATE|MERGE|DELETE){Top}(\s+(INTO|FROM))?\s+{table}")
            || Has(sql, $@"\b(UPDATE|DELETE){Top}\s+(?<a>\w+)\b[^;]*?\b(FROM|JOIN)\s+{table}(\s+WITH\s*\([^)]*\))?\s+(AS\s+)?\k<a>\b");
    }

    private static (string Name, string Sql)[] LoadProcedures()
    {
        var root = Path.Combine(RepoPaths.Root, "db", "Portal.Database");
        var found = Directory.GetDirectories(root)
            .Select(schema => Path.Combine(schema, "StoredProcedures"))
            .Where(Directory.Exists)
            .SelectMany(dir => Directory.GetFiles(dir, "*.sql", SearchOption.AllDirectories)
                .Select(f => ($"{Path.GetFileName(Path.GetDirectoryName(dir))}.{Path.GetFileNameWithoutExtension(f)}", File.ReadAllText(f))))
            .ToArray();
        Assert.True(found.Length > 100, "SP 소스를 찾지 못했습니다"); // 폴더가 바뀌어 아무것도 검사하지 않는 일을 막는다
        return found;
    }

    [GeneratedRegex(@"--[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();
}
