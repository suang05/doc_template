using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;
using SmkDoc.Infrastructure.Rendering;
using SmkDoc.Infrastructure.Storage;
using UglyToad.PdfPig;
using Xunit;

namespace SmkDoc.Tests.Rendering;

public sealed class DocumentEnginesFormatTests
{
    [Fact]
    public async Task HtmlRenderEngine_Should_Render_Thai_Typography_Filters_And_Enforce_LoopLimit()
    {
        var engine = new HtmlRenderEngine();
        const string htmlTemplate =
            """
            <h1>{{ customer.name }}</h1>
            <p>{{ amount | baht_text }}</p>
            <img src="{{ code | qrcode 128 }}" />
            """;

        await using var templateStream = new MemoryStream(Encoding.UTF8.GetBytes(htmlTemplate));
        await using var output = new HybridSpoolStream();

        await engine.RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = templateStream,
                BoundData = CreateBoundContext(),
                EffectiveProfile = new RenderProfileDto { DefaultLocale = "th-TH", DefaultTimeZone = "Asia/Bangkok" },
                OutputFormat = OutputFormat.Html,
                TenantFonts = [],
            },
            output,
            CancellationToken.None);

        output.Rewind();
        using var reader = new StreamReader(output, Encoding.UTF8, leaveOpen: true);
        var rendered = await reader.ReadToEndAsync();

        Assert.Contains("<html lang=\"th\">", rendered, StringComparison.Ordinal);
        Assert.Contains("letter-spacing: normal !important;", rendered, StringComparison.Ordinal);
        Assert.Contains("บริษัท สมาร์ท จำกัด", rendered, StringComparison.Ordinal);
        Assert.Contains("หนึ่งพันสองร้อยห้าสิบบาทห้าสิบสตางค์", rendered, StringComparison.Ordinal);
        Assert.Contains("data:image/svg+xml;base64,", rendered, StringComparison.Ordinal);

        await using var infiniteLoop = new MemoryStream("{{ for i in 1..20000 }}{{ i }}{{ end }}"u8.ToArray());
        await using var loopOutput = new MemoryStream();
        await Assert.ThrowsAsync<DomainValidationException>(() => engine.RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = infiniteLoop,
                BoundData = CreateBoundContext(),
                EffectiveProfile = new RenderProfileDto(),
                OutputFormat = OutputFormat.Html,
                TenantFonts = [],
            },
            loopOutput,
            CancellationToken.None));
    }

    [Fact]
    public async Task DocxRenderEngine_Should_Expand_TableRows_With_Zero_OpenXmlValidator_Errors()
    {
        var engine = new DocxRenderEngine();
        await using var templateStream = BuildDocxTableTemplate();
        await using var output = new HybridSpoolStream();

        await engine.RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = templateStream,
                BoundData = CreateBoundContext(),
                EffectiveProfile = new RenderProfileDto(),
                OutputFormat = OutputFormat.Docx,
                TenantFonts = [],
            },
            output,
            CancellationToken.None);

        output.Rewind();
        using var resultDoc = WordprocessingDocument.Open(output, isEditable: false);
        var validator = new OpenXmlValidator(FileFormatVersions.Office2019);
        var errors = validator.Validate(resultDoc).ToList();

        Assert.Empty(errors);
        var bodyText = resultDoc.MainDocumentPart!.Document!.Body!.InnerText;
        Assert.DoesNotContain("{{", bodyText, StringComparison.Ordinal);
        Assert.Contains("บริษัท สมาร์ท จำกัด", bodyText, StringComparison.Ordinal);
        Assert.Contains("SKU-01", bodyText, StringComparison.Ordinal);
        Assert.Contains("SKU-02", bodyText, StringComparison.Ordinal);
        var rows = resultDoc.MainDocumentPart.Document.Body.Descendants<TableRow>().ToList();
        Assert.Equal(3, rows.Count); // 1 header + 2 expanded data rows
    }

    [Fact]
    public async Task XlsxRenderEngine_Should_Expand_Rows_Preserving_Numeric_Types_And_Export_Csv()
    {
        var engine = new XlsxRenderEngine();
        await using var templateStream = BuildXlsxLoopTemplate();
        await using var xlsxOut = new HybridSpoolStream();

        await engine.RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = templateStream,
                BoundData = CreateBoundContext(),
                EffectiveProfile = new RenderProfileDto(),
                OutputFormat = OutputFormat.Xlsx,
                TenantFonts = [],
            },
            xlsxOut,
            CancellationToken.None);

        xlsxOut.Rewind();
        using (var wb = new XLWorkbook(xlsxOut))
        {
            var ws = wb.Worksheet(1);
            Assert.Equal("SKU-01", ws.Cell(2, 1).GetString());
            Assert.True(ws.Cell(2, 2).Value.IsNumber);
            Assert.Equal(500.25, ws.Cell(2, 2).GetDouble(), precision: 2);
            Assert.Equal("SKU-02", ws.Cell(3, 1).GetString());
            Assert.Equal(750.25, ws.Cell(3, 2).GetDouble(), precision: 2);
        }

        templateStream.Position = 0;
        await using var csvOut = new HybridSpoolStream();
        await engine.RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = templateStream,
                BoundData = CreateBoundContext(),
                EffectiveProfile = new RenderProfileDto(),
                OutputFormat = OutputFormat.Csv,
                TenantFonts = [],
            },
            csvOut,
            CancellationToken.None);

        csvOut.Rewind();
        using var csvReader = new StreamReader(csvOut, Encoding.UTF8, leaveOpen: true);
        var csv = await csvReader.ReadToEndAsync();
        Assert.Contains("SKU-01,500.25", csv, StringComparison.Ordinal);
        Assert.Contains("SKU-02,750.25", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void PdfPig_Should_Validate_Minimal_Pdf_Magic_Bytes_And_Extract_Text()
    {
        var pdfBytes = BuildMinimalValidPdf("SMKDOC-PDF-OK");
        using var ms = new MemoryStream(pdfBytes);
        Assert.Equal("%PDF-1.", Encoding.ASCII.GetString(pdfBytes, 0, 7));

        using var pdf = PdfDocument.Open(ms);
        Assert.Equal(1, pdf.NumberOfPages);
        Assert.Contains("SMKDOC-PDF-OK", pdf.GetPage(1).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DocxAndXlsx_Should_Enforce_MaxLoopIterations_10000()
    {
        var hugeItems = Enumerable.Range(1, 10_001)
            .Select(i => (object?)new Dictionary<string, object?> { ["sku"] = $"SKU-{i}", ["amount"] = 1m })
            .ToList();
        var bound = new BoundDataContext
        {
            RootVariables = new Dictionary<string, object?>
            {
                ["customer"] = new Dictionary<string, object?> { ["name"] = "OverLimit" },
                ["items"] = hugeItems,
            },
            Datasets = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(),
            StrictVariables = false,
        };

        await using var docxTemplate = BuildDocxTableTemplate();
        await using var docxOut = new MemoryStream();
        await Assert.ThrowsAsync<DomainValidationException>(() => new DocxRenderEngine().RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = docxTemplate,
                BoundData = bound,
                EffectiveProfile = new RenderProfileDto(),
                OutputFormat = OutputFormat.Docx,
                TenantFonts = [],
            },
            docxOut,
            CancellationToken.None));

        await using var xlsxTemplate = BuildXlsxLoopTemplate();
        await using var xlsxOut = new MemoryStream();
        await Assert.ThrowsAsync<DomainValidationException>(() => new XlsxRenderEngine().RenderAsync(
            new RenderEngineInput
            {
                TemplateStream = xlsxTemplate,
                BoundData = bound,
                EffectiveProfile = new RenderProfileDto(),
                OutputFormat = OutputFormat.Xlsx,
                TenantFonts = [],
            },
            xlsxOut,
            CancellationToken.None));
    }

    private static BoundDataContext CreateBoundContext() =>
        new()
        {
            RootVariables = new Dictionary<string, object?>
            {
                ["customer"] = new Dictionary<string, object?> { ["name"] = "บริษัท สมาร์ท จำกัด" },
                ["amount"] = 1250.50m,
                ["code"] = "INV-2026-001",
                ["items"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["sku"] = "SKU-01", ["amount"] = 500.25m },
                    new Dictionary<string, object?> { ["sku"] = "SKU-02", ["amount"] = 750.25m },
                },
            },
            Datasets = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(),
            StrictVariables = false,
        };

    private static MemoryStream BuildDocxTableTemplate()
    {
        var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, autoSave: true))
        {
            var mainPart = doc.AddMainDocumentPart();
            var body = new Body();
            body.AppendChild(new Paragraph(new Run(new Text("Customer: {{ customer.name }}"))));

            var table = new Table(
                new TableProperties(),
                new TableGrid(new GridColumn(), new GridColumn()),
                new TableRow(new TableCell(new Paragraph(new Run(new Text("SKU")))), new TableCell(new Paragraph(new Run(new Text("Amount"))))),
                new TableRow(new TableCell(new Paragraph(new Run(new Text("{{ for item in items }}")))), new TableCell(new Paragraph())),
                new TableRow(new TableCell(new Paragraph(new Run(new Text("{{ item.sku }}")))), new TableCell(new Paragraph(new Run(new Text("{{ item.amount }}"))))),
                new TableRow(new TableCell(new Paragraph(new Run(new Text("{{ end }}")))), new TableCell(new Paragraph())));

            body.AppendChild(table);
            mainPart.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(body);
            mainPart.Document.Save();
        }

        ms.Position = 0;
        return ms;
    }

    private static MemoryStream BuildXlsxLoopTemplate()
    {
        var ms = new MemoryStream();
        using (var wb = new XLWorkbook())
        {
            var ws = wb.Worksheets.Add("Invoice");
            ws.Cell(1, 1).Value = "SKU";
            ws.Cell(1, 2).Value = "Amount";
            ws.Cell(2, 1).Value = "{{ for item in items }}";
            ws.Cell(3, 1).Value = "{{ item.sku }}";
            ws.Cell(3, 2).Value = "{{ item.amount }}";
            ws.Cell(4, 1).Value = "{{ end }}";
            wb.SaveAs(ms);
        }

        ms.Position = 0;
        return ms;
    }

    private static byte[] BuildMinimalValidPdf(string text)
    {
        var content = $"BT /F1 12 Tf 72 720 Td ({text}) Tj ET";
        var sb = new StringBuilder();
        var offsets = new List<int>();
        sb.Append("%PDF-1.4\n");

        void AppendObj(int num, string body)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append(CultureInfo.InvariantCulture, $"{num} 0 obj\n{body}\nendobj\n");
        }

        AppendObj(1, "<< /Type /Catalog /Pages 2 0 R >>");
        AppendObj(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        AppendObj(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>");
        AppendObj(4, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        AppendObj(5, $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}\nendstream");

        var xrefOffset = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
