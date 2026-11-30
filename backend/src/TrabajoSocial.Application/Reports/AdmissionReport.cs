using System.Globalization;
using TrabajoSocial.Domain.Entities.Reports;

namespace TrabajoSocial.Application.Reports;

/// <summary>Filtros del reporte de admisiones: rango de fecha de ingreso (ambos incluidos) y trabajadora.</summary>
public sealed class AdmissionReportQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }

    /// <summary>Informes de una trabajadora social (cualquier usuario puede elegir); vacío = todas.</summary>
    public Guid? SocialWorkerId { get; set; }
}

/// <summary>Un grupo de edad (MA, MAM, HA, HAM) y su tipo de condición (P, PE, NA).</summary>
public sealed record AdmissionGroupCounts(int Total, int Poverty, int ExtremePoverty, int NotApplicable);

/// <summary>
/// Una fila del reporte, en el orden de la hoja en papel: Mujer F, MA (P, PE, NA), MAM (P, PE, NA),
/// Hombre M, HA (P, PE, NA), HAM (P, PE, NA) y Total admisión.
/// </summary>
/// <param name="WomenConditions">
/// Todas las mujeres por tipo de condición, sin importar la edad (incluye a las menores de 18, que
/// no van en MA ni MAM). Es el resumen "Condición del mes" de la pantalla; no es columna de la hoja.
/// </param>
/// <param name="MenConditions">Lo mismo para los hombres.</param>
public sealed record AdmissionCounts(
    int Women,
    AdmissionGroupCounts AdultWomen,
    AdmissionGroupCounts OlderWomen,
    int Men,
    AdmissionGroupCounts AdultMen,
    AdmissionGroupCounts OlderMen,
    int Admissions,
    AdmissionGroupCounts WomenConditions,
    AdmissionGroupCounts MenConditions);

/// <param name="Label">"LUNES 16".</param>
public sealed record AdmissionReportDay(DateOnly Date, string Label, AdmissionCounts Counts);

/// <summary>Los días de una semana (lunes a jueves, y otros días si tuvieron ingresos) y su total.</summary>
public sealed record AdmissionReportWeek(IReadOnlyList<AdmissionReportDay> Days, AdmissionCounts Total);

/// <summary>Informe al que le falta sexo, fecha de nacimiento o tipo de condición: solo suma en Total admisión.</summary>
/// <param name="CanEdit">El usuario puede abrirlo en Editar (es suyo o es administrador).</param>
public sealed record AdmissionReportIncomplete(
    Guid Id,
    string MedicalRecordNumber,
    string PatientName,
    DateOnly AdmissionDate,
    IReadOnlyList<string> Missing,
    bool CanEdit);

/// <param name="Month">
/// Meses del reporte (va sobre "Fecha", como en la hoja): "Diciembre 2026", "Noviembre – Diciembre 2026" o
/// "Diciembre 2026 – Enero 2027".
/// </param>
/// <param name="Period">Los meses si el rango los toma completos; si no, "16/11/2026 al 10/12/2026".</param>
/// <param name="SocialWorkerName">Trabajadora filtrada; null = todas.</param>
public sealed record AdmissionReportDto(
    DateOnly From,
    DateOnly To,
    string Month,
    string Period,
    string? SocialWorkerName,
    IReadOnlyList<AdmissionReportWeek> Weeks,
    AdmissionCounts Total,
    IReadOnlyList<AdmissionReportIncomplete> Incomplete);

/// <summary>Datos de un informe que usa el reporte.</summary>
/// <param name="CanEdit">El usuario puede abrirlo en Editar (es suyo o es administrador).</param>
public sealed record AdmissionRow(
    Guid Id,
    string MedicalRecordNumber,
    string PatientName,
    DateOnly AdmissionDate,
    string? GenderCode,
    DateOnly? BirthDate,
    ConditionType? Condition,
    bool CanEdit = true);

/// <summary>Archivo de un reporte (PDF o Excel), listo para descargar.</summary>
public sealed record ReportFile(byte[] Content, string FileName, string ContentType);

/// <summary>Datos que necesitan el PDF y el Excel además del reporte.</summary>
public sealed record AdmissionReportPrint(AdmissionReportDto Report, string InstitutionName, byte[]? HeaderImage);

