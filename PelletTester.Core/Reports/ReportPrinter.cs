using System.Drawing;
using System.Drawing.Printing;
using System.Runtime.Versioning;

namespace PelletTester.Core.Reports;

/// <summary>Prints the report text with System.Drawing.Printing (A4 portrait, 15 mm margins, "Page x of y").</summary>
[SupportedOSPlatform("windows")]
public sealed class ReportPrinter : IDisposable
{
    public const string FontName = "Courier New";

    private readonly ReportPageLayout _layout;
    private readonly PrintDocument _document;
    private Font? _font;
    private int _page;

    public ReportPrinter(string reportText, string documentName)
    {
        _layout = ReportPageLayout.Create(reportText);
        _document = new PrintDocument { DocumentName = documentName };

        var a4 = _document.PrinterSettings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.A4);
        _document.DefaultPageSettings.PaperSize = a4 ?? new PaperSize("A4", 827, 1169);
        _document.DefaultPageSettings.Landscape = false;
        int margin = (int)Math.Round(15 / 25.4 * 100); // hundredths of an inch
        _document.DefaultPageSettings.Margins = new Margins(margin, margin, margin, margin);
        _document.OriginAtMargins = false;

        _document.BeginPrint += (_, _) =>
        {
            _page = 0;
            _font?.Dispose();
            _font = new Font(FontName, (float)_layout.FontSize, FontStyle.Regular, GraphicsUnit.Point);
        };
        _document.PrintPage += OnPrintPage;
        _document.EndPrint += (_, _) =>
        {
            _font?.Dispose();
            _font = null;
        };
    }

    /// <summary>The document for PrintDialog / PrintPreviewDialog.</summary>
    public PrintDocument Document => _document;

    public int PageCount => _layout.Pages.Count;

    private void OnPrintPage(object? sender, PrintPageEventArgs e)
    {
        var g = e.Graphics!;
        var font = _font!;
        g.PageUnit = GraphicsUnit.Point;
        float lineHeight = (float)_layout.LineHeight;

        // MarginBounds are in hundredths of an inch; the graphics now uses points.
        float left = e.MarginBounds.Left * 0.72f;
        float top = e.MarginBounds.Top * 0.72f;
        float bottom = e.MarginBounds.Bottom * 0.72f;

        // Physical printers cannot print to the edge: GDI+ origin is the printable area, compensate.
        left -= e.PageSettings.HardMarginX * 0.72f;
        top -= e.PageSettings.HardMarginY * 0.72f;
        bottom -= e.PageSettings.HardMarginY * 0.72f;

        using var format = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap };
        float y = top;
        foreach (var line in _layout.Pages[_page])
        {
            g.DrawString(line, font, Brushes.Black, left, y, format);
            y += lineHeight;
        }

        string footer = ReportPageLayout.PageFooter(_page + 1, PageCount);
        float footerWidth = footer.Length * (float)(_layout.FontSize * ReportPageLayout.CharWidthEm);
        float right = left + (float)ReportPageLayout.ContentWidthPt;
        g.DrawString(footer, font, Brushes.Black, right - footerWidth, bottom - lineHeight, format);

        _page++;
        e.HasMorePages = _page < PageCount;
        if (!e.HasMorePages) _page = 0; // allow preview followed by print
    }

    public void Dispose()
    {
        _font?.Dispose();
        _document.Dispose();
    }
}
