using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Portal.Infrastructure.Files;

/// <summary>
/// 파일 내용으로 실제 형식을 판정한다 (fw-v1.16.0). 이름의 확장자는 보지 않는다.
/// 같은 머리말을 쓰는 형식도 구분한다: ZIP 계열은 <c>[Content_Types].xml</c>·<c>mimetype</c>으로 DOCX/XLSX/PPTX/HWPX/ZIP,
/// OLE(복합 문서) 계열은 디렉터리의 스트림 이름으로 DOC/XLS/PPT/HWP. 외부 패키지 없이 BCL만 쓴다.
/// 판정한 형식은 <c>USP_FILE_SAVE</c>가 공통코드 <c>FILE_EXT.ATTR1</c>(확장자별 허용 형식)과 비교하고 <c>TB_FILE.DETECTED_TYPE_CD</c>에 남는다.
/// </summary>
public static class FileTypeDetector
{
    /// <summary>판정 결과 형식 코드 (<c>TB_FILE.DETECTED_TYPE_CD</c>, 공통코드 <c>FILE_EXT.ATTR1</c>에 쓰는 값).</summary>
    public static class Types
    {
        /// <summary>PDF.</summary>
        public const string Pdf = "PDF";
        /// <summary>JPEG 사진.</summary>
        public const string Jpeg = "JPEG";
        /// <summary>PNG 사진.</summary>
        public const string Png = "PNG";
        /// <summary>GIF 사진.</summary>
        public const string Gif = "GIF";
        /// <summary>Word 문서(docx).</summary>
        public const string Docx = "DOCX";
        /// <summary>Excel 통합 문서(xlsx).</summary>
        public const string Xlsx = "XLSX";
        /// <summary>PowerPoint 프레젠테이션(pptx).</summary>
        public const string Pptx = "PPTX";
        /// <summary>매크로가 든 Word 문서(docm).</summary>
        public const string Docm = "DOCM";
        /// <summary>매크로가 든 Excel 문서(xlsm).</summary>
        public const string Xlsm = "XLSM";
        /// <summary>매크로가 든 PowerPoint 문서(pptm).</summary>
        public const string Pptm = "PPTM";
        /// <summary>그 밖의 OOXML(서식 파일 등).</summary>
        public const string Ooxml = "OOXML";
        /// <summary>한글 문서(hwpx).</summary>
        public const string Hwpx = "HWPX";
        /// <summary>일반 ZIP.</summary>
        public const string Zip = "ZIP";
        /// <summary>Word 97-2003 문서(doc).</summary>
        public const string Doc = "DOC";
        /// <summary>Excel 97-2003 문서(xls).</summary>
        public const string Xls = "XLS";
        /// <summary>PowerPoint 97-2003 문서(ppt).</summary>
        public const string Ppt = "PPT";
        /// <summary>한글 문서(hwp).</summary>
        public const string Hwp = "HWP";
        /// <summary>비밀번호를 건 docx/xlsx/pptx(내용으로는 어느 것인지 알 수 없음).</summary>
        public const string OoxmlEncrypted = "OOXML_ENC";
        /// <summary>그 밖의 복합 문서.</summary>
        public const string Ole = "OLE";
        /// <summary>텍스트(UTF-8, CP949, UTF-16).</summary>
        public const string Text = "TEXT";
        /// <summary>HTML·SVG·XML·스크립트가 든 텍스트(받지 않음).</summary>
        public const string Markup = "MARKUP";
        /// <summary>실행 파일·스크립트(받지 않음).</summary>
        public const string Executable = "EXE";
        /// <summary>알 수 없는 이진 파일.</summary>
        public const string Binary = "BIN";
    }

    /// <summary>ZIP 안을 볼 때의 한도.</summary>
    /// <param name="MaxEntries">항목 수 한도.</param>
    /// <param name="MaxUncompressedBytes">풀었을 때 크기 합 한도(항목 머리말에 적힌 값).</param>
    /// <param name="InspectZip">일반 ZIP 안의 항목 이름(차단 확장자·경로 조작)을 볼지.</param>
    public sealed record ZipLimits(int MaxEntries, long MaxUncompressedBytes, bool InspectZip);

