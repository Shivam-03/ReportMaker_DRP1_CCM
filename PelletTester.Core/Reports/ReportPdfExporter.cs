using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace PelletTester.Core.Reports;

/// <summary>Exports the report text to PDF with PDFsharp, using the same pagination as the printout.</summary>
public static class ReportPdfExporter
{
    public const string FontName = "Courier New";
    private static readonly object InitLock = new();
    private static bool _initialized;

    /// <param name="reportText">Text from <see cref="ReportTextBuilder"/>.</param>
    /// <param name="path">Output file; folder is created if needed.</param>
    /// <param name="title">PDF document title.</param>
    /// <param name="chartImages">Optional PNG images (e.g. histogram) appended on extra pages ("Include charts in PDF").</param>
    public static void Export(string reportText, string path, string title, IReadOnlyList<byte[]>? chartImages = null)
    {
        EnsureFontResolver();
        var layout = ReportPageLayout.Create(reportText);

        using var doc = new PdfDocument();
        doc.Info.Title = title;
        doc.Info.Creator = "PelletTester";

        var font = new XFont(FontName, layout.FontSize, XFontStyleEx.Regular);
        double left = ReportPageLayout.MarginPt;
        double top = ReportPageLayout.MarginPt;
        double bottom = ReportPageLayout.A4HeightPt - ReportPageLayout.MarginPt;
        double right = ReportPageLayout.A4WidthPt - ReportPageLayout.MarginPt;

        int pageCount = layout.Pages.Count + (chartImages?.Count ?? 0);
        int pageNo = 0;
        foreach (var lines in layout.Pages)
        {
            pageNo++;
            var page = NewPage(doc);
            using var gfx = XGraphics.FromPdfPage(page);
            double y = top;
            foreach (var line in lines)
            {
                if (line.Length > 0)
                    gfx.DrawString(line, font, XBrushes.Black, new XPoint(left, y + layout.FontSize));
                y += layout.LineHeight;
            }
            DrawFooter(gfx, font, layout, pageNo, pageCount, right, bottom);
        }

        foreach (var png in chartImages ?? [])
        {
            pageNo++;
            var page = NewPage(doc);
            using var gfx = XGraphics.FromPdfPage(page);
            using var stream = new MemoryStream(png);
            using var image = XImage.FromStream(stream);
            double maxW = right - left;
            double maxH = (bottom - top) * 0.6;
            double scale = Math.Min(maxW / image.PointWidth, maxH / image.PointHeight);
            gfx.DrawImage(image, left, top, image.PointWidth * scale, image.PointHeight * scale);
            DrawFooter(gfx, font, layout, pageNo, pageCount, right, bottom);
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        doc.Save(path);
    }

    private static PdfPage NewPage(PdfDocument doc)
    {
        var page = doc.AddPage();
        page.Width = XUnit.FromPoint(ReportPageLayout.A4WidthPt);
        page.Height = XUnit.FromPoint(ReportPageLayout.A4HeightPt);
        return page;
    }

    private static void DrawFooter(XGraphics gfx, XFont font, ReportPageLayout layout, int page, int count, double right, double bottom)
    {
        string footer = ReportPageLayout.PageFooter(page, count);
        double width = footer.Length * layout.FontSize * ReportPageLayout.CharWidthEm;
        gfx.DrawString(footer, font, XBrushes.Black, new XPoint(right - width, bottom));
    }

    private static void EnsureFontResolver()
    {
        lock (InitLock)
        {
            if (_initialized) return;
            if (GlobalFontSettings.FontResolver is null)
                GlobalFontSettings.FontResolver = new MonospaceFontResolver();
            _initialized = true;
        }
    }
}

/// <summary>
/// Font resolver for the PDFsharp "Core" build: maps every request to Courier New from the Windows fonts folder
/// (falls back to a Linux monospace font so the unit tests also run on build servers).
/// </summary>
internal sealed class MonospaceFontResolver : IFontResolver
{
    private const string Regular = "mono-regular";
    private const string Bold = "mono-bold";

    private static readonly string[] RegularCandidates =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "cour.ttf"),
        @"C:\Windows\Fonts\cour.ttf",
        "/usr/share/fonts/truetype/msttcorefonts/cour.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationMono-Regular.ttf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf",
    ];

    private static readonly string[] BoldCandidates =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "courbd.ttf"),
        @"C:\Windows\Fonts\courbd.ttf",
        "/usr/share/fonts/truetype/msttcorefonts/courbd.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationMono-Bold.ttf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf",
    ];

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
        new(bold ? Bold : Regular);

    public byte[]? GetFont(string faceName)
    {
        var candidates = faceName == Bold ? BoldCandidates.Concat(RegularCandidates) : RegularCandidates;
        foreach (var file in candidates)
        {
            if (!string.IsNullOrEmpty(file) && File.Exists(file))
                return File.ReadAllBytes(file);
        }
        throw new FileNotFoundException("No monospace TrueType font found (Courier New: C:\\Windows\\Fonts\\cour.ttf).");
    }
}
