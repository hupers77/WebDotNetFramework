using System.Globalization;
using System.IO.Compression;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Portal.Core.Errors;
using Portal.Infrastructure.Files;

namespace Portal.Infrastructure.Excel;

/// <summary>엑셀 첫 시트의 머리글과 행. 값은 모두 글자이고, 빈 칸은 null이다.</summary>
/// <param name="Headers">첫 행 (앞뒤 공백 제거).</param>
/// <param name="Rows">둘째 행부터 값이 하나라도 있는 행.</param>
public sealed record ExcelTable(IReadOnlyList<string> Headers, IReadOnlyList<ExcelRow> Rows);

/// <summary>엑셀 행 하나.</summary>
/// <param name="RowNo">엑셀 행 번호 (오류 안내용, 머리글이 1).</param>
/// <param name="Values">머리글 순서의 값.</param>
public sealed record ExcelRow(int RowNo, IReadOnlyList<string?> Values)
{
    /// <summary>머리글 위치의 값. 없으면 null.</summary>
    public string? this[int index] => index >= 0 && index < Values.Count ? Values[index] : null;
}

/// <summary>엑셀 오류 메시지 키.</summary>
public static class ExcelMessageKeys
{
    /// <summary>엑셀 파일(xlsx)을 읽을 수 없습니다.</summary>
    public const string Invalid = "MSG.EXCEL_INVALID";

    /// <summary>한 번에 올릴 수 있는 행은 {0}개까지입니다.</summary>
    public const string TooManyRows = "MSG.EXCEL_TOO_MANY_ROWS";

    /// <summary>양식의 머리글이 맞지 않습니다: {0}</summary>
    public const string HeaderMismatch = "MSG.EXCEL_HEADER_MISMATCH";
}

/// <summary>
/// 엑셀(xlsx) 읽기 (엑셀 업로드 표준 화면 8). 첫 시트만 칸 단위로 흘려 읽고(SAX),
/// 행 수·열 수·압축을 푼 크기에 한도를 둔다(작은 파일로 서버 메모리를 다 쓰게 하는 공격 방지).
/// 수식 칸은 수식이 아니라 저장된 결과 값만 읽는다. 날짜 서식 칸은 <c>yyyy-MM-dd</c>(시각이 있으면 <c>yyyy-MM-dd HH:mm</c>)로 바꾼다.
/// </summary>
public static class ExcelReader
{
    /// <summary>
    /// 읽을 수 있는 열 수 한도이자 한 행의 칸 수 한도. 넘으면 빈 칸을 만들기 전에 <see cref="ExcelMessageKeys.Invalid"/>로 거절한다.
    /// </summary>
    public const int MaxColumns = 200;

    /// <summary>압축을 푼 전체 크기 한도(바이트). 그림 등 읽지 않는 파트도 더한다.</summary>
    public const long MaxUncompressedBytes = 20L * 1024 * 1024;

    /// <summary>
    /// 첫 시트를 읽는다. 파일 형식이 아니면 <see cref="ExcelMessageKeys.Invalid"/>, 열이 <see cref="MaxColumns"/>개를 넘거나
    /// 압축을 푼 크기가 <see cref="MaxUncompressedBytes"/>를 넘어도 같다. 행이 <paramref name="maxRows"/>보다 많으면
    /// <see cref="ExcelMessageKeys.TooManyRows"/> 업무 오류. 스트림은 위치를 옮길 수 있어야 한다.
    /// </summary>
    public static ExcelTable Read(Stream content, int maxRows)
    {
        var head = new byte[4];
        if (content.Read(head) < 4 || !FileSignatures.Matches("xlsx", head))
        {
            throw new BizException(ExcelMessageKeys.Invalid);
        }

        content.Position = 0;
        RejectTooLarge(content);
        content.Position = 0;
        RejectDtd(content);
        content.Position = 0;
        try
        {
            using var document = SpreadsheetDocument.Open(content, false, new OpenSettings { MaxCharactersInPart = MaxUncompressedBytes });
            var workbook = document.WorkbookPart ?? throw new BizException(ExcelMessageKeys.Invalid);
            var first = workbook.Workbook?.Sheets?.Elements<Sheet>().FirstOrDefault()?.Id?.Value ?? throw new BizException(ExcelMessageKeys.Invalid);
            var sheet = (WorksheetPart)workbook.GetPartById(first);
            var shared = SharedStrings(workbook.SharedStringTablePart);
            var dateStyles = DateStyles(workbook.WorkbookStylesPart?.Stylesheet);
            return ReadSheet(sheet, shared, dateStyles, maxRows);
        }
        catch (Exception ex) when (ex is OpenXmlPackageException or InvalidDataException or FormatException or System.Xml.XmlException or IOException or InvalidOperationException)
        {
            throw new BizException(ExcelMessageKeys.Invalid);
        }
    }

