using System.Text;
using Portal.Infrastructure.Files;
using Portal.Testing;
using T = Portal.Infrastructure.Files.FileTypeDetector.Types;

namespace Portal.UnitTests.Infrastructure;

/// <summary>내용 기반 형식 판정 (fw-v1.16.0). 이름의 확장자는 보지 않는다.</summary>
public sealed class FileTypeDetectorTests
{
    private static readonly FileTypeDetector.ZipLimits Limits = new(10000, 1024L * 1024 * 1024, InspectZip: true);

    private static FileTypeDetector.Result Detect(byte[] bytes, FileTypeDetector.ZipLimits? limits = null) =>
        FileTypeDetector.Detect(new MemoryStream(bytes), limits ?? Limits);

    public static TheoryData<string, byte[]> Samples => new()
    {
        { T.Pdf, [.. "%PDF-1.7\n"u8, .. new byte[20]] },
        { T.Jpeg, [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[20]] },
        { T.Png, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[20]] },
        { T.Gif, [.. "GIF89a"u8, .. new byte[20]] },
        { T.Docx, TestFiles.Docx() },
        { T.Xlsx, TestFiles.Xlsx() },
        { T.Pptx, TestFiles.Pptx() },
        { T.Docm, TestFiles.Docm() },
        { T.Hwpx, TestFiles.Hwpx() },
        { T.Zip, TestFiles.Zip(("a.txt", "x"u8.ToArray()), ("b/c.pdf", "y"u8.ToArray())) },
        { T.Doc, TestFiles.Cfb("WordDocument", "1Table") },
        { T.Xls, TestFiles.Cfb("Workbook") },
        { T.Xls, TestFiles.Cfb("Book") },
        { T.Ppt, TestFiles.Cfb("PowerPoint Document") },
        { T.Hwp, TestFiles.Cfb("FileHeader", "\u0005HwpSummaryInformation", "BodyText") },
        { T.OoxmlEncrypted, TestFiles.Cfb("EncryptionInfo", "EncryptedPackage") },
        { T.Ole, TestFiles.Cfb("Something") },
        { T.Hwp, [.. "HWP Document File V3.00"u8, .. new byte[20]] },
        { T.Text, Encoding.UTF8.GetBytes("이름,금액\n홍길동,1000\n") },
        { T.Text, [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("a\tb\r\n1\t2")] },
        { T.Text, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("a,b")] },
        { T.Markup, Encoding.UTF8.GetBytes("  <!DOCTYPE html><p>x</p>") },
        { T.Markup, Encoding.UTF8.GetBytes("<svg onload=alert(1)>") },
        { T.Markup, Encoding.UTF8.GetBytes("a,b\n1,<script>alert(1)</script>") },
        { T.Executable, [.. "MZ"u8, .. new byte[50]] },
        { T.Executable, [0x7F, 0x45, 0x4C, 0x46, .. new byte[50]] },
        { T.Executable, Encoding.ASCII.GetBytes("#!/bin/sh\nrm -rf /") },
        { T.Binary, [1, 2, 0, 3] },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void 내용으로_형식을_판정한다(string expected, byte[] bytes)
    {
        var result = Detect(bytes);

        Assert.Equal(expected, result.TypeCd);
        Assert.False(result.Rejected);
    }

    [Fact]
    public void ZIP을_docx로바꿔도_ZIP으로_판정한다()
    {
        // 확장자만 바꾼 변조: 이름이 무엇이든 내용은 ZIP
        Assert.Equal(T.Zip, Detect(TestFiles.Zip(("[not content types].xml", "x"u8.ToArray()))).TypeCd);
    }

    [Theory]
    [InlineData("tool.exe")]
    [InlineData("sub/run.bat")]
    [InlineData("page.html")]
    public void 일반ZIP안의_차단확장자는_거부한다(string entry)
    {
        var result = Detect(TestFiles.Zip(("ok.txt", "x"u8.ToArray()), (entry, "x"u8.ToArray())));

        Assert.True(result.Rejected);
        Assert.False(Detect(TestFiles.Zip((entry, "x"u8.ToArray())), Limits with { InspectZip = false }).Rejected);
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("C:/x.txt")]
    [InlineData("a/../../b.txt")]
    public void 경로조작_항목은_거부한다(string entry) =>
        Assert.True(Detect(TestFiles.Zip((entry, "x"u8.ToArray()))).Rejected);

    [Fact]
    public void ZIP_항목수와_풀었을때크기_한도를넘으면_거부한다()
    {
        var bytes = TestFiles.Zip(("a.txt", new byte[5000]), ("b.txt", new byte[5000]));

        Assert.True(Detect(bytes, Limits with { MaxEntries = 1 }).Rejected);
        Assert.True(Detect(bytes, Limits with { MaxUncompressedBytes = 9000 }).Rejected);
        Assert.False(Detect(bytes).Rejected);
    }

    [Fact]
    public void 깨진ZIP_깨진복합문서는_알수없는이진으로()
    {
        byte[] brokenZip = [0x50, 0x4B, 0x03, 0x04, .. new byte[40]];
        var brokenCfb = TestFiles.Cfb("WordDocument");
        brokenCfb[48] = 0x7F; // 디렉터리 섹터가 파일 밖

        Assert.True(Detect(brokenZip).Rejected);
        Assert.Equal(T.Binary, Detect(brokenCfb).TypeCd);
    }

    [Fact]
    public void 복합문서_섹터연결이_순환하면_알수없는이진으로()
    {
        var cfb = TestFiles.Cfb("WordDocument");
        BitConverter.TryWriteBytes(cfb.AsSpan(512 + 4), 1u); // 디렉터리 섹터 1 → 1 (순환)

        Assert.Equal(T.Binary, Detect(cfb).TypeCd);
    }
}
