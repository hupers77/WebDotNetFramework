using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Portal.Core.Errors;
using Portal.Infrastructure.Files;
using Portal.Testing;

namespace Portal.UnitTests.Infrastructure;

public sealed class FileServiceTests
{
    private static readonly byte[] PdfBytes = [.. "%PDF-1.7\n"u8, .. new byte[100]];

    private readonly FakeSpExecutor _sp = new();
    private readonly MemoryFileStorage _storage = new();
    private readonly FakePortalConfig _config = new();
    private readonly FileService _service;

    public FileServiceTests()
    {
        _sp.Returns("FW.USP_FILE_SAVE", new FileUploadResult { FileGroupId = 7, FileId = 70 });
        _service = new FileService(_sp, _storage, _config, new FakeTimeProvider(new DateTimeOffset(2026, 10, 22, 0, 0, 0, TimeSpan.Zero)), NullLogger<FileService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private Task<FileUploadResult> UploadAsync(string name, byte[] content, long? groupId = null) =>
        _service.UploadAsync("SYS_CODE_MGT", groupId, name, new MemoryStream(content), Ct);

    [Fact]
    public async Task 정상업로드_GUID경로에저장하고_SP에이름확장자크기해시를넘긴다()
    {
        var result = await UploadAsync(@"C:\Users\kim\견적서.PDF", PdfBytes, 7);

        Assert.Equal((7, 70), (result.FileGroupId, result.FileId));
        var call = _sp.LastCall("FW.USP_FILE_SAVE");
        Assert.Equal("견적서.PDF", call.Parameters["P_ORG_FILE_NM"]);
        Assert.Equal("pdf", call.Parameters["P_FILE_EXT"]);
        Assert.Equal((long)PdfBytes.Length, call.Parameters["P_FILE_SIZE"]);
        Assert.Equal(7L, call.Parameters["P_FILE_GROUP_ID"]);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(PdfBytes)), call.Parameters["P_CONTENT_HASH"]);
        var path = Assert.IsType<string>(call.Parameters["P_STORED_PATH"]);
        Assert.Matches("^2026/10/[0-9a-f]{32}$", path);
        Assert.Equal(PdfBytes, _storage.Files[path]);
        Assert.Equal(FileTypeDetector.Types.Pdf, call.Parameters["P_DETECTED_TYPE_CD"]);
    }

    [Fact]
    public async Task 판정형식을_SP에넘겨_DB가_확장자별허용형식과_비교한다()
    {
        await UploadAsync("보고서.docx", TestFiles.Docx());

        Assert.Equal(FileTypeDetector.Types.Docx, _sp.LastCall("FW.USP_FILE_SAVE").Parameters["P_DETECTED_TYPE_CD"]);
    }

    [Fact]
    public async Task SP가_형식불일치로거부하면_저장한내용을지운다()
    {
        _sp.Throws("FW.USP_FILE_SAVE", new BizException(FileMessageKeys.ContentMismatch));

        var ex = await Assert.ThrowsAsync<BizException>(() => UploadAsync("보고서.docx", TestFiles.Zip(("a.txt", "x"u8.ToArray()))));

        Assert.Equal(FileMessageKeys.ContentMismatch, ex.MessageKey);
        Assert.Empty(_storage.Files);
    }