    /// <summary>판정 결과.</summary>
    /// <param name="TypeCd">형식 코드 (<see cref="Types"/>).</param>
    /// <param name="Rejected">형식과 무관하게 받을 수 없는 내용(ZIP 한도 초과, 차단 확장자 항목, 경로 조작)인지.</param>
    public sealed record Result(string TypeCd, bool Rejected = false);

    private const int TextSampleBytes = 64 * 1024;
    private const int MaxContentTypesBytes = 1024 * 1024;
    private const int MaxCfbEntries = 4096;

    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] OleMagic = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Elf = [0x7F, 0x45, 0x4C, 0x46];
    private static readonly byte[] JavaClass = [0xCA, 0xFE, 0xBA, 0xBE];
    private static readonly byte[] MachO32 = [0xFE, 0xED, 0xFA, 0xCE];
    private static readonly byte[] MachO64 = [0xFE, 0xED, 0xFA, 0xCF];
    private static readonly byte[] MachO32Le = [0xCE, 0xFA, 0xED, 0xFE];
    private static readonly byte[] MachO64Le = [0xCF, 0xFA, 0xED, 0xFE];
    private static readonly byte[] Utf16Le = [0xFF, 0xFE];
    private static readonly byte[] Utf16Be = [0xFE, 0xFF];
    private static readonly byte[] Hwp3Magic = "HWP Document File"u8.ToArray();

    private static readonly string[] MarkupStarts = ["<!doctype", "<html", "<script", "<svg", "<?xml", "<body", "<iframe", "<head", "<object", "<embed"];
    private static readonly string[] MarkupAnywhere = ["<script", "<iframe", "javascript:"];

    /// <summary>
    /// 처음부터 끝까지 읽을 수 있는(Seek 가능한) 스트림의 형식을 판정한다. 스트림 위치는 바뀐다.
    /// </summary>
    public static Result Detect(Stream content, ZipLimits limits)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);
        if (!content.CanSeek)
        {
            throw new ArgumentException("Seek 가능한 스트림이어야 합니다.", nameof(content));
        }

        content.Position = 0;
        var head = new byte[Math.Min(TextSampleBytes, content.Length)];
        content.ReadExactly(head);

        if (IsExecutable(head))
        {
            return new Result(Types.Executable);
        }

        if (head.AsSpan().StartsWith(PdfMagic))
        {
            return new Result(Types.Pdf);
        }

        if (head.AsSpan().StartsWith(JpegMagic))
        {
            return new Result(Types.Jpeg);
        }

        if (head.AsSpan().StartsWith(PngMagic))
        {
            return new Result(Types.Png);
        }

        if (head.AsSpan().StartsWith("GIF87a"u8) || head.AsSpan().StartsWith("GIF89a"u8))
        {
            return new Result(Types.Gif);
        }

        if (head.AsSpan().StartsWith(ZipMagic))
        {
            return DetectZip(content, limits);
        }

        if (head.AsSpan().StartsWith(OleMagic))
        {
            return new Result(DetectOle(content));
        }

        if (head.AsSpan().StartsWith(Hwp3Magic))
        {
            return new Result(Types.Hwp);
        }

        return new Result(DetectText(head));
    }

    private static bool IsExecutable(ReadOnlySpan<byte> head) =>
        head.StartsWith("MZ"u8)
        || head.StartsWith(Elf)                               // ELF
        || head.StartsWith("#!"u8)                            // 스크립트
        || head.StartsWith(JavaClass)                         // Java class, Mach-O fat
        || head.StartsWith(MachO32) || head.StartsWith(MachO64)
        || head.StartsWith(MachO32Le) || head.StartsWith(MachO64Le);

    // ---------- ZIP 계열 ----------
    private static Result DetectZip(Stream content, ZipLimits limits)
    {
        content.Position = 0;
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            return new Result(Types.Binary, Rejected: true);
        }

        using (archive)
        {
            var entries = archive.Entries;
            if (entries.Count > limits.MaxEntries)
            {
                return new Result(Types.Zip, Rejected: true);
            }

            long total = 0;
            foreach (var entry in entries)
            {
                total += entry.Length;
                if (total > limits.MaxUncompressedBytes || IsUnsafeEntryName(entry.FullName))
                {
                    return new Result(Types.Zip, Rejected: true);
                }
            }

            if (archive.GetEntry("mimetype") is { } mime && ReadSmall(mime, 64) is "application/hwp+zip")
            {
                return new Result(Types.Hwpx);
            }

            if (archive.GetEntry("[Content_Types].xml") is { } types)
            {
                return new Result(OoxmlType(types));
            }

            if (limits.InspectZip && entries.Any(e => FileSignatures.IsBlocked(FileService.ExtensionOf(e.Name))))
            {
                return new Result(Types.Zip, Rejected: true);
            }

            return new Result(Types.Zip);
        }
    }

    private static bool IsUnsafeEntryName(string name) =>
        name.StartsWith('/') || name.StartsWith('\\') || name.Contains(':', StringComparison.Ordinal)
        || name.Replace('\\', '/').Split('/').Any(p => p == "..");

    private static string? ReadSmall(ZipArchiveEntry entry, int max)
    {
        if (entry.Length > max)
        {
            return null;
        }

        using var stream = entry.Open();
        var buffer = new byte[max];
        var read = stream.ReadAtLeast(buffer, max, throwOnEndOfStream: false);
        return Encoding.ASCII.GetString(buffer, 0, read).Trim();
    }

    private static string OoxmlType(ZipArchiveEntry types)
    {
        if (types.Length > MaxContentTypesBytes)
        {
            return Types.Ooxml;
        }

        var contentTypes = new List<string>();
        try
        {
            using var stream = types.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxContentTypesBytes });
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Override" && reader.GetAttribute("ContentType") is { } ct)
                {
                    contentTypes.Add(ct);
                }
            }
        }
        catch (XmlException)
        {
            return Types.Ooxml;
        }

        bool Has(string ct) => contentTypes.Contains(ct, StringComparer.OrdinalIgnoreCase);
        if (Has("application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"))
        {
            return Types.Docx;
        }

        if (Has("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"))
        {
            return Types.Xlsx;
        }

        if (Has("application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml"))
        {
            return Types.Pptx;
        }

        if (Has("application/vnd.ms-word.document.macroEnabled.main+xml"))
        {
            return Types.Docm;
        }

        if (Has("application/vnd.ms-excel.sheet.macroEnabled.main+xml"))
        {
            return Types.Xlsm;
        }

        if (Has("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml"))
        {
            return Types.Pptm;
        }

        return Types.Ooxml; // 서식 파일(dotx 등)이나 알 수 없는 OOXML
    }

    // ---------- OLE(복합 문서) 계열 ----------
    private static string DetectOle(Stream content)
    {
        try
        {
            var names = CompoundFile.StreamNames(content, MaxCfbEntries);
            if (names.Contains("EncryptedPackage") && names.Contains("EncryptionInfo"))
            {
                return Types.OoxmlEncrypted;
            }

            if (names.Contains("FileHeader") && names.Contains("\u0005HwpSummaryInformation"))
            {
                return Types.Hwp;
            }

            if (names.Contains("WordDocument"))
            {
                return Types.Doc;
            }

            if (names.Contains("Workbook") || names.Contains("Book"))
            {
                return Types.Xls;
            }

            if (names.Contains("PowerPoint Document"))
            {
                return Types.Ppt;
            }

            return Types.Ole;
        }
        catch (InvalidDataException)
        {
            return Types.Binary;
        }
    }

    // ---------- 텍스트 ----------
    private static string DetectText(byte[] head)
    {
        string text;
        if (head.AsSpan().StartsWith(Utf16Le))
        {
            text = Encoding.Unicode.GetString(head, 2, (head.Length - 2) & ~1);
        }
        else if (head.AsSpan().StartsWith(Utf16Be))
        {
            text = Encoding.BigEndianUnicode.GetString(head, 2, (head.Length - 2) & ~1);
        }
        else if (head.AsSpan().Contains((byte)0))
        {
            return Types.Binary;
        }
        else
        {
            // UTF-8·CP949 모두 ASCII 영역은 같으므로 표식 확인에는 Latin1로 충분하다
            text = Encoding.Latin1.GetString(head);
        }

        if (text.Contains('\0', StringComparison.Ordinal))
        {
            return Types.Binary;
        }

        var start = text.TrimStart('\uFEFF', '\u00EF', '\u00BB', '\u00BF', ' ', '\t', '\r', '\n');
        if (MarkupStarts.Any(m => start.StartsWith(m, StringComparison.OrdinalIgnoreCase))
            || MarkupAnywhere.Any(m => text.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            return Types.Markup;
        }

        return Types.Text;
    }

    /// <summary>
    /// 복합 문서(CFB, MS-CFB) 디렉터리의 이름만 읽는 최소 판독기. 섹터 연결이 순환하거나 범위를 벗어나면 <see cref="InvalidDataException"/>.
    /// </summary>
    internal static class CompoundFile
    {
        private const uint EndOfChain = 0xFFFFFFFE;
        private const uint FreeSect = 0xFFFFFFFF;

        public static HashSet<string> StreamNames(Stream content, int maxEntries)
        {
            var header = new byte[512];
            content.Position = 0;
            content.ReadExactly(header);

            var sectorShift = BitConverter.ToUInt16(header, 30);
            if (sectorShift is not (9 or 12))
            {
                throw new InvalidDataException("CFB sector size");
            }

            var sectorSize = 1 << sectorShift;
            var fatSectors = BitConverter.ToUInt32(header, 44);
            var firstDir = BitConverter.ToUInt32(header, 48);
            var firstDifat = BitConverter.ToUInt32(header, 68);
            var difatCount = BitConverter.ToUInt32(header, 72);
            var sectorCount = (content.Length - sectorSize + sectorSize - 1) / sectorSize;
            if (fatSectors == 0 || fatSectors > sectorCount || difatCount > sectorCount)
            {
                throw new InvalidDataException("CFB header");
            }

            // FAT 섹터 목록: 머리말의 109개 + DIFAT 연결
            var fatList = new List<uint>();
            for (var i = 0; i < 109 && fatList.Count < fatSectors; i++)
            {
                fatList.Add(BitConverter.ToUInt32(header, 76 + (i * 4)));
            }

            var difat = firstDifat;
            var buffer = new byte[sectorSize];
            for (var n = 0; n < difatCount && fatList.Count < fatSectors; n++)
            {
                ReadSector(content, difat, sectorSize, sectorCount, buffer);
                for (var i = 0; i < (sectorSize / 4) - 1 && fatList.Count < fatSectors; i++)
                {
                    fatList.Add(BitConverter.ToUInt32(buffer, i * 4));
                }

                difat = BitConverter.ToUInt32(buffer, sectorSize - 4);
            }

            var perSector = sectorSize / 4;
            var fat = new uint[fatList.Count * perSector];
            for (var i = 0; i < fatList.Count; i++)
            {
                ReadSector(content, fatList[i], sectorSize, sectorCount, buffer);
                Buffer.BlockCopy(buffer, 0, fat, i * sectorSize, sectorSize);
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<uint>();
            var sector = firstDir;
            var entries = 0;
            while (sector != EndOfChain)
            {
                if (sector == FreeSect || sector >= fat.Length || !visited.Add(sector))
                {
                    throw new InvalidDataException("CFB chain");
                }

                ReadSector(content, sector, sectorSize, sectorCount, buffer);
                for (var offset = 0; offset < sectorSize; offset += 128)
                {
                    if (++entries > maxEntries)
                    {
                        throw new InvalidDataException("CFB entries");
                    }

                    var nameLength = BitConverter.ToUInt16(buffer, offset + 64);
                    var type = buffer[offset + 66];
                    if (type is 1 or 2 && nameLength is >= 2 and <= 64)
                    {
                        names.Add(Encoding.Unicode.GetString(buffer, offset, nameLength - 2));
                    }
                }

                sector = fat[sector];
            }

            return names;
        }

        private static void ReadSector(Stream content, uint sector, int sectorSize, long sectorCount, byte[] buffer)
        {
            if (sector >= sectorCount)
            {
                throw new InvalidDataException("CFB sector");
            }

            content.Position = (sector + 1L) * sectorSize;
            content.ReadExactly(buffer);
        }
    }
}