public interface IAdmissionReportRenderer
{
    byte[] RenderPdf(AdmissionReportPrint print);
    byte[] RenderExcel(AdmissionReportPrint print);
}

/// <summary>
/// Arma el reporte de admisiones por género y edad (la hoja en papel de Trabajo Social): por día de
/// ingreso, cuántas mujeres y hombres ingresaron, cuántos son adultos (18 a 54 años) y adultos
/// mayores (55 o más), y de ellos cuántos tienen pobreza, pobreza extrema o no aplica.
/// </summary>
public static class AdmissionReportBuilder
{
    /// <summary>Desde esta edad (años cumplidos a la fecha de ingreso) es adulto: MA, HA.</summary>
    public const int AdultFromAge = 18;

    /// <summary>Desde esta edad es adulto mayor: MAM, HAM.</summary>
    public const int OlderFromAge = 55;

    public const string WomanCode = "F";
    public const string ManCode = "M";

    /// <summary>Meses de calendario que puede tomar un reporte: el de la fecha inicial y el siguiente.</summary>
    public const int MaxMonths = 2;

    private static readonly string[] DayNames = ["DOMINGO", "LUNES", "MARTES", "MIÉRCOLES", "JUEVES", "VIERNES", "SÁBADO"];

    private static readonly string[] MonthNames =
    [
        "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio",
        "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"
    ];

    public static AdmissionReportDto Build(DateOnly from, DateOnly to, string? socialWorkerName, IReadOnlyCollection<AdmissionRow> rows)
    {
        var byDay = rows.Where(r => r.AdmissionDate >= from && r.AdmissionDate <= to)
            .GroupBy(r => r.AdmissionDate)
            .ToDictionary(g => g.Key, g => g.ToList());

        // Con dos meses los números de día se repiten: cada día lleva también su mes ("LUNES 30/11").
        var withMonth = MonthsSpanned(from, to) > 1;
        var weeks = new List<AdmissionReportWeek>();
        var total = new Counter();
        var day = from;
        while (day <= to)
        {
            // Semana de lunes a domingo, recortada al rango (con dos meses, la que cruza de un mes al otro va entera).
            var weekEnd = day.AddDays(6 - DaysFromMonday(day));
            if (weekEnd > to)
            {
                weekEnd = to;
            }

            var days = new List<AdmissionReportDay>();
            var weekTotal = new Counter();
            for (var d = day; d <= weekEnd; d = d.AddDays(1))
            {
                var dayRows = byDay.GetValueOrDefault(d) ?? [];
                // Como en la hoja: siempre de lunes a jueves; viernes y fin de semana solo si hubo ingresos.
                if (DaysFromMonday(d) > 3 && dayRows.Count == 0)
                {
                    continue;
                }

                var counter = new Counter();
                foreach (var row in dayRows)
                {
                    counter.Add(row);
                    weekTotal.Add(row);
                    total.Add(row);
                }

                days.Add(new AdmissionReportDay(d, DayLabel(d, withMonth), counter.ToCounts()));
            }

            if (days.Count > 0)
            {
                weeks.Add(new AdmissionReportWeek(days, weekTotal.ToCounts()));
            }

            day = weekEnd.AddDays(1);
        }

        var incomplete = byDay.Values.SelectMany(g => g)
            .Select(r => (Row: r, Missing: MissingData(r)))
            .Where(x => x.Missing.Count > 0)
            .OrderBy(x => x.Row.AdmissionDate)
            .ThenBy(x => x.Row.MedicalRecordNumber, StringComparer.Ordinal)
            .Select(x => new AdmissionReportIncomplete(
                x.Row.Id, x.Row.MedicalRecordNumber, x.Row.PatientName, x.Row.AdmissionDate, x.Missing, x.Row.CanEdit))
            .ToList();

        return new AdmissionReportDto(
            from, to, MonthName(from, to), Period(from, to), socialWorkerName, weeks, total.ToCounts(), incomplete);
    }

    /// <summary>Meses de calendario que toca el rango: 1 si las dos fechas son del mismo mes, 2 si la final es del siguiente…</summary>
    public static int MonthsSpanned(DateOnly from, DateOnly to) => (to.Year - from.Year) * 12 + to.Month - from.Month + 1;