    /// <summary>
    /// 압축을 푼 내용의 XML 태그('&lt;') 수 한도. 20MB 안에서도 빈 요소 수백만 개면 개체로 바꿀 때 메모리를 1GB 가까이 쓴다.
    /// 값이 있는 칸 하나가 태그 4개 정도라 약 25만 칸까지 읽는다.
    /// </summary>
    internal const int MaxTags = 1_000_000;

    /// <summary>파일 안 XML 묶음 수 한도 (보통 엑셀 파일은 수십 개).</summary>
    private const int MaxEntries = 10_000;

    /// <summary>
    /// 압축을 푼 전체 크기나 태그 수가 한도를 넘으면 거절한다. 파트 확장자는 믿지 않고 모두 센다. 파일에 적힌 크기는 속일 수 있으므로 실제로 풀면서 세고, 넘는 순간 멈춘다.
    /// </summary>
    internal static void RejectTooLarge(Stream content)
    {
        try
        {
            using var zip = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > MaxEntries)
            {
                throw new BizException(ExcelMessageKeys.Invalid);
            }

            var buffer = new byte[81920];
            var total = 0L;
            var tags = 0;
            foreach (var entry in zip.Entries)
            {
                using var part = entry.Open();
                int read;
                while ((read = part.Read(buffer)) > 0)
                {
                    total += read;
                    tags += buffer.AsSpan(0, read).Count((byte)'<');
                    if (total > MaxUncompressedBytes || tags > MaxTags)
                    {
                        throw new BizException(ExcelMessageKeys.Invalid);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            throw new BizException(ExcelMessageKeys.Invalid);
        }
    }

    /// <summary>
    /// DOCTYPE(DTD)이 든 XML·관계(.rels) 파트가 있으면 거절한다 (2026-12 보안 점검 #22, XXE).
    /// OpenXml SDK 3.5.1은 관계 파트에 형식이 잘못된 주소가 있으면 그 파트를 DTD를 처리하는 방식으로 먼저 다시 읽는다
    /// (외부 개체는 불러오지 않지만 개체 확장으로 CPU·메모리를 쓸 수 있다). 그래서 열기 전에 직접 확인한다.
    /// DTD는 첫 요소 앞에만 올 수 있으므로 각 파트는 첫 요소까지만 읽는다.
    /// </summary>
    internal static void RejectDtd(Stream content)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxUncompressedBytes,
            CloseInput = true,
        };

        try
        {
            using var zip = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > MaxEntries)
            {
                throw new BizException(ExcelMessageKeys.Invalid);
            }

            foreach (var entry in zip.Entries)
            {
                var ext = Path.GetExtension(entry.FullName);
                if (!ext.Equals(".rels", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".xml", StringComparison.OrdinalIgnoreCase)
                    && !ext.Equals(".vml", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                using var reader = XmlReader.Create(entry.Open(), settings);
                while (reader.Read() && reader.NodeType != XmlNodeType.Element)
                {
                }
            }
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException or IOException)
        {
            // DOCTYPE이면 XmlException(DtdProcessing.Prohibit), 깨진 압축 파일이면 InvalidDataException
            throw new BizException(ExcelMessageKeys.Invalid);
        }
    }

    /// <summary>공유 문자열을 하나씩 흘려 읽는다. 여러 칸이 같은 글자를 가리켜도 복사하지 않게 공백은 여기서 한 번만 없앤다.</summary>
    private static List<string> SharedStrings(SharedStringTablePart? part)
    {
        var result = new List<string>();
        if (part is null)
        {
            return result;
        }

        using var reader = OpenXmlReader.Create(part);
        while (reader.Read())
        {
            if (reader.ElementType == typeof(SharedStringItem) && reader.IsStartElement)
            {
                result.Add(reader.LoadCurrentElement()!.InnerText.Trim());
            }
        }

        return result;
    }

    private static ExcelTable ReadSheet(WorksheetPart sheet, List<string> shared, HashSet<uint> dateStyles, int maxRows)
    {
        List<string>? headers = null;
        var rows = new List<ExcelRow>();
        var values = new Dictionary<int, string?>();
        var rowNo = 0;
        var next = 0;
        var cells = 0;
        using var reader = OpenXmlReader.Create(sheet);
        while (reader.Read())
        {
            if (reader.ElementType == typeof(Row) && reader.IsStartElement)
            {
                rowNo = RowNo(reader) ?? rows.Count + (headers is null ? 1 : 2);
                values.Clear();
                next = 0;
                cells = 0;
            }
            else if (reader.ElementType == typeof(Cell) && reader.IsStartElement)
            {
                // 행 전체를 만들지 않고 칸 하나씩 읽어, 칸이 아주 많은 행도 한도에서 멈춘다
                var cell = (Cell)reader.LoadCurrentElement()!;
                var index = cell.CellReference?.Value is { } reference ? ColumnIndex(reference) : next;
                if (index is < 0 or >= MaxColumns || ++cells > MaxColumns)
                {
                    throw new BizException(ExcelMessageKeys.Invalid);
                }

                next = index + 1;
                values[index] = CellText(cell, shared, dateStyles);
            }

            if (reader.ElementType != typeof(Row) || !reader.IsEndElement)
            {
                continue;
            }

            if (headers is null)
            {
                var width = values.Count == 0 ? 0 : values.Keys.Max() + 1;
                headers = [.. Enumerable.Range(0, width).Select(i => values.GetValueOrDefault(i) ?? "")];
                continue;
            }

            if (values.Values.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (rows.Count >= maxRows)
            {
                throw new BizException(ExcelMessageKeys.TooManyRows, maxRows);
            }

            rows.Add(new ExcelRow(rowNo, [.. Enumerable.Range(0, headers.Count).Select(i => values.GetValueOrDefault(i))]));
        }

        return new ExcelTable(headers ?? [], rows);
    }

    /// <summary>행 요소의 행 번호(r). 없으면 null, 숫자가 아니면 형식 오류.</summary>
    private static int? RowNo(OpenXmlReader reader)
    {
        var text = reader.Attributes.FirstOrDefault(a => a.LocalName == "r" && a.NamespaceUri.Length == 0).Value;
        return text is null ? null
            : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var no) ? no
            : throw new FormatException();
    }

    private static string? CellText(Cell cell, List<string> shared, HashSet<uint> dateStyles)
    {
        var raw = cell.DataType?.Value == CellValues.InlineString ? cell.InlineString?.InnerText : cell.CellValue?.Text;
        if (raw is null)
        {
            return null;
        }

        string? text;
        if (cell.DataType?.Value == CellValues.SharedString)
        {
            text = int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var i) && i < shared.Count ? shared[i] : null;
        }
        else if (cell.DataType?.Value == CellValues.Boolean)
        {
            text = raw == "1" ? "Y" : "N";
        }
        else if ((cell.DataType is null || cell.DataType.Value == CellValues.Number)
                 && cell.StyleIndex?.Value is { } style && dateStyles.Contains(style)
                 && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial)
                 && serial is >= 61 and < 2958466)
        {
            var date = DateTime.FromOADate(serial);
            text = date.ToString(date.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }
        else
        {
            text = raw;
        }

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>"AB12" → 27 (0부터). 열 글자가 없으면 -1, 한도를 넘는 열이면 <see cref="MaxColumns"/>(정수 넘침 방지).</summary>
    internal static int ColumnIndex(string reference)
    {
        var index = 0;
        foreach (var c in reference)
        {
            if (c is < 'A' or > 'Z')
            {
                break;
            }

            index = (index * 26) + (c - 'A' + 1);
            if (index > MaxColumns)
            {
                return MaxColumns;
            }
        }

        return index - 1;
    }

    /// <summary>날짜 서식 칸 스타일 번호. 기본 날짜 서식(14~22, 45~47)과 y·d가 들어간 사용자 서식.</summary>
    private static HashSet<uint> DateStyles(Stylesheet? styles)
    {
        var custom = styles?.NumberingFormats?.Elements<NumberingFormat>()
            .Where(f => f.FormatCode?.Value is { } code && IsDateFormat(code))
            .Select(f => f.NumberFormatId!.Value)
            .ToHashSet() ?? [];
        var result = new HashSet<uint>();
        var index = 0u;
        foreach (var format in styles?.CellFormats?.Elements<CellFormat>() ?? [])
        {
            var id = format.NumberFormatId?.Value ?? 0;
            if (id is >= 14 and <= 22 or >= 45 and <= 47 || custom.Contains(id))
            {
                result.Add(index);
            }

            index++;
        }

        return result;
    }

    private static bool IsDateFormat(string code)
    {
        // 따옴표 안 글자와 [색] 같은 꾸밈을 빼고 y·d가 남으면 날짜
        var plain = System.Text.RegularExpressions.Regex.Replace(code, "\"[^\"]*\"|\\[[^\\]]*\\]", "");
        return plain.Contains('y', StringComparison.OrdinalIgnoreCase) || plain.Contains('d', StringComparison.OrdinalIgnoreCase);
    }
}
