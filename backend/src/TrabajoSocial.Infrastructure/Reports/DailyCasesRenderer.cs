using ClosedXML.Excel;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using TrabajoSocial.Application.Reports;

namespace TrabajoSocial.Infrastructure.Reports;

/// <summary>
/// Relación diaria de casos atendidos en servicio de admisión, con las columnas de la hoja en papel:
/// en PDF (Carta vertical, para que quepan más pacientes por hoja) y en Excel.
/// </summary>
internal sealed class DailyCasesRenderer : IDailyCasesReportRenderer
{
    public const string Title = "RELACIÓN DIARIA DE CASOS ATENDIDOS EN SERVICIO DE ADMISIÓN";

    private static readonly string AdultAges = $"{AdmissionReportBuilder.AdultFromAge} a {AdmissionReportBuilder.OlderFromAge - 1} años";
    private static readonly string OlderAges = $"{AdmissionReportBuilder.OlderFromAge} años o más";

    public static readonly string[] Legend =
    [
        $"ADULTO: {AdultAges} · ADULTO MAYOR: {OlderAges} (edad a la fecha de ingreso).",
        "GRAFFAR ESTRATO: tipo de condición de la entrevista (pobreza, pobreza extrema o no aplica)."
    ];

    /// <summary>
    /// Una columna de la hoja. <paramref name="Header"/> lleva "\n" donde la hoja parte el título;
    /// <paramref name="MaxLines"/>: renglones del PDF antes de recortar el texto con "…".
    /// </summary>
    private sealed record Column(
        string Header, double PdfWidth, double ExcelWidth, bool Center, Func<DailyCaseDto, string?> Value, int MaxLines = 2);

    private static string? Mark(DailyCaseDto c, string group, string sex) => c.AgeGroup == group && c.Sex == sex ? "X" : null;

    /// <summary>Columnas en el orden de la hoja. Las cuatro de "X" van bajo ADULTO y ADULTO MAYOR.</summary>
    private static readonly Column[] Columns =
    [
        new("HISTORIA\nCLÍNICA", 52, 12, false, c => c.MedicalRecordNumber),
        new("APELLIDO Y NOMBRE", 138, 32, false, c => c.PatientName),
        new("EDAD", 26, 6, true, c => c.Age),
        new("LOCALIDAD", 82, 20, false, c => c.Locality),
        new("F", 17, 4.5, true, c => Mark(c, DailyCasesBuilder.Adult, "F")),
        new("M", 17, 4.5, true, c => Mark(c, DailyCasesBuilder.Adult, "M")),
        new("F", 17, 4.5, true, c => Mark(c, DailyCasesBuilder.Older, "F")),
        new("M", 17, 4.5, true, c => Mark(c, DailyCasesBuilder.Older, "M")),
        new("GRAFFAR\nESTRATO", 42, 15, true, c => c.ConditionName),
        // Vacía, para escribir a mano: no es la observación de la entrevista preliminar.
        new("OBSERVACIÓN", 144, 45, false, _ => null, MaxLines: 3)
    ];

    private const int AgeColumn = 2;

    /// <summary>Columnas de las "X": su título va en la segunda fila, bajo el grupo.</summary>
    private const int FirstMarkColumn = 4;
    private const int MarkColumns = 4;

    private static readonly (string Title, int First)[] MarkGroups = [("ADULTO", 4), ("ADULTO\nMAYOR", 6)];

    private static bool IsMark(int column) => column is >= FirstMarkColumn and < FirstMarkColumn + MarkColumns;

    private static string WorkerName(DailyCasesReportDto report) => report.SocialWorkerName ?? "Todas";

    /// <summary>"28/11/2026", como se escribe en la hoja.</summary>
    private static string DateText(DailyCasesReportDto report) => DailyCasesBuilder.FormatDate(report.Date);

    // =========================================================================================
    // Excel
    // =========================================================================================

    private const int HeaderRow = 5;

