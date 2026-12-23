using Portal.Core.Errors;
using Portal.Infrastructure.Files;
using Portal.IntegrationTests.Infrastructure;

namespace Portal.IntegrationTests.Fw;

/// <summary>첨부 SP: 묶음 생성·추가, 확장자·크기·개수 제한, 협력사 회사 격리와 공유 묶음, 다운로드 횟수, 삭제, 확정.</summary>
/// <remarks>SP 오류는 테스트 트랜잭션도 롤백하므로 오류 확인은 각 테스트의 마지막 호출로 둔다.</remarks>
[Collection(DbTests.Name)]
[Trait("Category", "Integration")]
public sealed class FileSpTests(DbFixture fixture)
{
    private const string Program = "SYS_CODE_MGT";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<FileUploadResult?> SaveAsync(
        TestDb db, long? groupId = null, string ext = "pdf", long size = 1000, string program = Program, string? detected = null, string? name = null) =>
        db.Sp.QuerySingleAsync<FileUploadResult>("FW.USP_FILE_SAVE", new
        {
            P_FILE_GROUP_ID = groupId,
            P_PROGRAM_ID = program,
            P_ORG_FILE_NM = name ?? "견적서." + ext,
            P_FILE_EXT = ext,
            P_FILE_SIZE = size,
            P_STORED_PATH = $"2026/10/{Guid.NewGuid():N}",
            P_CONTENT_HASH = new string('a', 64),
            P_DETECTED_TYPE_CD = detected ?? (ext is "jpg" or "jpeg" ? "JPEG" : ext is "txt" or "csv" ? "TEXT" : ext.ToUpperInvariant()),
        }, Ct);

    private static Task<FileListResult?> ListAsync(TestDb db, long groupId) =>
        db.Sp.QueryMultipleAsync("FW.USP_FILE_GET_LIST", new { P_FILE_GROUP_ID = groupId }, async r =>
        {
            var group = await r.ReadSingleAsync<FileGroupDto>(Ct);
            var files = await r.ReadAsync<FileItemDto>(Ct);
            return group is null ? null : new FileListResult(group, files);
        }, Ct);

    private static Task<StoredFileDto?> GetAsync(TestDb db, long fileId) =>
        db.Sp.QuerySingleAsync<StoredFileDto>("FW.USP_FILE_GET", new { P_FILE_ID = fileId }, Ct);

    /// <summary>협력사 두 곳과 각 회사 사용자를 만든다.</summary>
    private static async Task SeedPartnersAsync(TestDb db)
    {
        await db.SeedCompanyAsync("P9001");
        await db.SeedCompanyAsync("P9002");
        await db.SeedUserAsync("p1.user", "P9001", "PARTNER", roles: ["PARTNER_USER"]);
        await db.SeedUserAsync("p2.user", "P9002", "PARTNER", roles: ["PARTNER_USER"]);
    }

    [Fact]
    public async Task 새묶음_올린사용자회사의임시묶음_추가하면같은묶음()
    {
        await using var db = await fixture.BeginAsync();

        var first = await SaveAsync(db);
        var second = await SaveAsync(db, first!.FileGroupId, "xlsx");

        Assert.Equal(first.FileGroupId, second!.FileGroupId);
        var list = await ListAsync(db, first.FileGroupId);
        Assert.NotNull(list);
        Assert.Equal((Program, "HQ", "N", "N"), (list.Group.ProgramId, list.Group.CompanyCd, list.Group.ShareYn, list.Group.ConfirmYn));
        Assert.Equal([first.FileId, second.FileId], list.Files.Select(f => f.FileId));
        Assert.Equal(["pdf", "xlsx"], list.Files.Select(f => f.FileExt));
    }

    [Fact]
    public async Task 판정형식이_DB에남는다()
    {
        await using var db = await fixture.BeginAsync();

        var saved = await SaveAsync(db, ext: "xlsx", detected: "OOXML_ENC");

        Assert.Equal("OOXML_ENC", await db.ScalarAsync<string>("SELECT DETECTED_TYPE_CD FROM FW.TB_FILE WHERE FILE_ID = @F", ("@F", saved!.FileId)));
    }