    [Theory]
    [InlineData("메모.txt", "<html><body>x</body></html>")]
    [InlineData("data.csv", "a,b\n<script>alert(1)</script>")]
    public async Task HTML_스크립트가든_텍스트는_거부한다(string name, string text)
    {
        var ex = await Assert.ThrowsAsync<BizException>(() => UploadAsync(name, Encoding.UTF8.GetBytes(text)));

        Assert.Equal(FileMessageKeys.ContentMismatch, ex.MessageKey);
        Assert.Empty(_storage.Files);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == "FW.USP_FILE_SAVE");
    }

    [Fact]
    public async Task 실행파일이든_ZIP은_거부한다()
    {
        var ex = await Assert.ThrowsAsync<BizException>(() => UploadAsync("자료.zip", TestFiles.Zip(("tool.exe", "MZ"u8.ToArray()))));

        Assert.Equal(FileMessageKeys.ContentMismatch, ex.MessageKey);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task 다운로드_저장된내용이_바뀌었으면_내려주지않는다()
    {
        _storage.Files["2026/10/bad"] = PdfBytes;

        var ex = await Assert.ThrowsAsync<BizException>(() => _service.OpenDownloadAsync(new StoredFileDto { FileId = 71, StoredPath = "2026/10/bad", ContentHash = Sha([1, 2, 3]) }, Ct));
        var inline = await Assert.ThrowsAsync<BizException>(() => _service.OpenInlineAsync(new StoredFileDto { FileId = 71, StoredPath = "2026/10/bad", ContentHash = Sha([1, 2, 3]) }, Ct));

        Assert.Equal(FileMessageKeys.IntegrityFailed, ex.MessageKey);
        Assert.Equal(FileMessageKeys.IntegrityFailed, inline.MessageKey);
        Assert.DoesNotContain(_sp.Calls, c => c.SpName == "FW.USP_FILE_DOWNLOAD_EXEC");
    }

    [Fact]
    public async Task 다운로드_해시확인을끄면_비교하지않는다()
    {
        _config.Set("FILE.VERIFY_HASH", "N");
        _storage.Files["2026/10/bad"] = PdfBytes;

        await using var stream = await _service.OpenDownloadAsync(new StoredFileDto { FileId = 72, StoredPath = "2026/10/bad", ContentHash = Sha([1, 2, 3]) }, Ct);

        Assert.Equal(PdfBytes.Length, stream.Length);
    }

    [Fact]
    public async Task ZIP다운로드_한파일이라도_바뀌었으면_내려주지않는다()
    {
        _storage.Files["p/1"] = PdfBytes;
        _sp.Returns("FW.USP_FILE_GET", _ => new StoredFileDto { FileId = 1, OrgFileNm = "a.pdf", StoredPath = "p/1", ContentHash = Sha([9]) });
        var list = new FileListResult(new FileGroupDto { FileGroupId = 7 }, [new FileItemDto { FileId = 1 }]);

        var ex = await Assert.ThrowsAsync<BizException>(() => _service.OpenZipAsync(list, Ct));

        Assert.Equal(FileMessageKeys.IntegrityFailed, ex.MessageKey);
    }

    [Theory]
    [InlineData("setup.exe")]
    [InlineData("page.HTML")]
    [InlineData("logo.svg")]
    [InlineData("run.js")]
    [InlineData("page.mhtml")]
    [InlineData("help.chm")]
    [InlineData("disk.iso")]
    [InlineData("noext")]
    [InlineData(".pdf")]
    public async Task 실행스크립트형식과확장자없는파일_거부_저장하지않는다(string name)
    {
        var ex = await Assert.ThrowsAsync<BizException>(() => UploadAsync(name, PdfBytes));

        Assert.Equal(FileMessageKeys.ExtDenied, ex.MessageKey);
        Assert.Empty(_storage.Files);
        Assert.Empty(_sp.Calls);
    }

    [Theory]
    [InlineData("a.pdf", "MZ\u0090\u0000")]
    [InlineData("a.xlsx", "%PDF-1.7")]
    [InlineData("a.png", "GIF89a")]
    [InlineData("a.txt", "abc\u0000def")]
    [InlineData("a.csv", "#!/bin/sh")]
    [InlineData("a.dat", "\u007fELF")]
    public async Task 내용이확장자와다르면_거부(string name, string content)
    {
        var ex = await Assert.ThrowsAsync<BizException>(() => UploadAsync(name, Encoding.Latin1.GetBytes(content)));

        Assert.Equal(FileMessageKeys.ContentMismatch, ex.MessageKey);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task 빈파일_거부()
    {
        var ex = await Assert.ThrowsAsync<BizException>(() => UploadAsync("a.pdf", []));

        Assert.Equal(FileMessageKeys.Empty, ex.MessageKey);
    }

    [Fact]
    public async Task 설정크기초과_쓰던파일을지우고_한도MB를알린다()
    {
        _config.Set("FILE.MAX_SIZE_MB", "1");
        var big = new byte[(1024 * 1024) + 1];
        PdfBytes.CopyTo(big, 0);

        var ex = await Assert.ThrowsAsync<BizException>(() => UploadAsync("big.pdf", big));

        Assert.Equal(FileMessageKeys.TooLarge, ex.MessageKey);
        Assert.Equal([1L], ex.Args);
        Assert.Empty(_storage.Files);
        Assert.Empty(_sp.Calls);
    }

    [Fact]
    public async Task SP가거부하면_저장한파일을지운다()
    {
        _sp.Throws("FW.USP_FILE_SAVE", new BizException(FileMessageKeys.CountExceeded));

        var ex = await Assert.ThrowsAsync<BizException>(() => UploadAsync("a.pdf", PdfBytes));

        Assert.Equal(FileMessageKeys.CountExceeded, ex.MessageKey);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task 다운로드_횟수를올리고내용을연다()
    {
        _storage.Files["2026/10/abc"] = PdfBytes;

        await using var stream = await _service.OpenDownloadAsync(new StoredFileDto { FileId = 70, StoredPath = "2026/10/abc", ContentHash = Sha(PdfBytes) }, Ct);

        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Ct);
        Assert.Equal(PdfBytes, copy.ToArray());
        Assert.Equal(70L, _sp.LastCall("FW.USP_FILE_DOWNLOAD_EXEC").Parameters["P_FILE_ID"]);
    }

    [Fact]
    public async Task ZIP_묶음의파일을모두담고_같은이름은번호를붙이고_횟수를올린다()
    {
        _storage.Files["p/1"] = PdfBytes;
        _storage.Files["p/2"] = [1, 2, 3];
        _storage.Files["p/3"] = [4, 5];
        var names = new Dictionary<long, (string Name, string Path)> { [1] = ("a.pdf", "p/1"), [2] = ("a.pdf", "p/2"), [3] = ("메모.txt", "p/3") };
        _sp.Returns("FW.USP_FILE_GET", p => names.TryGetValue((long)p["P_FILE_ID"]!, out var f)
            ? new StoredFileDto { FileId = (long)p["P_FILE_ID"]!, OrgFileNm = f.Name, StoredPath = f.Path, ContentHash = Sha(_storage.Files[f.Path]) }
            : null);
        var list = new FileListResult(new FileGroupDto { FileGroupId = 7 }, [.. names.Keys.Select(id => new FileItemDto { FileId = id })]);

        await using var zip = await _service.OpenZipAsync(list, Ct);

        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        Assert.Equal(["a.pdf", "a (2).pdf", "메모.txt"], archive.Entries.Select(e => e.FullName));
        await using (var entry = archive.GetEntry("a (2).pdf")!.Open())
        using (var copy = new MemoryStream())
        {
            await entry.CopyToAsync(copy, Ct);
            Assert.Equal([1, 2, 3], copy.ToArray());
        }

        Assert.Equal(3, _sp.Calls.Count(c => c.SpName == "FW.USP_FILE_DOWNLOAD_EXEC"));
    }

    [Fact]
    public void ZIP이름_확장자없는이름도겹치지않게()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(["README", "readme (2)", "README (3)"], new[] { "README", "readme", "README" }.Select(n => FileService.UniqueName(n, used)));
    }

    [Theory]
    [InlineData("../../web.config", "web.config")]
    [InlineData("a/b\\c.pdf", "c.pdf")]
    [InlineData(" 보고서\u0000\u0007.pdf. ", "보고서.pdf")]
    public void 파일이름_경로와제어문자를뗀다(string input, string expected) =>
        Assert.Equal(expected, FileService.CleanName(input));

    [Fact]
    public void 긴파일이름_확장자를살려200자로자른다()
    {
        var name = FileService.CleanName(new string('가', 300) + ".xlsx");

        Assert.Equal(200, name.Length);
        Assert.EndsWith(".xlsx", name, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("2026/../../outside")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    public void 로컬저장소_루트밖경로는거부(string storedPath)
    {
        var storage = NewLocalStorage(out _);

        Assert.Throws<ArgumentException>(() => storage.Resolve(storedPath));
    }

    [Fact]
    public async Task 로컬저장소_쓰고읽고지운다_같은경로에두번쓸수없다()
    {
        var storage = NewLocalStorage(out var root);
        try
        {
            await storage.WriteAsync("2026/10/abc", new MemoryStream(PdfBytes), Ct);
            await using (var read = storage.OpenRead("2026/10/abc"))
            {
                Assert.Equal(PdfBytes.Length, read.Length);
            }

            await Assert.ThrowsAsync<IOException>(() => storage.WriteAsync("2026/10/abc", new MemoryStream(PdfBytes), Ct));
            storage.Delete("2026/10/abc");
            Assert.False(File.Exists(Path.Combine(root, "2026", "10", "abc")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static LocalFileStorage NewLocalStorage(out string root)
    {
        root = Path.Combine(Path.GetTempPath(), "portal-files-" + Guid.NewGuid().ToString("N"));
        return new LocalFileStorage(Options.Create(new FileStorageOptions { StorageRoot = root }), new TestHostEnvironment());
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";

        public string ApplicationName { get; set; } = "Portal";

        public string ContentRootPath { get; set; } = Path.GetTempPath();

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