    public byte[] RenderExcel(DailyCasesPrint print)
    {
        var report = print.Report;
        var last = Columns.Length;

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Relación diaria Admisión");
        sheet.Style.Font.FontName = "Calibri";
        sheet.Style.Font.FontSize = 10;

        // Texto a lo ancho de la tabla: se escribe en la primera celda y se combina la fila.
        IXLRange WideRow(int row, string text)
        {
            sheet.Cell(row, 1).Value = text;
            return sheet.Range(row, 1, row, last).Merge();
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
        TitleRow(3, $"Fecha: {DateText(report)} · Trabajadora social: {WorkerName(report)}", bold: false, 10);

        // Encabezado en dos filas, como la hoja: ADULTO y ADULTO MAYOR sobre sus F y M; las demás
        // columnas ocupan las dos filas.
        var top = HeaderRow;
        for (var i = 0; i < Columns.Length; i++)
        {
            if (IsMark(i))
            {
                sheet.Cell(top + 1, i + 1).Value = Columns[i].Header;
                continue;
            }

            sheet.Range(top, i + 1, top + 1, i + 1).Merge();
            sheet.Cell(top, i + 1).Value = Columns[i].Header;
        }

        foreach (var (title, first) in MarkGroups)
        {
            sheet.Range(top, first + 1, top, first + 2).Merge();
            sheet.Cell(top, first + 1).Value = title;
        }

        var header = sheet.Range(top, 1, top + 1, last);
        header.Style.Font.Bold = true;
        header.Style.Font.FontSize = 9;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        header.Style.Alignment.WrapText = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
        sheet.Row(top).Height = 26;

        var row = top + 2;
        foreach (var item in report.Cases)
        {
            for (var i = 0; i < Columns.Length; i++)
            {
                var cell = sheet.Cell(row, i + 1);
                var value = Columns[i].Value(item) ?? string.Empty;
                // La edad en años va como número (no como texto), para poder filtrarla u ordenarla.
                // La historia clínica sigue como texto: puede llevar ceros a la izquierda.
                cell.Value = i == AgeColumn && int.TryParse(value, out var years) ? years : value;
                cell.Style.Alignment.Horizontal = Columns[i].Center ? XLAlignmentHorizontalValues.Center : XLAlignmentHorizontalValues.Left;
            }

            row++;
        }

        if (report.Cases.Count == 0)
        {
            var empty = sheet.Range(row, 1, row, last).Merge();
            sheet.Cell(row, 1).Value = "Sin casos con fecha de ingreso en este día.";
            empty.Style.Font.FontColor = XLColor.FromHtml("#64748B");
            row++;
        }

        var table = sheet.Range(top, 1, row - 1, last);
        table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        var body = sheet.Range(top + 2, 1, row - 1, last);
        body.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        body.Style.Alignment.WrapText = true;
        sheet.Range(top + 2, FirstMarkColumn + 1, row - 1, FirstMarkColumn + MarkColumns).Style.Font.Bold = true;

        row++;
        foreach (var text in Legend)
        {
            var legend = WideRow(row, text);
            legend.Style.Font.FontSize = 9;
            legend.Style.Font.FontColor = XLColor.FromHtml("#475569");
            row++;
        }

        var total = WideRow(row, $"Casos atendidos: {report.Cases.Count}");
        total.Style.Font.Bold = true;

        for (var i = 0; i < Columns.Length; i++)
        {
            sheet.Column(i + 1).Width = Columns[i].ExcelWidth;
        }

        sheet.SheetView.FreezeRows(top + 1);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Portrait;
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
        // Carta vertical: 612 x 792 puntos.
        public const double PageWidth = 612;
        public const double PageHeight = 792;
        public const double Margin = 30;
        public const double ContentWidth = PageWidth - 2 * Margin;

        public const double MaxHeaderImageHeight = 50;

        /// <summary>Primera fila del encabezado (dos renglones: "HISTORIA / CLÍNICA") y segunda (F, M).</summary>
        public const double HeaderTop = 22;
        public const double HeaderBottom = 12;

        /// <summary>Alto de cada fila: tres renglones de observación (y dos de nombre o localidad).</summary>
        public const double RowHeight = 26;

        public const double FooterHeight = 38;

        public static double X(int column) => Margin + Columns.Take(column).Sum(c => c.PdfWidth);
    }

    private static readonly XPen GridPen = new(XColor.FromArgb(110, 110, 110), 0.5);
    private static readonly XPen LinePen = new(XColor.FromArgb(140, 140, 140), 0.6);
    private static readonly XBrush HeaderFill = new XSolidBrush(XColor.FromArgb(226, 232, 240));
    private static readonly XBrush NoteBrush = new XSolidBrush(XColor.FromArgb(71, 85, 105));

    private sealed class Fonts
    {
        public readonly XFont Institution = new(EmbeddedFontResolver.Family, 11, XFontStyleEx.Bold);
        public readonly XFont Title = new(EmbeddedFontResolver.Family, 10, XFontStyleEx.Bold);
        public readonly XFont Label = new(EmbeddedFontResolver.Family, 8.5, XFontStyleEx.Bold);
        public readonly XFont Info = new(EmbeddedFontResolver.Family, 9, XFontStyleEx.Regular);
        public readonly XFont Header = new(EmbeddedFontResolver.Family, 6.6, XFontStyleEx.Bold);
        public readonly XFont Mark = new(EmbeddedFontResolver.Family, 8.5, XFontStyleEx.Bold);
        public readonly XFont Note = new(EmbeddedFontResolver.Family, 6.6, XFontStyleEx.Regular);
        private readonly Dictionary<double, XFont> values = [];

        public XFont Value(double size)
        {
            if (!values.TryGetValue(size, out var font))
            {
                font = new XFont(EmbeddedFontResolver.Family, size, XFontStyleEx.Regular);
                values[size] = font;
            }

            return font;
        }
    }

    /// <summary>
    /// Tamaños de letra de los datos: se achican hasta que el texto quepa en sus renglones. Con tres
    /// renglones se empieza más chico para que entren en la fila.
    /// </summary>
    private static double[] ValueSizes(int maxLines) => maxLines >= 3 ? [7, 6.5, 6] : [7.5, 7, 6.5];

    /// <summary>Interlineado: más justo con tres renglones.</summary>
    private static double LineHeight(XFont font, int lines) => font.Size + (lines >= 3 ? 1.1 : 1.6);

    public byte[] RenderPdf(DailyCasesPrint print)
    {
        EmbeddedFontResolver.EnsureRegistered();
        var report = print.Report;

        using var document = new PdfDocument();
        document.Info.Title = $"Relación diaria Admisión - {DailyCasesBuilder.FormatDate(report.Date)}";
        document.Info.Creator = "TrabajoSocial";

        var fonts = new Fonts();
        using var headerImage = LoadImage(print.HeaderImage);

        // Como la hoja, cada página queda llena de filas: primero los casos y el resto en blanco para
        // anotar a mano. Si no caben en una hoja, siguen en otra con el encabezado repetido.
        var tableTop = HeaderHeight(headerImage) + Pdf.HeaderTop + Pdf.HeaderBottom;
        var perPage = Math.Max(1, (int)((Pdf.PageHeight - Pdf.Margin - Pdf.FooterHeight - tableTop) / Pdf.RowHeight));
        var pages = Math.Max(1, (report.Cases.Count + perPage - 1) / perPage);

        for (var index = 0; index < pages; index++)
        {
            var page = document.AddPage();
            page.Size = PageSize.Letter;
            page.Orientation = PageOrientation.Portrait;
            using var gfx = XGraphics.FromPdfPage(page);

            var y = DrawTitle(gfx, fonts, print, headerImage);
            y = DrawTableHeader(gfx, fonts, y);
            foreach (var item in report.Cases.Skip(index * perPage).Take(perPage))
            {
                DrawRow(gfx, fonts, item, y);
                y += Pdf.RowHeight;
            }

            var drawn = Math.Min(perPage, Math.Max(0, report.Cases.Count - index * perPage));
            for (var blank = drawn; blank < perPage; blank++)
            {
                DrawRow(gfx, fonts, null, y);
                y += Pdf.RowHeight;
            }

            DrawFooter(gfx, fonts, report, index + 1, pages);
        }

        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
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

    /// <summary>Alto del bloque de título (membrete, institución, título, fecha y trabajadora).</summary>
    private static double HeaderHeight(XImage? image)
        => Pdf.Margin + (image is null ? 0 : ImageSize(image).Height + 8) + 14 + 13 + 22;

    private static double DrawTitle(XGraphics gfx, Fonts fonts, DailyCasesPrint print, XImage? image)
    {
        var y = Pdf.Margin;
        if (image is not null)
        {
            var (w, h) = ImageSize(image);
            gfx.DrawImage(image, Pdf.Margin + (Pdf.ContentWidth - w) / 2, y, w, h);
            y += h + 8;
        }

        var center = Pdf.PageWidth / 2;
        gfx.DrawString(print.InstitutionName.Trim().ToUpperInvariant(), fonts.Institution, XBrushes.Black, center, y + 10,
            XStringFormats.BaseLineCenter);
        y += 14;
        gfx.DrawString(Title, fonts.Title, XBrushes.Black, center, y + 10, XStringFormats.BaseLineCenter);
        y += 13;

        // Como la hoja: "FECHA:" a la izquierda y "TRABAJADORA SOCIAL:" a la derecha, sobre su línea.
        var baseline = y + 14;
        var report = print.Report;
        LabeledLine(gfx, fonts, "FECHA:", DateText(report), Pdf.Margin, 190, baseline);
        var workerWidth = 300.0;
        LabeledLine(gfx, fonts, "TRABAJADORA SOCIAL:", WorkerName(report),
            Pdf.Margin + Pdf.ContentWidth - workerWidth, workerWidth, baseline);
        return y + 22;
    }

    /// <summary>"ETIQUETA: valor" con el valor escrito sobre una línea, como en el papel.</summary>
    private static void LabeledLine(XGraphics gfx, Fonts fonts, string label, string value, double x, double width, double baseline)
    {
        gfx.DrawString(label, fonts.Label, XBrushes.Black, x, baseline, XStringFormats.BaseLineLeft);
        var start = x + gfx.MeasureString(label, fonts.Label).Width + 4;
        gfx.DrawLine(LinePen, start, baseline + 2.4, x + width, baseline + 2.4);
        if (value.Length > 0)
        {
            gfx.DrawString(Truncate(gfx, value, fonts.Info, x + width - start - 4), fonts.Info, XBrushes.Black, start + 2, baseline,
                XStringFormats.BaseLineLeft);
        }
    }

    private static double DrawTableHeader(XGraphics gfx, Fonts fonts, double y)
    {
        var full = Pdf.HeaderTop + Pdf.HeaderBottom;
        for (var i = 0; i < Columns.Length; i++)
        {
            if (IsMark(i))
            {
                HeaderCell(gfx, fonts, Pdf.X(i), y + Pdf.HeaderTop, Columns[i].PdfWidth, Pdf.HeaderBottom, Columns[i].Header);
            }
            else
            {
                HeaderCell(gfx, fonts, Pdf.X(i), y, Columns[i].PdfWidth, full, Columns[i].Header);
            }
        }

        foreach (var (title, first) in MarkGroups)
        {
            HeaderCell(gfx, fonts, Pdf.X(first), y, Columns[first].PdfWidth + Columns[first + 1].PdfWidth, Pdf.HeaderTop, title);
        }

        return y + full;
    }

    private static void HeaderCell(XGraphics gfx, Fonts fonts, double x, double y, double width, double height, string text)
    {
        gfx.DrawRectangle(HeaderFill, x, y, width, height);
        gfx.DrawRectangle(GridPen, x, y, width, height);
        var lines = text.Split('\n');
        var lineHeight = fonts.Header.Size + 1.5;
        var first = y + height / 2 - (lines.Length - 1) * lineHeight / 2 + fonts.Header.Size * 0.35;
        for (var i = 0; i < lines.Length; i++)
        {
            gfx.DrawString(lines[i], fonts.Header, XBrushes.Black, x + width / 2, first + i * lineHeight, XStringFormats.BaseLineCenter);
        }
    }

    /// <summary>Una fila de la tabla; <paramref name="item"/> null = fila en blanco para anotar a mano.</summary>
    private static void DrawRow(XGraphics gfx, Fonts fonts, DailyCaseDto? item, double y)
    {
        for (var i = 0; i < Columns.Length; i++)
        {
            var column = Columns[i];
            var x = Pdf.X(i);
            gfx.DrawRectangle(GridPen, x, y, column.PdfWidth, Pdf.RowHeight);

            var text = item is null ? null : column.Value(item)?.Replace('\n', ' ').Trim();
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            if (IsMark(i))
            {
                gfx.DrawString(text, fonts.Mark, XBrushes.Black, x + column.PdfWidth / 2, y + Pdf.RowHeight / 2 + fonts.Mark.Size * 0.35,
                    XStringFormats.BaseLineCenter);
                continue;
            }

            var (lines, font) = Fit(gfx, fonts, text, column.PdfWidth - 6, column.MaxLines);
            var lineHeight = LineHeight(font, lines.Count);
            var baseline = y + Pdf.RowHeight / 2 - (lines.Count - 1) * lineHeight / 2 + font.Size * 0.35;
            foreach (var line in lines)
            {
                if (column.Center)
                {
                    gfx.DrawString(line, font, XBrushes.Black, x + column.PdfWidth / 2, baseline, XStringFormats.BaseLineCenter);
                }
                else
                {
                    gfx.DrawString(line, font, XBrushes.Black, x + 3, baseline, XStringFormats.BaseLineLeft);
                }

                baseline += lineHeight;
            }
        }
    }

    /// <summary>
    /// El mayor tamaño con el que el texto cabe en <paramref name="maxLines"/> renglones; si ni con
    /// el menor cabe, el último renglón se recorta con "…".
    /// </summary>
    private static (List<string> Lines, XFont Font) Fit(XGraphics gfx, Fonts fonts, string text, double width, int maxLines)
    {
        var sizes = ValueSizes(maxLines);
        foreach (var size in sizes)
        {
            var lines = Wrap(gfx, text, fonts.Value(size), width);
            if (lines.Count <= maxLines)
            {
                return (lines, fonts.Value(size));
            }
        }

        var font = fonts.Value(sizes[^1]);
        var all = Wrap(gfx, text, font, width);
        List<string> kept = [.. all.Take(maxLines - 1)];
        kept.Add(Truncate(gfx, string.Join(' ', all.Skip(maxLines - 1)), font, width));
        return (kept, font);
    }

    /// <summary>Reparte el texto en renglones del ancho dado; las palabras más largas que el renglón se cortan.</summary>
    private static List<string> Wrap(XGraphics gfx, string text, XFont font, double width)
    {
        var lines = new List<string>();
        var current = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = current.Length == 0 ? word : $"{current} {word}";
            if (gfx.MeasureString(candidate, font).Width <= width)
            {
                current = candidate;
                continue;
            }

            if (current.Length > 0)
            {
                lines.Add(current);
            }

            current = word;
            while (current.Length > 1 && gfx.MeasureString(current, font).Width > width)
            {
                var cut = current.Length - 1;
                while (cut > 1 && gfx.MeasureString(current[..cut], font).Width > width)
                {
                    cut--;
                }

                lines.Add(current[..cut]);
                current = current[cut..];
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    private static string Truncate(XGraphics gfx, string text, XFont font, double width)
    {
        if (gfx.MeasureString(text, font).Width <= width)
        {
            return text;
        }

        var length = text.Length;
        while (length > 0 && gfx.MeasureString(text[..length].TrimEnd() + "…", font).Width > width)
        {
            length--;
        }

        return length == 0 ? string.Empty : text[..length].TrimEnd() + "…";
    }

    private static void DrawFooter(XGraphics gfx, Fonts fonts, DailyCasesReportDto report, int page, int pages)
    {
        var y = Pdf.PageHeight - Pdf.Margin - Pdf.FooterHeight + 11;
        foreach (var text in Legend)
        {
            gfx.DrawString(text, fonts.Note, NoteBrush, Pdf.Margin, y, XStringFormats.BaseLineLeft);
            y += 8.5;
        }

        y += 2;
        gfx.DrawString($"Casos atendidos: {report.Cases.Count}", fonts.Label, XBrushes.Black, Pdf.Margin, y + 1,
            XStringFormats.BaseLineLeft);
        gfx.DrawString($"Página {page} de {pages}", fonts.Note, NoteBrush, Pdf.Margin + Pdf.ContentWidth, y + 1,
            XStringFormats.BaseLineRight);
    }
}
