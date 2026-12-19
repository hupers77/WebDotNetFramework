using System.IO.Compression;
using System.Text;

namespace Portal.Testing;

/// <summary>첨부 형식 판정 테스트용 최소 파일 (ZIP 계열, 복합 문서).</summary>
public static class TestFiles
{
    private const string WordMain = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
    private const string ExcelMain = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const string PowerPointMain = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string WordMacroMain = "application/vnd.ms-word.document.macroEnabled.main+xml";

    /// <summary>항목을 담은 ZIP.</summary>
    public static byte[] Zip(params (string Name, byte[] Content)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(content);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>주 문서 형식이 <paramref name="mainContentType"/>인 OOXML.</summary>
    public static byte[] Ooxml(string mainContentType, string mainPart) => Zip(
        ("[Content_Types].xml", Encoding.UTF8.GetBytes(
            $"""<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/xml"/><Override PartName="/{mainPart}" ContentType="{mainContentType}"/></Types>""")),
        (mainPart, "<x/>"u8.ToArray()));

    /// <summary>Word 문서(docx).</summary>
    public static byte[] Docx() => Ooxml(WordMain, "word/document.xml");

    /// <summary>Excel 통합 문서(xlsx).</summary>
    public static byte[] Xlsx() => Ooxml(ExcelMain, "xl/workbook.xml");

    /// <summary>PowerPoint(pptx).</summary>
    public static byte[] Pptx() => Ooxml(PowerPointMain, "ppt/presentation.xml");

    /// <summary>매크로가 든 Word 문서(docm).</summary>
    public static byte[] Docm() => Ooxml(WordMacroMain, "word/document.xml");

    /// <summary>한글 문서(hwpx).</summary>
    public static byte[] Hwpx() => Zip(("mimetype", "application/hwp+zip"u8.ToArray()), ("Contents/section0.xml", "<x/>"u8.ToArray()));

    /// <summary>스트림 이름이 <paramref name="streams"/>인 최소 복합 문서(CFB v3, 512바이트 섹터, 스트림 3개까지).</summary>
    public static byte[] Cfb(params string[] streams)
    {
        if (streams.Length > 3)
        {
            throw new ArgumentException("스트림은 3개까지", nameof(streams));
        }

        var file = new byte[512 * 3];
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(file, 0);
        Put16(file, 24, 0x3E);
        Put16(file, 26, 3);
        Put16(file, 28, 0xFFFE);
        Put16(file, 30, 9);
        Put16(file, 32, 6);
        Put32(file, 44, 1);          // FAT 섹터 수
        Put32(file, 48, 1);          // 디렉터리 첫 섹터
        Put32(file, 56, 4096);
        Put32(file, 60, 0xFFFFFFFE);
        Put32(file, 68, 0xFFFFFFFE);
        Put32(file, 76, 0);          // DIFAT[0] = FAT는 섹터 0
        for (var i = 1; i < 109; i++)
        {
            Put32(file, 76 + (i * 4), 0xFFFFFFFF);
        }

        // 섹터 0: FAT
        var fat = 512;
        Put32(file, fat, 0xFFFFFFFD);
        Put32(file, fat + 4, 0xFFFFFFFE);
        for (var i = 2; i < 128; i++)
        {
            Put32(file, fat + (i * 4), 0xFFFFFFFF);
        }

        // 섹터 1: 디렉터리
        var dir = 1024;
        Entry(file, dir, "Root Entry", 5);
        for (var i = 0; i < streams.Length; i++)
        {
            Entry(file, dir + ((i + 1) * 128), streams[i], 2);
        }

        return file;
    }

    private static void Entry(byte[] file, int offset, string name, byte type)
    {
        var bytes = Encoding.Unicode.GetBytes(name);
        bytes.CopyTo(file, offset);
        Put16(file, offset + 64, bytes.Length + 2);
        file[offset + 66] = type;
    }

    private static void Put16(byte[] b, int at, int v) => BitConverter.TryWriteBytes(b.AsSpan(at), (ushort)v);

    private static void Put32(byte[] b, int at, uint v) => BitConverter.TryWriteBytes(b.AsSpan(at), v);
}
