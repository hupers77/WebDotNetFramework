using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Portal.Core.Errors;
using Portal.Infrastructure.Excel;

namespace Portal.UnitTests.Infrastructure;

public sealed class ExcelReaderTests
{
    private sealed record Item(string Code, string? Name, int Sort, DateOnly Day);

    private static Stream Written(params Item[] rows) => ExcelWriter.Write(new ExcelSheet<Item>("목록",
    [
        new("코드", i => i.Code),
        new("명칭", i => i.Name),
        new("정렬", i => i.Sort),
        new("일자", i => i.Day),
    ], rows));

    [Fact]
    public void ExcelWriter로쓴파일_머리글과값을그대로읽는다()
    {
        using var stream = Written(new Item("A", "가", 10, new DateOnly(2026, 10, 22)), new Item("B", null, 20, new DateOnly(2026, 1, 1)));

        var table = ExcelReader.Read(stream, 10);

        Assert.Equal(["코드", "명칭", "정렬", "일자"], table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(2, table.Rows[0].RowNo);
        Assert.Equal(["A", "가", "10", "2026-10-22"], table.Rows[0].Values);
        Assert.Equal(["B", null, "20", "2026-01-01"], table.Rows[1].Values);
    }

    [Fact]
    public void 엑셀이저장한형식_공유문자열_날짜서식_논리값_빈칸건너뜀()
    {
        var day = new DateTime(2026, 3, 5).ToOADate().ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var stream = Build(
            new Row(Shared("A1", 0), Shared("B1", 1), Shared("D1", 2)) { RowIndex = 1 },
            new Row(Shared("A2", 3), new Cell { CellReference = "D2", CellValue = new CellValue(day), StyleIndex = 1 }) { RowIndex = 2 },
            new Row(new Cell { CellReference = "A3", DataType = CellValues.String, CellValue = new CellValue("  ") }) { RowIndex = 3 },
            new Row(Shared("A5", 3), new Cell { CellReference = "B5", DataType = CellValues.Boolean, CellValue = new CellValue("1") }) { RowIndex = 5 });

        var table = ExcelReader.Read(stream, 10);

        Assert.Equal(["코드", "여부", "", "일자"], table.Headers);
        Assert.Equal([2, 5], table.Rows.Select(r => r.RowNo));
        Assert.Equal(["X", null, null, "2026-03-05"], table.Rows[0].Values);
        Assert.Equal("Y", table.Rows[1][1]);
        Assert.Null(table.Rows[1][9]);
    }

    [Fact]
    public void 행수한도초과_업무오류()
    {
        using var stream = Written(new Item("A", "가", 1, default), new Item("B", "나", 2, default));

        var ex = Assert.Throws<BizException>(() => ExcelReader.Read(stream, 1));

        Assert.Equal(ExcelMessageKeys.TooManyRows, ex.MessageKey);
    }

    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D })]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00, 0x00 })]
    [InlineData(new byte[0])]
    public void 엑셀이아닌파일_업무오류(byte[] content)
    {
        var ex = Assert.Throws<BizException>(() => ExcelReader.Read(new MemoryStream(content), 10));

        Assert.Equal(ExcelMessageKeys.Invalid, ex.MessageKey);
    }

    [Theory]
    [InlineData("xl/_rels/workbook.xml.rels")]
    [InlineData("_rels/.rels")]
    [InlineData("xl/workbook.xml")]
    public void DOCTYPE이_든_파트가_있으면_열지_않고_업무오류(string partName)
    {
        // 2026-12 보안 점검 #22: SDK가 관계 파트를 읽을 때 DTD를 처리해 외부 개체(XXE)를 불러올 수 있었다
        using var stream = WithDoctype(Written(new Item("A", "가", 1, default)), partName);

        // SDK가 열기 전에 직접 거절해야 한다 (SDK도 결국 거절하지만 그 전에 DTD를 처리하는 경로가 있다)
        var ex = Assert.Throws<BizException>(() => ExcelReader.RejectDtd(stream));
        Assert.Equal(ExcelMessageKeys.Invalid, ex.MessageKey);

        stream.Position = 0;
        Assert.Equal(ExcelMessageKeys.Invalid, Assert.Throws<BizException>(() => ExcelReader.Read(stream, 10)).MessageKey);
    }

    [Fact]
    public void DOCTYPE이_없는_정상_파일은_확인을_통과한다()
    {
        using var stream = Written(new Item("A", "가", 1, default));

        ExcelReader.RejectDtd(stream);
    }

    [Theory]
    [InlineData("GS1")]
    [InlineData("XFD1")]
    [InlineData("ZZZZZZ1")]
    [InlineData("ZZZZZZZZZZZZZZZZ1")]
    [InlineData("1")]
    public void 열한도를_넘거나_열글자가없는_칸주소는_빈칸을만들지않고_업무오류(string reference)
    {
        // 머리글 한 칸을 먼 열에 적은 작은 파일이 빈 칸 수억 개를 만들게 했다 (2027-01 보안 수정)
        using var stream = Build(new Row(Shared("A1", 0), Shared(reference, 1)) { RowIndex = 1 });
        var before = GC.GetAllocatedBytesForCurrentThread();

        var ex = Assert.Throws<BizException>(() => ExcelReader.Read(stream, 10));

        Assert.Equal(ExcelMessageKeys.Invalid, ex.MessageKey);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 20_000_000);
    }

    [Fact]
    public void 마지막으로_허용하는_열까지는_읽는다()
    {
        // GR = 200번째 열
        using var stream = Build(new Row(Shared("A1", 0), Shared("GR1", 1)) { RowIndex = 1 }, new Row(Shared("GR2", 3)) { RowIndex = 2 });

        var table = ExcelReader.Read(stream, 10);

        Assert.Equal(ExcelReader.MaxColumns, table.Headers.Count);
        Assert.Equal("X", Assert.Single(table.Rows)[ExcelReader.MaxColumns - 1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 한행의_칸수가_한도를넘으면_업무오류(bool sameReference)
    {
        var cells = Enumerable.Range(0, ExcelReader.MaxColumns + 1)
            .Select(_ => sameReference ? Shared("A2", 3) : new Cell { DataType = CellValues.SharedString, CellValue = new CellValue(3) });
        using var stream = Build(new Row(Shared("A1", 0)) { RowIndex = 1 }, new Row(cells) { RowIndex = 2 });

        Assert.Equal(ExcelMessageKeys.Invalid, Assert.Throws<BizException>(() => ExcelReader.Read(stream, 10)).MessageKey);
    }

    [Theory]
    [InlineData("xl/media/image1.png", 1)]
    [InlineData("xl/a.xml", 2)]
    public void 압축을푼크기가_한도를넘으면_업무오류(string name, int parts)
    {
        var stream = new MemoryStream();
        Written(new Item("A", "가", 1, default)).CopyTo(stream);
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            for (var i = 0; i < parts; i++)
            {
                using var part = zip.CreateEntry(i + name).Open();
                part.Write(new byte[(ExcelReader.MaxUncompressedBytes / parts) + 1]);
            }
        }

        Assert.InRange(stream.Length, 1, 200_000);
        stream.Position = 0;
        Assert.Equal(ExcelMessageKeys.Invalid, Assert.Throws<BizException>(() => ExcelReader.RejectTooLarge(stream)).MessageKey);

        stream.Position = 0;
        Assert.Equal(ExcelMessageKeys.Invalid, Assert.Throws<BizException>(() => ExcelReader.Read(stream, 10)).MessageKey);
    }

    [Fact]
    public void 크기한도안이라도_태그가너무많으면_업무오류()
    {
        // 서식 파트에 빈 요소를 가득 채운 100KB 파일이 메모리를 1GB 가까이 썼다 (2027-01 보안 수정)
        var stream = new MemoryStream();
        Written(new Item("A", "가", 1, default)).CopyTo(stream);
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            using var part = new StreamWriter(zip.CreateEntry("xl/fake.png").Open());
            part.Write("<x>" + string.Concat(Enumerable.Repeat("<y/>", ExcelReader.MaxTags)) + "</x>");
        }

        stream.Position = 0;
        Assert.Equal(ExcelMessageKeys.Invalid, Assert.Throws<BizException>(() => ExcelReader.Read(stream, 10)).MessageKey);
    }

    [Fact]
    public void 칸이없는행은_건너뛰고_행번호가없으면_순서로센다()
    {
        using var stream = Build(new Row(Shared("A1", 0)), new Row { RowIndex = 2 }, new Row(Shared("A3", 3)) { RowIndex = 3 }, new Row(Shared("A4", 3)));

        var table = ExcelReader.Read(stream, 10);

        Assert.Equal(["코드"], table.Headers);
        Assert.Equal([3, 3], table.Rows.Select(r => r.RowNo));
    }

    /// <summary>지정한 파트 맨 앞(XML 선언 뒤)에 DOCTYPE을 끼운다. 외부 개체가 없는 DTD라도 거절해야 한다.</summary>
    private static MemoryStream WithDoctype(Stream source, string partName)
    {
        var copy = new MemoryStream();
        source.CopyTo(copy);
        using (var zip = new System.IO.Compression.ZipArchive(copy, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry(partName) ?? throw new InvalidOperationException(partName);
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            entry.Delete();
            var declEnd = xml.StartsWith("<?xml", StringComparison.Ordinal) ? xml.IndexOf("?>", StringComparison.Ordinal) + 2 : 0;
            var root = xml[declEnd..].TrimStart();
            var rootName = root[1..root.IndexOfAny([' ', '>', '/'])];
            xml = xml[..declEnd] + $"<!DOCTYPE {rootName} [<!ENTITY x \"y\">]>" + root;
            using var writer = new StreamWriter(zip.CreateEntry(partName).Open());
            writer.Write(xml);
        }

        copy.Position = 0;
        return copy;
    }

    [Theory]
    [InlineData("A1", 0)]
    [InlineData("Z9", 25)]
    [InlineData("AB12", 27)]
    [InlineData("GR1", 199)]
    [InlineData("GS1", 200)]
    [InlineData("ZZZZZZZZZZZZZZZZ1", 200)]
    [InlineData("1", -1)]
    public void 칸주소_열번호(string reference, int index) => Assert.Equal(index, ExcelReader.ColumnIndex(reference));

    private static Cell Shared(string reference, int index) =>
        new() { CellReference = reference, DataType = CellValues.SharedString, CellValue = new CellValue(index) };

    /// <summary>엑셀 프로그램처럼 공유 문자열과 기본 날짜 서식(14)을 쓰는 파일.</summary>
    private static MemoryStream Build(params Row[] rows)
    {
        var stream = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var book = doc.AddWorkbookPart();
            book.Workbook = new Workbook();
            var strings = book.AddNewPart<SharedStringTablePart>();
            strings.SharedStringTable = new SharedStringTable(
                new SharedStringItem(new Text("코드")), new SharedStringItem(new Text("여부")),
                new SharedStringItem(new Text(" 일자 ")), new SharedStringItem(new Text("X")));
            var styles = book.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = new Stylesheet(
                new Fonts(new Font()), new Fills(new Fill()), new Borders(new Border()),
                new CellFormats(new CellFormat(), new CellFormat { NumberFormatId = 14, ApplyNumberFormat = true }));
            var sheet = book.AddNewPart<WorksheetPart>();
            sheet.Worksheet = new Worksheet(new SheetData(rows.Cast<OpenXmlElement>()));
            book.Workbook.AppendChild(new Sheets(new Sheet { Id = book.GetIdOfPart(sheet), SheetId = 1, Name = "S" }));
        }

        stream.Position = 0;
        return stream;
    }
}