    /// <summary>"Diciembre 2026".</summary>
    public static string MonthName(DateOnly date) => $"{MonthNames[date.Month - 1]} {date.Year}";

    /// <summary>"Diciembre 2026", "Noviembre – Diciembre 2026" o, si cambia el año, "Diciembre 2026 – Enero 2027".</summary>
    public static string MonthName(DateOnly from, DateOnly to)
    {
        if (MonthsSpanned(from, to) <= 1)
        {
            return MonthName(from);
        }

        return from.Year == to.Year ? $"{MonthNames[from.Month - 1]} – {MonthName(to)}" : $"{MonthName(from)} – {MonthName(to)}";
    }

    /// <summary>
    /// Los meses si el rango los toma completos (del día 1 al último día del mes final): "Diciembre 2026" o
    /// "Noviembre – Diciembre 2026"; si no, "16/11/2026 al 10/12/2026".
    /// </summary>
    public static string Period(DateOnly from, DateOnly to)
    {
        var wholeMonths = from.Day == 1 && to >= from && to.Day == DateTime.DaysInMonth(to.Year, to.Month);
        return wholeMonths ? MonthName(from, to) : $"{FormatDate(from)} al {FormatDate(to)}";
    }

    public static string FormatDate(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>"LUNES 16", como en la hoja; con <paramref name="withMonth"/> (reporte de dos meses), "MARTES 01/12".</summary>
    public static string DayLabel(DateOnly date, bool withMonth = false)
        => withMonth
            ? $"{DayNames[(int)date.DayOfWeek]} {date.Day:00}/{date.Month:00}"
            : $"{DayNames[(int)date.DayOfWeek]} {date.Day}";

    private static int DaysFromMonday(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;

    private static List<string> MissingData(AdmissionRow row)
    {
        var missing = new List<string>();
        if (row.GenderCode is null)
        {
            missing.Add("sexo");
        }

        if (row.BirthDate is null)
        {
            missing.Add("fecha de nacimiento");
        }

        if (row.Condition is null)
        {
            missing.Add("tipo de condición");
        }

        return missing;
    }

    /// <summary>Acumulador de una fila (día, semana o total general).</summary>
    private sealed class Counter
    {
        private readonly GroupCounter adultWomen = new();
        private readonly GroupCounter olderWomen = new();
        private readonly GroupCounter adultMen = new();
        private readonly GroupCounter olderMen = new();
        private readonly GroupCounter womenConditions = new();
        private readonly GroupCounter menConditions = new();
        private int women;
        private int men;
        private int admissions;

        public void Add(AdmissionRow row)
        {
            admissions++;
            var isWoman = string.Equals(row.GenderCode, WomanCode, StringComparison.OrdinalIgnoreCase);
            var isMan = string.Equals(row.GenderCode, ManCode, StringComparison.OrdinalIgnoreCase);
            if (!isWoman && !isMan)
            {
                return;
            }

            if (isWoman)
            {
                women++;
            }
            else
            {
                men++;
            }

            var age = row.BirthDate is { } birth ? PatientAge.Years(birth, row.AdmissionDate) : null;
            var group = age switch
            {
                >= OlderFromAge => isWoman ? olderWomen : olderMen,
                >= AdultFromAge => isWoman ? adultWomen : adultMen,
                _ => null // menor de edad o sin fecha de nacimiento: solo cuenta en el total de su género
            };
            group?.Add(row.Condition);
            (isWoman ? womenConditions : menConditions).Add(row.Condition);
        }

        public AdmissionCounts ToCounts() => new(
            women, adultWomen.ToCounts(), olderWomen.ToCounts(), men, adultMen.ToCounts(), olderMen.ToCounts(), admissions,
            womenConditions.ToCounts(), menConditions.ToCounts());
    }

    private sealed class GroupCounter
    {
        private int total;
        private int poverty;
        private int extremePoverty;
        private int notApplicable;

        public void Add(ConditionType? condition)
        {
            total++;
            switch (condition)
            {
                case ConditionType.Poverty:
                    poverty++;
                    break;
                case ConditionType.ExtremePoverty:
                    extremePoverty++;
                    break;
                case ConditionType.NotApplicable:
                    notApplicable++;
                    break;
            }
        }

        public AdmissionGroupCounts ToCounts() => new(total, poverty, extremePoverty, notApplicable);
    }
}
