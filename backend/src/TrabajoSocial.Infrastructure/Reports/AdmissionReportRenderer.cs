using ClosedXML.Excel;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using TrabajoSocial.Application.Reports;
using static TrabajoSocial.Infrastructure.Reports.AdmissionReportLayout;

namespace TrabajoSocial.Infrastructure.Reports;

/// <summary>
/// Relación por vulnerabilidad (admisiones por género y edad) en PDF (Carta horizontal, como la hoja en papel) y en
/// Excel (una hoja con las mismas columnas, lista para imprimir o copiar a otro consolidado).
/// </summary>
internal sealed class AdmissionReportRenderer : IAdmissionReportRenderer
{
    // =========================================================================================
    // Excel
    // =========================================================================================

    private const int FirstHeaderRow = 5;

    public byte[] RenderExcel(AdmissionReportPrint print)
    {
        var report = print.Report;
        var lastColumn = Columns.Length + 1;

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Relación por vulnerabilidad");
        sheet.Style.Font.FontName = "Calibri";
        sheet.Style.Font.FontSize = 10;

        // Texto a lo ancho de la tabla: se escribe en la primera celda y se combina la fila.
        IXLRange WideRow(int row, string text)
        {
            sheet.Cell(row, 1).Value = text;
            return sheet.Range(row, 1, row, lastColumn).Merge();
        }

        void TitleRow(int row, string text, bool bold, double size)
        {
            var range = WideRow(row, text);
            range.Style.Font.Bold = bold;
            range.Style.Font.FontSize = size;
            range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        TitleRow(1, print.InstitutionName.Trim().ToUpperInvariant(), bold: true, 12);
        TitleRow(2, Title, bold: true, 11);
        TitleRow(3, $"Período: {report.Period} · {SocialWorkerLine(report)}", bold: false, 10);

        // Encabezado en dos filas, como la hoja: el mes sobre "Fecha", "Género" y "Condición" sobre
        // sus columnas, y MA, MAM, HA y HAM ocupando las dos filas.
        var top = FirstHeaderRow;
        sheet.Cell(top, 1).Value = report.Month;
        sheet.Cell(top + 1, 1).Value = DateHeader;
        var column = 2;
        foreach (var group in Groups)
        {
            var range = group.BothRows
                ? sheet.Range(top, column, top + 1, column)
                : sheet.Range(top, column, top, column + group.Span - 1);
            if (group.BothRows || group.Span > 1)
            {
                range.Merge();
            }

            sheet.Cell(top, column).Value = group.Title; // solo la primera celda: las demás quedan bajo la combinación
            column += group.Span;
        }

        for (var i = 0; i < Columns.Length; i++)
        {
            if (!BothRowsColumns.Contains(i))
            {
                sheet.Cell(top + 1, i + 2).Value = Columns[i].Header;
            }
        }

        var header = sheet.Range(top, 1, top + 1, lastColumn);
        header.Style.Font.Bold = true;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        header.Style.Alignment.WrapText = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
        sheet.Row(top).Height = 28;

        var row = top + 2;
        foreach (var line in Rows(report))
        {
            sheet.Cell(row, 1).Value = line.Label;
            for (var i = 0; i < Columns.Length; i++)
            {
                sheet.Cell(row, i + 2).Value = Columns[i].Value(line.Counts);
            }

            var cells = sheet.Range(row, 1, row, lastColumn);
            if (line.Kind != RowKind.Day)
            {
                cells.Style.Font.Bold = true;
                cells.Style.Fill.BackgroundColor = XLColor.FromHtml(line.Kind == RowKind.GrandTotal ? "#CBD5E1" : "#F1F5F9");
            }

            sheet.Cell(row, 1).Style.Alignment.Horizontal = line.Kind == RowKind.Day
                ? XLAlignmentHorizontalValues.Left
                : XLAlignmentHorizontalValues.Center;
            row++;
        }

        var table = sheet.Range(top, 1, row - 1, lastColumn);
        table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        sheet.Range(top + 2, 2, row - 1, lastColumn).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        row++;
        foreach (var legend in Legend)
        {
            var range = WideRow(row, legend);
            range.Style.Font.FontSize = 9;
            range.Style.Font.FontColor = XLColor.FromHtml("#475569");
            row++;
        }

        if (report.Incomplete.Count > 0)
        {
            row++;
            var note = WideRow(row, $"{report.Incomplete.Count} ingreso(s) sin sexo, fecha de nacimiento o tipo de condición: " +
                                    "solo cuentan en Admisión. Complételos en Entrevista preliminar → Consultar.");
            note.Style.Font.FontSize = 9;
            note.Style.Font.FontColor = XLColor.FromHtml("#B45309");
        }

        // Con dos meses el encabezado ("Noviembre – Diciembre 2026") es más largo que los días.
        sheet.Column(1).Width = Math.Max(18, report.Month.Length + 3);
        for (var i = 0; i < Columns.Length; i++)
        {
            sheet.Column(i + 2).Width = IsTotalColumn(i) ? 9.5 : 6.5;
        }

        sheet.SheetView.FreezeRows(top + 1);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.PaperSize = XLPaperSize.LetterPaper;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(top, top + 1);
        sheet.PageSetup.Margins.Left = 0.4;
        sheet.PageSetup.Margins.Right = 0.4;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // =========================================================================================
    // PDF
    // =========================================================================================

    private static class Pdf
    {
        // Carta horizontal: 792 x 612 puntos.
        public const double PageWidth = 792;
        public const double PageHeight = 612;
        public const double Margin = 30;
        public const double ContentWidth = PageWidth - 2 * Margin;
        /// <summary>Ancho de "Fecha": cabe el encabezado de dos meses ("Diciembre 2026 – Enero 2027") y "MIÉRCOLES 30/11".</summary>
        public const double DateColumn = 108;

        /// <summary>Las columnas de total ("Hombre M", "Admisión") son más anchas que las de cantidades.</summary>
        public const double TotalColumn = 44;

        private static readonly double ValueColumn = (ContentWidth - DateColumn - 3 * TotalColumn) / (Columns.Length - 3);

        public static double Width(int column) => IsTotalColumn(column) ? TotalColumn : ValueColumn;

        /// <summary>Borde izquierdo de una columna de valores.</summary>
        public static double X(int column) => Margin + DateColumn + Enumerable.Range(0, column).Sum(Width);

        public const double MaxHeaderImageHeight = 46;
        public const double HeaderRowHeight = 15;
        public const double RowHeight = 14.5;

        /// <summary>Las filas se achican hasta este alto para que el reporte quepa en una hoja.</summary>
        public const double MinRowHeight = 10.5;

        public const double FooterHeight = 34;
    }

    private static readonly XPen GridPen = new(XColor.FromArgb(120, 120, 120), 0.5);
    private static readonly XBrush HeaderFill = new XSolidBrush(XColor.FromArgb(226, 232, 240));
    private static readonly XBrush WeekFill = new XSolidBrush(XColor.FromArgb(241, 245, 249));
    private static readonly XBrush GrandFill = new XSolidBrush(XColor.FromArgb(203, 213, 225));
    private static readonly XBrush ZeroBrush = new XSolidBrush(XColor.FromArgb(160, 160, 160));
    private static readonly XBrush NoteBrush = new XSolidBrush(XColor.FromArgb(71, 85, 105));

    public byte[] RenderPdf(AdmissionReportPrint print)
    {
        EmbeddedFontResolver.EnsureRegistered();
        var report = print.Report;
        var weeks = RowsByWeek(report);

        using var document = new PdfDocument();
        document.Info.Title = $"Relación por vulnerabilidad - {report.Period}";
        document.Info.Creator = "TrabajoSocial";

        var fonts = new Fonts();
        using var headerImage = LoadImage(print.HeaderImage);

        // Un mes va en una sola hoja: si hay muchas filas (días con ingresos el fin de semana), se
        // achican. Si ni así caben (dos meses), van a su alto normal en varias hojas con el encabezado
        // repetido, sin cortar una semana entre dos hojas.
        var tableTop = HeaderHeight(headerImage) + 2 * Pdf.HeaderRowHeight;
        var available = Pdf.PageHeight - Pdf.Margin - Pdf.FooterHeight - tableTop;
        var count = weeks.Sum(week => week.Count);
        List<List<Row>> pages;
        double rowHeight;
        if (count * Pdf.MinRowHeight <= available)
        {
            rowHeight = Math.Min(Pdf.RowHeight, available / count);
            pages = [[.. weeks.SelectMany(week => week)]];
        }
        else
        {
            rowHeight = Pdf.RowHeight;
            pages = Paginate(weeks, Math.Max(1, (int)(available / rowHeight)));
        }

        for (var index = 0; index < pages.Count; index++)
        {
            var page = document.AddPage();
            page.Size = PageSize.Letter;
            page.Orientation = PageOrientation.Landscape;
            using var gfx = XGraphics.FromPdfPage(page);

            var y = DrawTitle(gfx, fonts, print, headerImage);
            y = DrawTableHeader(gfx, fonts, report.Month, y);
            foreach (var row in pages[index])
            {
                DrawRow(gfx, fonts, row, y, rowHeight);
                y += rowHeight;
            }

            DrawFooter(gfx, fonts, report, index + 1, pages.Count);
        }

        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    /// <summary>
    /// Reparte las semanas en hojas de <paramref name="perPage"/> filas: una semana que no cabe en lo que
    /// queda de la hoja pasa entera a la siguiente (solo se corta si no cabe ni en una hoja sola).
    /// </summary>
    private static List<List<Row>> Paginate(List<List<Row>> weeks, int perPage)
    {
        var pages = new List<List<Row>> { new() };
        foreach (var week in weeks)
        {
            if (pages[^1].Count > 0 && pages[^1].Count + week.Count > perPage)
            {
                pages.Add([]);
            }

            foreach (var row in week)
            {
                if (pages[^1].Count == perPage)
                {
                    pages.Add([]);
                }

                pages[^1].Add(row);
            }
        }

        return pages;
    }

    private sealed class Fonts
    {
        public readonly XFont Institution = new(EmbeddedFontResolver.Family, 11.5, XFontStyleEx.Bold);
        public readonly XFont Title = new(EmbeddedFontResolver.Family, 10.5, XFontStyleEx.Bold);
        public readonly XFont Info = new(EmbeddedFontResolver.Family, 8.5, XFontStyleEx.Regular);
        public readonly XFont Header = new(EmbeddedFontResolver.Family, 7.2, XFontStyleEx.Bold);
        public readonly XFont Value = new(EmbeddedFontResolver.Family, 8, XFontStyleEx.Regular);
        public readonly XFont Bold = new(EmbeddedFontResolver.Family, 8, XFontStyleEx.Bold);
        public readonly XFont Note = new(EmbeddedFontResolver.Family, 6.8, XFontStyleEx.Regular);
    }

    private static XImage? LoadImage(byte[]? bytes)
    {
        if (bytes is not { Length: > 0 })
        {
            return null;
        }

        try
        {
            return XImage.FromStream(new MemoryStream(bytes));
        }
        catch (Exception)
        {
            return null; // formato que PDFsharp no admite: se imprime sin membrete
        }
    }

    private static (double Width, double Height) ImageSize(XImage image)
    {
        var scale = Math.Min(Pdf.ContentWidth / image.PointWidth, Pdf.MaxHeaderImageHeight / image.PointHeight);
        return (image.PointWidth * scale, image.PointHeight * scale);
    }

    /// <summary>Alto del bloque de título (membrete, institución, título y período).</summary>
    private static double HeaderHeight(XImage? image)
        => Pdf.Margin + (image is null ? 0 : ImageSize(image).Height + 8) + 14 + 13 + 12 + 8;

    private static double DrawTitle(XGraphics gfx, Fonts fonts, AdmissionReportPrint print, XImage? image)
    {
        var y = Pdf.Margin;
        if (image is not null)
        {
            var (w, h) = ImageSize(image);
            gfx.DrawImage(image, Pdf.Margin + (Pdf.ContentWidth - w) / 2, y, w, h);
            y += h + 8;
        }

        var center = Pdf.PageWidth / 2;
        gfx.DrawString(print.InstitutionName.Trim().ToUpperInvariant(), fonts.Institution, XBrushes.Black, center, y + 11,
            XStringFormats.BaseLineCenter);
        y += 14;
        gfx.DrawString(Title, fonts.Title, XBrushes.Black, center, y + 10, XStringFormats.BaseLineCenter);
        y += 13;
        gfx.DrawString($"Período: {print.Report.Period}   ·   {SocialWorkerLine(print.Report)}", fonts.Info, XBrushes.Black,
            center, y + 9, XStringFormats.BaseLineCenter);
        return y + 12 + 8;
    }

    private static double DrawTableHeader(XGraphics gfx, Fonts fonts, string month, double y)
    {
        var h = Pdf.HeaderRowHeight;
        var x = Pdf.Margin;

        // Como la hoja: el mes (o los dos meses) sobre "Fecha"; si no cabe, con letra más chica.
        var monthFont = fonts.Header;
        var monthWidth = gfx.MeasureString(month, monthFont).Width;
        if (monthWidth > Pdf.DateColumn - 6)
        {
            monthFont = new XFont(EmbeddedFontResolver.Family, monthFont.Size * (Pdf.DateColumn - 6) / monthWidth, XFontStyleEx.Bold);
        }

        Cell(gfx, x, y, Pdf.DateColumn, h, month, monthFont, HeaderFill, XStringAlignment.Center);
        Cell(gfx, x, y + h, Pdf.DateColumn, h, DateHeader, fonts.Header, HeaderFill, XStringAlignment.Center);

        // Fila 1: "Género" y "Condición" sobre sus columnas; MA, MAM, HA y HAM ocupan las dos filas.
        var first = 0;
        foreach (var group in Groups)
        {
            var width = Enumerable.Range(first, group.Span).Sum(Pdf.Width);
            Cell(gfx, Pdf.X(first), y, width, group.BothRows ? 2 * h : h, group.Title, fonts.Header, HeaderFill,
                XStringAlignment.Center);
            first += group.Span;
        }

        // Fila 2: el nombre de cada columna (menos las que ya ocupan las dos filas).
        y += h;
        for (var i = 0; i < Columns.Length; i++)
        {
            if (!BothRowsColumns.Contains(i))
            {
                Cell(gfx, Pdf.X(i), y, Pdf.Width(i), h, Columns[i].Header, fonts.Header, HeaderFill, XStringAlignment.Center);
            }
        }

        return y + h;
    }

    private static void DrawRow(XGraphics gfx, Fonts fonts, Row row, double y, double height)
    {
        var fill = row.Kind switch
        {
            RowKind.WeekTotal => WeekFill,
            RowKind.GrandTotal => GrandFill,
            _ => null
        };
        var font = row.Kind == RowKind.Day ? fonts.Value : fonts.Bold;
        var x = Pdf.Margin;

        Cell(gfx, x, y, Pdf.DateColumn, height, row.Label, font, fill,
            row.Kind == RowKind.Day ? XStringAlignment.Near : XStringAlignment.Center);
        for (var i = 0; i < Columns.Length; i++)
        {
            var value = Columns[i].Value(row.Counts);
            var cellFont = IsTotalColumn(i) ? fonts.Bold : font;
            Cell(gfx, Pdf.X(i), y, Pdf.Width(i), height,
                value.ToString(System.Globalization.CultureInfo.InvariantCulture), cellFont, fill, XStringAlignment.Center,
                value == 0 && row.Kind == RowKind.Day ? ZeroBrush : XBrushes.Black);
        }
    }

    private static void DrawFooter(XGraphics gfx, Fonts fonts, AdmissionReportDto report, int page, int pages)
    {
        var y = Pdf.PageHeight - Pdf.Margin - Pdf.FooterHeight + 12;
        foreach (var legend in Legend)
        {
            gfx.DrawString(legend, fonts.Note, NoteBrush, Pdf.Margin, y, XStringFormats.BaseLineLeft);
            y += 9;
        }

        if (report.Incomplete.Count > 0)
        {
            gfx.DrawString(
                $"{report.Incomplete.Count} ingreso(s) sin sexo, fecha de nacimiento o tipo de condición: solo cuentan en Admisión.",
                fonts.Note, NoteBrush, Pdf.Margin, y, XStringFormats.BaseLineLeft);
        }

        gfx.DrawString($"Página {page} de {pages}", fonts.Note, NoteBrush, Pdf.Margin + Pdf.ContentWidth,
            Pdf.PageHeight - Pdf.Margin + 6, XStringFormats.BaseLineRight);
    }

    /// <summary>Celda con borde, fondo opcional y el texto centrado verticalmente.</summary>
    private static void Cell(
        XGraphics gfx, double x, double y, double width, double height, string text, XFont font, XBrush? fill,
        XStringAlignment align, XBrush? brush = null)
    {
        if (fill is not null)
        {
            gfx.DrawRectangle(fill, x, y, width, height);
        }

        gfx.DrawRectangle(GridPen, x, y, width, height);
        if (text.Length == 0)
        {
            return;
        }

        const double padding = 3;
        var baseline = y + height / 2 + font.Size * 0.35;
        var (textX, format) = align switch
        {
            XStringAlignment.Center => (x + width / 2, XStringFormats.BaseLineCenter),
            XStringAlignment.Far => (x + width - padding, XStringFormats.BaseLineRight),
            _ => (x + padding, XStringFormats.BaseLineLeft)
        };
        gfx.DrawString(text, font, brush ?? XBrushes.Black, textX, baseline, format);
    }
}
