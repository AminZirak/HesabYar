using System.IO.Compression;
using System.Security;
using System.Text;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HesabYar.Core.Services;

/// <summary>Writes a <see cref="ReportTable"/> to .xlsx (hand-written, no extra library) or .pdf (QuestPDF).</summary>
public sealed class ExportService
{
    /// <summary>Font families tried in order; the first one that is installed/registered is used.</summary>
    public static string[] PdfFontFamilies { get; set; } =
        { "Vazirmatn", "Tahoma", "Segoe UI", "Noto Naskh Arabic", "Noto Sans Arabic", "Arial", "Roboto" };

    /// <summary>
    /// A platform may supply its own PDF writer (Android does: QuestPDF has no Android support).
    /// When set, <see cref="ExportPdf"/> uses it instead of QuestPDF.
    /// </summary>
    public static Action<ReportTable, string>? PdfWriterOverride { get; set; }

    // ================= Excel =================

    public void ExportExcel(ReportTable table, string path)
    {
        var sheet = new StringBuilder();
        sheet.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sheet.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        sheet.Append("""<sheetViews><sheetView rightToLeft="1" workbookViewId="0"/></sheetViews>""");
        sheet.Append("<cols>");
        for (var i = 0; i < table.Columns.Count; i++)
            sheet.Append($"""<col min="{i + 1}" max="{i + 1}" width="{Math.Round(12 * table.Columns[i].Weight + 6)}" customWidth="1"/>""");
        sheet.Append("</cols><sheetData>");

        var rowNo = 1;
        void TextRow(string text, int style)
        {
            sheet.Append($"""<row r="{rowNo}">{Str(1, rowNo, text, style)}</row>""");
            rowNo++;
        }

        TextRow(table.Title, 1);
        if (!string.IsNullOrEmpty(table.Subtitle)) TextRow(table.Subtitle, 0);
        foreach (var (label, value) in table.Summary)
        {
            sheet.Append($"""<row r="{rowNo}">{Str(1, rowNo, label, 1)}{Str(2, rowNo, value, 0)}</row>""");
            rowNo++;
        }
        rowNo++; // blank line

        sheet.Append($"""<row r="{rowNo}">""");
        for (var c = 0; c < table.Columns.Count; c++)
            sheet.Append(Str(c + 1, rowNo, table.Columns[c].Header, 2));
        sheet.Append("</row>");
        rowNo++;

        foreach (var row in table.Rows)
        {
            sheet.Append($"""<row r="{rowNo}">""");
            for (var c = 0; c < table.Columns.Count; c++)
            {
                if (row.Values[c] is long l)
                    sheet.Append($"""<c r="{Col(c + 1)}{rowNo}" s="3"><v>{l}</v></c>""");
                else
                    sheet.Append(Str(c + 1, rowNo, row.Cells[c], 0));
            }
            sheet.Append("</row>");
            rowNo++;
        }
        sheet.Append("</sheetData></worksheet>");

        const string contentTypes = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
            <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
            <Default Extension="xml" ContentType="application/xml"/>
            <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
            <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
            <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
            </Types>
            """;
        const string rootRels = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """;
        const string workbook = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
            <sheets><sheet name="Report" sheetId="1" r:id="rId1"/></sheets>
            </workbook>
            """;
        const string workbookRels = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
            <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
            </Relationships>
            """;
        // cellXfs: 0 normal, 1 bold, 2 bold + grey fill, 3 number with thousands separator
        const string styles = """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
            <fonts count="2"><font><sz val="11"/><name val="Tahoma"/></font><font><b/><sz val="11"/><name val="Tahoma"/></font></fonts>
            <fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFE6ECF2"/></patternFill></fill></fills>
            <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
            <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
            <cellXfs count="4">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
            <xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/>
            <xf numFmtId="3" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            </cellXfs>
            </styleSheet>
            """;

        if (File.Exists(path)) File.Delete(path);
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        Add(zip, "[Content_Types].xml", contentTypes);
        Add(zip, "_rels/.rels", rootRels);
        Add(zip, "xl/workbook.xml", workbook);
        Add(zip, "xl/_rels/workbook.xml.rels", workbookRels);
        Add(zip, "xl/styles.xml", styles);
        Add(zip, "xl/worksheets/sheet1.xml", sheet.ToString());
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write(content.TrimStart());
    }

    private static string Str(int col, int row, string text, int style) =>
        $"""<c r="{Col(col)}{row}" s="{style}" t="inlineStr"><is><t xml:space="preserve">{SecurityElement.Escape(text) ?? ""}</t></is></c>""";

    private static string Col(int n)
    {
        var s = "";
        while (n > 0) { n--; s = (char)('A' + n % 26) + s; n /= 26; }
        return s;
    }

    // ================= PDF =================

    public void ExportPdf(ReportTable table, string path)
    {
        if (PdfWriterOverride != null)
        {
            PdfWriterOverride(table, path);
            return;
        }

        QuestPDF.Settings.License = LicenseType.Community;
        var fonts = PdfFontFamilies;

        Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(24);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(x => x.FontFamily(fonts).FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text(table.Title).FontSize(16).Bold();
                    if (!string.IsNullOrEmpty(table.Subtitle))
                        col.Item().Text(table.Subtitle).FontSize(10).FontColor(Colors.Grey.Darken2);
                    col.Item().PaddingBottom(6);
                });

                page.Content().Column(col =>
                {
                    foreach (var (label, value) in table.Summary)
                        col.Item().Text(t => { t.Span(label + ": ").Bold(); t.Span(value); });

                    col.Item().PaddingTop(8).Table(t =>
                    {
                        t.ColumnsDefinition(cd =>
                        {
                            foreach (var c in table.Columns) cd.RelativeColumn((float)c.Weight);
                        });
                        t.Header(h =>
                        {
                            foreach (var c in table.Columns)
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text(c.Header).Bold();
                        });
                        foreach (var row in table.Rows)
                            foreach (var cell in row.Cells)
                                t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(cell);
                    });
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        }).GeneratePdf(path);
    }
}