    [Theory]
    [InlineData("docx", "ZIP")]      // ZIP을 docx로 이름만 바꿈
    [InlineData("docx", "DOCM")]     // 매크로 문서를 docx로
    [InlineData("hwp", "XLS")]       // 같은 OLE 계열끼리
    [InlineData("txt", "MARKUP")]    // HTML을 txt로
    [InlineData("pdf", "EXE")]
    [InlineData("pdf", "")]
    public async Task 판정형식이_확장자의_허용형식이아니면_거부(string ext, string detected)
    {
        await using var db = await fixture.BeginAsync();

        var ex = await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, ext: ext, detected: detected));

        Assert.Equal(FileMessageKeys.ContentMismatch, ex.MessageKey);
    }

    [Fact]
    public async Task 이름의확장자와_FILE_EXT가다르면_거부()
    {
        await using var db = await fixture.BeginAsync();

        var ex = await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, ext: "pdf", name: "견적서.exe"));

        Assert.Equal(FileMessageKeys.ContentMismatch, ex.MessageKey);
    }

    [Fact]
    public async Task 허용형식을_비우거나_ANY면_실행파일_HTML만막는다()
    {
        await using var db = await fixture.BeginAsync();
        await db.ExecAsync("UPDATE FW.TB_CODE SET ATTR1 = NULL WHERE GROUP_CD = 'FILE_EXT' AND CODE = 'zip'");
        await db.ExecAsync("UPDATE FW.TB_CODE SET ATTR1 = N'ANY' WHERE GROUP_CD = 'FILE_EXT' AND CODE = 'csv'");

        Assert.NotNull(await SaveAsync(db, ext: "zip", detected: "BIN"));
        Assert.NotNull(await SaveAsync(db, ext: "csv", detected: "BIN"));
        var ex = await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, ext: "csv", detected: "MARKUP"));
        Assert.Equal(FileMessageKeys.ContentMismatch, ex.MessageKey);
    }

    [Fact]
    public async Task 초기데이터_확장자별_허용형식()
    {
        await using var db = await fixture.BeginAsync();

        Assert.Equal("DOCX,OOXML_ENC", await db.ScalarAsync<string>("SELECT ATTR1 FROM FW.TB_CODE WHERE GROUP_CD = 'FILE_EXT' AND CODE = 'docx'"));
        Assert.Equal("HWP", await db.ScalarAsync<string>("SELECT ATTR1 FROM FW.TB_CODE WHERE GROUP_CD = 'FILE_EXT' AND CODE = 'hwp'"));
        Assert.Equal(0, await db.ScalarAsync<int>("SELECT COUNT(*) FROM FW.TB_CODE WHERE GROUP_CD = 'FILE_EXT' AND ATTR1 IS NULL"));
    }

    [Fact]
    public async Task 표제약_이름과확장자가_어긋나면_직접넣어도_거부()
    {
        await using var db = await fixture.BeginAsync();
        var saved = await SaveAsync(db);

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => db.ExecAsync("UPDATE FW.TB_FILE SET ORG_FILE_NM = N'견적서.exe' WHERE FILE_ID = @F", ("@F", saved!.FileId)));

        Assert.Contains("CK_TB_FILE_EXT_MATCH", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 공통코드에없는확장자_거부()
    {
        await using var db = await fixture.BeginAsync();

        var ex = await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, ext: "exe"));

        Assert.Equal(FileMessageKeys.ExtDenied, ex.MessageKey);
    }

    [Fact]
    public async Task 사용안함으로바꾼확장자_거부()
    {
        await using var db = await fixture.BeginAsync();
        await db.ExecAsync("UPDATE FW.TB_CODE SET USE_YN = 'N' WHERE GROUP_CD = 'FILE_EXT' AND CODE = 'zip'");

        var ex = await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, ext: "zip"));

        Assert.Equal(FileMessageKeys.ExtDenied, ex.MessageKey);
    }

    [Fact]
    public async Task 설정크기초과_거부()
    {
        await using var db = await fixture.BeginAsync();
        var maxMb = await db.ScalarAsync<long>("SELECT CAST(CONFIG_VAL AS BIGINT) FROM FW.TB_CONFIG WHERE CONFIG_KEY = 'FILE.MAX_SIZE_MB'");

        var ex = await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, size: (maxMb * 1048576) + 1));

        Assert.Equal(FileMessageKeys.TooLarge, ex.MessageKey);
    }

    [Fact]
    public async Task 설정개수초과_거부()
    {
        await using var db = await fixture.BeginAsync();
        await db.ExecAsync("UPDATE FW.TB_CONFIG SET CONFIG_VAL = N'2' WHERE CONFIG_KEY = 'FILE.MAX_COUNT'");
        var first = await SaveAsync(db);
        await SaveAsync(db, first!.FileGroupId);

        var ex = await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, first.FileGroupId));

        Assert.Equal(FileMessageKeys.CountExceeded, ex.MessageKey);
    }

    [Fact]
    public async Task 다른프로그램묶음에추가_없는것으로응답()
    {
        await using var db = await fixture.BeginAsync();
        var first = await SaveAsync(db);

        var ex = await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, first!.FileGroupId, program: "SYS_CONFIG_MGT"));

        Assert.Equal("MSG.NOT_FOUND", ex.MessageKey);
    }

    [Fact]
    public async Task 협력사_다른회사묶음은목록과파일이보이지않는다_본사는보인다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedPartnersAsync(db);
        db.AsUser("p1.user", "P9001", "PARTNER");
        var saved = await SaveAsync(db);
        Assert.Equal("P9001", (await ListAsync(db, saved!.FileGroupId))!.Group.CompanyCd);

        db.AsUser("p2.user", "P9002", "PARTNER");
        Assert.Null(await ListAsync(db, saved.FileGroupId));
        Assert.Null(await GetAsync(db, saved.FileId));

        db.AsUser("it.admin", "HQ", "EMP");
        Assert.NotNull(await ListAsync(db, saved.FileGroupId));
        Assert.NotNull(await GetAsync(db, saved.FileId));
    }

    [Fact]
    public async Task 협력사_다른회사묶음에추가할수없다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedPartnersAsync(db);
        db.AsUser("p1.user", "P9001", "PARTNER");
        var saved = await SaveAsync(db);

        db.AsUser("p2.user", "P9002", "PARTNER");
        var ex = await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, saved!.FileGroupId));

        Assert.Equal("MSG.NOT_FOUND", ex.MessageKey);
    }

    [Fact]
    public async Task 공유묶음_다른회사협력사도받지만_지울수는없다()
    {
        await using var db = await fixture.BeginAsync();
        await SeedPartnersAsync(db);
        var saved = await SaveAsync(db);
        await db.Sp.ExecuteAsync("FW.USP_FILE_GROUP_CONFIRM_EXEC", new { P_FILE_GROUP_ID = saved!.FileGroupId, P_PROGRAM_ID = Program, P_SHARE_YN = "Y" }, Ct);

        db.AsUser("p2.user", "P9002", "PARTNER");
        var list = await ListAsync(db, saved.FileGroupId);
        Assert.Equal(("Y", "Y"), (list!.Group.ShareYn, list.Group.ConfirmYn));
        Assert.NotNull(await GetAsync(db, saved.FileId));

        var ex = await Assert.ThrowsAsync<BizException>(() => db.Sp.ExecuteAsync("FW.USP_FILE_DEL", new { P_FILE_ID = saved.FileId }, Ct));
        Assert.Equal("MSG.NOT_FOUND", ex.MessageKey);
    }

    [Fact]
    public async Task 다운로드횟수증가_삭제하면목록과단건에서빠진다()
    {
        await using var db = await fixture.BeginAsync();
        var saved = await SaveAsync(db);

        await db.Sp.ExecuteAsync("FW.USP_FILE_DOWNLOAD_EXEC", new { P_FILE_ID = saved!.FileId }, Ct);
        await db.Sp.ExecuteAsync("FW.USP_FILE_DOWNLOAD_EXEC", new { P_FILE_ID = saved.FileId }, Ct);
        Assert.Equal(2, (await ListAsync(db, saved.FileGroupId))!.Files.Single().DownCnt);
        Assert.Equal(saved.FileGroupId, (await GetAsync(db, saved.FileId))!.FileGroupId);

        await db.Sp.ExecuteAsync("FW.USP_FILE_DEL", new { P_FILE_ID = saved.FileId }, Ct);

        Assert.Empty((await ListAsync(db, saved.FileGroupId))!.Files);
        Assert.Null(await GetAsync(db, saved.FileId));
        Assert.Equal("Y", await db.ScalarAsync<string>("SELECT DEL_YN FROM FW.TB_FILE WHERE FILE_ID = @F", ("@F", saved.FileId)));
    }

    [Fact]
    public async Task 확정_다른프로그램이면거부()
    {
        await using var db = await fixture.BeginAsync();
        var saved = await SaveAsync(db);

        var ex = await Assert.ThrowsAsync<BizException>(() =>
            db.Sp.ExecuteAsync("FW.USP_FILE_GROUP_CONFIRM_EXEC", new { P_FILE_GROUP_ID = saved!.FileGroupId, P_PROGRAM_ID = "SYS_CONFIG_MGT" }, Ct));

        Assert.Equal("MSG.NOT_FOUND", ex.MessageKey);
    }

    [Fact]
    public async Task 임시첨부는_사용자별_한도까지만()
    {
        await using var db = await fixture.BeginAsync();
        await db.ExecAsync("UPDATE FW.TB_CONFIG SET CONFIG_VAL = '2' WHERE CONFIG_KEY = 'FILE.TEMP_MAX_COUNT'");
        var first = await SaveAsync(db);
        await SaveAsync(db);
        await ConfirmAsync(db, first!.FileGroupId, recordGroupId: 0); // 저장이 끝난 첨부는 세지 않는다
        await SaveAsync(db);

        Assert.Equal(FileMessageKeys.TempExceeded, (await Assert.ThrowsAsync<BizException>(() => SaveAsync(db))).MessageKey);
    }

    [Fact]
    public async Task 임시첨부_크기합도_센다()
    {
        await using var db = await fixture.BeginAsync();
        await db.ExecAsync("UPDATE FW.TB_CONFIG SET CONFIG_VAL = '1' WHERE CONFIG_KEY = 'FILE.TEMP_MAX_MB'");
        await SaveAsync(db, size: 1_000_000);

        Assert.Equal(FileMessageKeys.TempExceeded, (await Assert.ThrowsAsync<BizException>(() => SaveAsync(db, size: 100_000))).MessageKey);
    }

    [Fact]
    public async Task 남의임시묶음은_확정할수없다()
    {
        await using var db = await fixture.BeginAsync();
        var saved = await SaveAsync(db);
        await db.SeedUserAsync("it.other", "HQ", "EMP", roles: ["PORTAL_ADMIN"]);
        db.AsUser("it.other", "HQ", "EMP");

        Assert.Equal("MSG.NOT_FOUND", (await Assert.ThrowsAsync<BizException>(() => ConfirmAsync(db, saved!.FileGroupId, null))).MessageKey);
    }

    [Fact]
    public async Task 다른기록의묶음은_기록묶음을_넘기면_거절된다()
    {
        await using var db = await fixture.BeginAsync();
        var saved = await SaveAsync(db);
        await ConfirmAsync(db, saved!.FileGroupId, 0);
        await ConfirmAsync(db, saved.FileGroupId, saved.FileGroupId); // 자기 기록을 다시 저장

        Assert.Equal("MSG.NOT_FOUND", (await Assert.ThrowsAsync<BizException>(() => ConfirmAsync(db, saved.FileGroupId, 0))).MessageKey);
    }

    private static Task<Portal.Data.SaveResult> ConfirmAsync(TestDb db, long groupId, long? recordGroupId) =>
        db.Sp.ExecuteAsync("FW.USP_FILE_GROUP_CONFIRM_EXEC", new { P_FILE_GROUP_ID = groupId, P_PROGRAM_ID = Program, P_SHARE_YN = "N", P_RECORD_GROUP_ID = recordGroupId }, Ct);
}
