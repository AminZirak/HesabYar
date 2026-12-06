using Android.Graphics.Pdf;
using Android.Text;
using HesabYar.Core.Services;

namespace HesabYar.App.Platforms.Droid;

/// <summary>
/// Writes a report to PDF with Android's own PdfDocument and text engine (QuestPDF does not support Android).
/// Android shapes Persian/Arabic text correctly; the bundled Vazirmatn font is used when present.
/// </summary>
public static class AndroidPdfWriter
{
    private const int PageW = 842, PageH = 595;   // A4 landscape, in points
    private const int Margin = 24, FooterH = 22;

    public static void Write(ReportTable table, string path)
    {
        var regular = LoadFont("Vazirmatn-Regular.ttf", global::Android.Graphics.TypefaceStyle.Normal);
        var bold = LoadFont("Vazirmatn-Bold.ttf", global::Android.Graphics.TypefaceStyle.Bold);

        var normal = NewPaint(regular, 10, global::Android.Graphics.Color.Black);
        var strong = NewPaint(bold, 10, global::Android.Graphics.Color.Black);
        var titlePaint = NewPaint(bold, 16, global::Android.Graphics.Color.Black);
        var subPaint = NewPaint(regular, 10, global::Android.Graphics.Color.Argb(255, 90, 90, 90));
        var footerPaint = NewPaint(regular, 9, global::Android.Graphics.Color.Argb(255, 90, 90, 90));
        var line = new global::Android.Graphics.Paint { StrokeWidth = 0.5f, Color = global::Android.Graphics.Color.Argb(255, 200, 200, 200) };
        var headBack = new global::Android.Graphics.Paint { Color = global::Android.Graphics.Color.Argb(255, 235, 235, 235) };

        var contentW = PageW - 2 * Margin;
        var bottom = PageH - Margin - FooterH;

        // column widths from weights; the first column is on the right (right-to-left)
        var totalWeight = table.Columns.Sum(c => c.Weight);
        var widths = table.Columns.Select(c => (int)Math.Floor(contentW * c.Weight / totalWeight)).ToArray();
        var xRight = new int[widths.Length];
        var edge = PageW - Margin;
        for (var i = 0; i < widths.Length; i++) { xRight[i] = edge; edge -= widths[i]; }

        using var doc = new PdfDocument();
        PdfDocument.Page? page = null;
        global::Android.Graphics.Canvas? canvas = null;
        var pageNo = 0;
        float y = 0;

        void NewPage()
        {
            if (page != null) { DrawFooter(canvas!, pageNo, footerPaint); doc.FinishPage(page); }
            pageNo++;
            var info = new PdfDocument.PageInfo.Builder(PageW, PageH, pageNo).Create();
            page = doc.StartPage(info);
            canvas = page.Canvas;
            y = Margin;
        }

        float Draw(string text, global::Android.Text.TextPaint paint, int x, int width, float top)
        {
            var layout = Make(text, paint, width);
            canvas!.Save();
            canvas.Translate(x, top);
            layout.Draw(canvas);
            canvas.Restore();
            return layout.Height;
        }

        void DrawHeaderRow()
        {
            var h = table.Columns.Select((c, i) => Make(c.Header, strong, widths[i] - 8).Height).DefaultIfEmpty(12).Max() + 8;
            canvas!.DrawRect(Margin, y, PageW - Margin, y + h, headBack);
            for (var i = 0; i < table.Columns.Count; i++)
                Draw(table.Columns[i].Header, strong, xRight[i] - widths[i] + 4, widths[i] - 8, y + 4);
            y += h;
        }

        NewPage();
        y += Draw(table.Title, titlePaint, Margin, contentW, y);
        if (!string.IsNullOrEmpty(table.Subtitle)) y += Draw(table.Subtitle, subPaint, Margin, contentW, y);
        y += 6;

        foreach (var (label, value) in table.Summary)
        {
            var h = Make($"{label}: {value}", strong, contentW).Height;
            if (y + h > bottom) NewPage();
            // label in bold, value in regular, on one line (right to left)
            var text = new global::Android.Text.SpannableString($"{label}: {value}");
            text.SetSpan(new global::Android.Text.Style.StyleSpan(global::Android.Graphics.TypefaceStyle.Bold), 0, label.Length + 1,
                global::Android.Text.SpanTypes.ExclusiveExclusive);
            var layout = Make(text, normal, contentW);
            canvas!.Save(); canvas.Translate(Margin, y); layout.Draw(canvas); canvas.Restore();
            y += layout.Height;
        }
        y += 8;

        DrawHeaderRow();
        foreach (var row in table.Rows)
        {
            var layouts = row.Cells.Select((c, i) => Make(c ?? "", normal, widths[Math.Min(i, widths.Length - 1)] - 8)).ToList();
            var h = layouts.Select(l => l.Height).DefaultIfEmpty(12).Max() + 6;
            if (y + h > bottom)
            {
                NewPage();
                DrawHeaderRow();
            }
            for (var i = 0; i < layouts.Count && i < widths.Length; i++)
            {
                canvas!.Save();
                canvas.Translate(xRight[i] - widths[i] + 4, y + 3);
                layouts[i].Draw(canvas);
                canvas.Restore();
            }
            y += h;
            canvas!.DrawLine(Margin, y, PageW - Margin, y, line);
        }

        DrawFooter(canvas!, pageNo, footerPaint);
        doc.FinishPage(page!);

        using var fs = File.Create(path);
        doc.WriteTo(fs);
    }

    private static void DrawFooter(global::Android.Graphics.Canvas canvas, int pageNo, global::Android.Text.TextPaint paint)
    {
        var text = TextTools.ToPersianDigits(pageNo.ToString());
        var w = paint.MeasureText(text);
        canvas.DrawText(text, (PageW - w) / 2f, PageH - Margin + 4, paint);
    }

    private static StaticLayout Make(Java.Lang.ICharSequence text, global::Android.Text.TextPaint paint, int width) =>
        StaticLayout.Builder.Obtain(text, 0, text.Length(), paint, Math.Max(width, 10))!
            .SetAlignment(global::Android.Text.Layout.Alignment.AlignNormal!)!
            .SetTextDirection(TextDirectionHeuristics.Rtl)!
            .Build()!;

    private static StaticLayout Make(string text, global::Android.Text.TextPaint paint, int width) =>
        Make(new Java.Lang.String(text), paint, width);

    private static global::Android.Text.TextPaint NewPaint(global::Android.Graphics.Typeface face, float size, global::Android.Graphics.Color color) =>
        MakePaint(face, size, color);

    private static global::Android.Text.TextPaint MakePaint(global::Android.Graphics.Typeface face, float size, global::Android.Graphics.Color color)
    {
        var paint = new global::Android.Text.TextPaint(global::Android.Graphics.PaintFlags.AntiAlias) { TextSize = size, Color = color };
        paint.SetTypeface(face);
        return paint;
    }

    private static global::Android.Graphics.Typeface LoadFont(string asset, global::Android.Graphics.TypefaceStyle fallback)
    {
        try
        {
            return global::Android.Graphics.Typeface.CreateFromAsset(global::Android.App.Application.Context.Assets, asset)!;
        }
        catch
        {
            return global::Android.Graphics.Typeface.DefaultFromStyle(fallback)!;
        }
    }
}
