using TrabajoSocial.Application.Reports;

namespace TrabajoSocial.Infrastructure.Reports;

/// <summary>
/// Columnas del reporte de admisiones, en el orden de la hoja en papel. Las comparten el PDF y el Excel.
/// </summary>
internal static class AdmissionReportLayout
{
    public const string Title = "RELACIÓN POR VULNERABILIDAD";
    public const string DateHeader = "Fecha";
    public const string WeekTotal = "TOTAL";
    public const string GrandTotal = "TOTAL GENERAL";

    public sealed record Column(string Header, Func<AdmissionCounts, int> Value);

    /// <summary>
    /// Celda de la primera fila del encabezado, como en la hoja: "Género" sobre Mujer F y Hombre M,
    /// "Condición" sobre P, PE y NA, "Total" sobre Admisión. MA, MAM, HA y HAM ocupan las dos filas
    /// (<see cref="BothRows"/>): su columna no lleva nombre en la segunda fila.
    /// </summary>
    public sealed record Group(string Title, int Span, bool BothRows = false);

    private static readonly string Adult = $"{AdmissionReportBuilder.AdultFromAge} a {AdmissionReportBuilder.OlderFromAge - 1}";
    private static readonly string Older = $"{AdmissionReportBuilder.OlderFromAge} o más";

    public static readonly Column[] Columns =
    [
        new("Mujer F", c => c.Women),
        new("MA", c => c.AdultWomen.Total),
        new("P", c => c.AdultWomen.Poverty),
        new("PE", c => c.AdultWomen.ExtremePoverty),
        new("NA", c => c.AdultWomen.NotApplicable),
        new("MAM", c => c.OlderWomen.Total),
        new("P", c => c.OlderWomen.Poverty),
        new("PE", c => c.OlderWomen.ExtremePoverty),
        new("NA", c => c.OlderWomen.NotApplicable),
        new("Hombre M", c => c.Men),
        new("HA", c => c.AdultMen.Total),
        new("P", c => c.AdultMen.Poverty),
        new("PE", c => c.AdultMen.ExtremePoverty),
        new("NA", c => c.AdultMen.NotApplicable),
        new("HAM", c => c.OlderMen.Total),
        new("P", c => c.OlderMen.Poverty),
        new("PE", c => c.OlderMen.ExtremePoverty),
        new("NA", c => c.OlderMen.NotApplicable),
        new("Admisión", c => c.Admissions)
    ];

    public static readonly Group[] Groups =
    [
        new("Género", 1),
        new("MA", 1, BothRows: true),
        new("Condición", 3),
        new("MAM", 1, BothRows: true),
        new("Condición", 3),
        new("Género", 1),
        new("HA", 1, BothRows: true),
        new("Condición", 3),
        new("HAM", 1, BothRows: true),
        new("Condición", 3),
        new("Total", 1)
    ];

    /// <summary>Columnas cuyo encabezado ocupa las dos filas (MA, MAM, HA, HAM).</summary>
    public static readonly HashSet<int> BothRowsColumns = BothRowsIndexes();

    private static HashSet<int> BothRowsIndexes()
    {
        var indexes = new HashSet<int>();
        var column = 0;
        foreach (var group in Groups)
        {
            if (group.BothRows)
            {
                indexes.Add(column);
            }

            column += group.Span;
        }

        return indexes;
    }

    /// <summary>Columnas de total (género y admisión): se destacan.</summary>
    public static bool IsTotalColumn(int index) => index is 0 or 9 or 18;

    public static readonly string[] Legend =
    [
        $"MA: mujer adulta ({Adult} años) · MAM: mujer adulta mayor ({Older} años) · " +
        $"HA: hombre adulto ({Adult} años) · HAM: hombre adulto mayor ({Older} años). Edad a la fecha de ingreso.",
        "Condición: P = pobreza · PE = pobreza extrema · NA = no aplica. " +
        "Los menores de 18 años cuentan en el total de su género y en Admisión."
    ];

    public enum RowKind
    {
        Day,
        WeekTotal,
        GrandTotal
    }

    public sealed record Row(string Label, AdmissionCounts Counts, RowKind Kind);

    /// <summary>Filas de la tabla: los días de cada semana, su total y al final el total general.</summary>
    public static List<Row> Rows(AdmissionReportDto report) => [.. RowsByWeek(report).SelectMany(week => week)];

    /// <summary>
    /// Las mismas filas agrupadas por semana (sus días y su TOTAL); la última semana lleva también el
    /// total general, para que el PDF no lo deje solo en una hoja.
    /// </summary>
    public static List<List<Row>> RowsByWeek(AdmissionReportDto report)
    {
        var weeks = report.Weeks
            .Select(week => week.Days.Select(day => new Row(day.Label, day.Counts, RowKind.Day))
                .Append(new Row(WeekTotal, week.Total, RowKind.WeekTotal))
                .ToList())
            .ToList();
        var grandTotal = new Row(GrandTotal, report.Total, RowKind.GrandTotal);
        if (weeks.Count == 0)
        {
            weeks.Add([grandTotal]);
        }
        else
        {
            weeks[^1].Add(grandTotal);
        }

        return weeks;
    }

    public static string SocialWorkerLine(AdmissionReportDto report)
        => $"Trabajadora social: {report.SocialWorkerName ?? "todas"}";
}
