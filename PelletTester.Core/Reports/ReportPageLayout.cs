namespace PelletTester.Core.Reports;

/// <summary>
/// Shared pagination for print and PDF, so both produce identical pages (A4 portrait, 15 mm margins).
/// All sizes are in points (1/72 inch).
/// </summary>
public sealed class ReportPageLayout
{
    public const double PointsPerMm = 72.0 / 25.4;
    public const double A4WidthPt = 210 * PointsPerMm;
    public const double A4HeightPt = 297 * PointsPerMm;
    public const double MarginPt = 15 * PointsPerMm;
    public const double MaxFontSize = 9.0;
    public const double MinFontSize = 6.0;

    /// <summary>Courier New: every glyph advance is 0.6 em.</summary>
    public const double CharWidthEm = 0.6;
    public const double LineSpacing = 1.15;

    private ReportPageLayout(double fontSize, int linesPerPage, IReadOnlyList<IReadOnlyList<string>> pages)
    {
        FontSize = fontSize;
        LinesPerPage = linesPerPage;
        Pages = pages;
    }

    public double FontSize { get; }
    public double LineHeight => FontSize * LineSpacing;
    public int LinesPerPage { get; }
    public IReadOnlyList<IReadOnlyList<string>> Pages { get; }

    public static double ContentWidthPt => A4WidthPt - 2 * MarginPt;

    /// <summary>Content height left for report lines (the page footer takes two lines).</summary>
    public static double ContentHeightPt(double fontSize) => A4HeightPt - 2 * MarginPt - 2 * fontSize * LineSpacing;

    public static string[] SplitLines(string text) =>
        text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');

    /// <summary>
    /// Chooses the font size (max 9 pt, smaller if the widest line would not fit) and splits the text into pages.
    /// A section heading is never left alone at the bottom of a page.
    /// </summary>
    public static ReportPageLayout Create(string reportText)
    {
        var lines = SplitLines(reportText);
        int widest = Math.Max(1, lines.Max(l => l.Length));
        double fontSize = Math.Clamp(ContentWidthPt / (widest * CharWidthEm), MinFontSize, MaxFontSize);
        fontSize = Math.Floor(fontSize * 10) / 10;

        int linesPerPage = Math.Max(10, (int)Math.Floor(ContentHeightPt(fontSize) / (fontSize * LineSpacing)));

        var pages = new List<IReadOnlyList<string>>();
        int index = 0;
        while (index < lines.Length)
        {
            int take = Math.Min(linesPerPage, lines.Length - index);
            if (index + take < lines.Length)
            {
                // Move a trailing heading (non-indented line after a blank line) to the next page.
                int last = index + take - 1;
                if (take > 2 && IsHeading(lines, last))
                    take--;
            }
            pages.Add(lines.Skip(index).Take(take).ToArray());
            index += take;
        }
        if (pages.Count == 0) pages.Add([]);
        return new ReportPageLayout(fontSize, linesPerPage, pages);
    }

    private static bool IsHeading(string[] lines, int i) =>
        lines[i].Length > 0 && lines[i][0] != ' ' && i > 0 && lines[i - 1].Length == 0;

    public static string PageFooter(int page, int pageCount) => $"Page {page} of {pageCount}";
}
