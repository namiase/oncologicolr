using System.Globalization;
using TrabajoSocial.Domain.Entities.Reports;

namespace TrabajoSocial.Application.Reports;

/// <summary>Filtros de la relación diaria: un día de ingreso y, solo administradores, una trabajadora.</summary>
public sealed class DailyCasesQuery
{
    public DateOnly? Date { get; set; }

    /// <summary>Los casos de una trabajadora social (cualquier usuario puede elegir); vacío = todas.</summary>
    public Guid? SocialWorkerId { get; set; }
}

/// <summary>
/// Un caso atendido: una entrevista preliminar con fecha de ingreso en el día. Las columnas
/// "Adulto" y "Adulto mayor" de la hoja se marcan con <see cref="Sex"/> y <see cref="AgeGroup"/>.
/// </summary>
/// <param name="Age">Años cumplidos, solo el número ("63"); a los menores de un año, "8 meses" o "12 días". Null sin fecha de nacimiento.</param>
/// <param name="Sex">"F" o "M"; null si falta el sexo.</param>
/// <param name="AgeGroup">"adult" (18 a 54 años) u "older" (55 o más); null si es menor o falta la edad.</param>
/// <param name="ConditionType">Tipo de condición: "P", "PE" o "NA" (para contar).</param>
/// <param name="ConditionName">El mismo, con su nombre ("Pobreza extrema"): va en la columna "Graffar estrato".</param>
/// <param name="CanEdit">El usuario puede abrirlo en Editar (es suyo o es administrador).</param>
/// <remarks>
/// La columna "Observación" de la hoja sale vacía, para escribir a mano: no es la observación de la
/// entrevista preliminar.
/// </remarks>
public sealed record DailyCaseDto(
    Guid Id,
    string MedicalRecordNumber,
    string PatientName,
    string? Age,
    string? Locality,
    string? Sex,
    string? AgeGroup,
    string? ConditionType,
    string? ConditionName,
    bool CanEdit);

/// <param name="DateLabel">"Lunes 16 de noviembre de 2026".</param>
/// <param name="SocialWorkerName">Trabajadora filtrada; null = todas.</param>
public sealed record DailyCasesReportDto(
    DateOnly Date,
    string DateLabel,
    string? SocialWorkerName,
    IReadOnlyList<DailyCaseDto> Cases);

/// <summary>Datos de un informe que usa la relación diaria.</summary>
/// <param name="CanEdit">El usuario puede abrirlo en Editar (es suyo o es administrador).</param>
public sealed record DailyCaseRow(
    Guid Id,
    string MedicalRecordNumber,
    string PatientName,
    DateOnly AdmissionDate,
    DateOnly? BirthDate,
    string? GenderCode,
    string? Locality,
    ConditionType? Condition,
    bool CanEdit = true);

/// <summary>Datos que necesitan el PDF y el Excel además del reporte.</summary>
public sealed record DailyCasesPrint(DailyCasesReportDto Report, string InstitutionName, byte[]? HeaderImage);

public interface IDailyCasesReportRenderer
{
    byte[] RenderPdf(DailyCasesPrint print);
    byte[] RenderExcel(DailyCasesPrint print);
}

/// <summary>
/// Arma la "Relación diaria de casos atendidos en servicio de admisión" (hoja en papel de Trabajo
/// Social): una fila por paciente ingresado ese día, en el orden en que se registraron.
/// </summary>
public static class DailyCasesBuilder
{
    public const string Adult = "adult";
    public const string Older = "older";

    private static readonly string[] DayNames = ["Domingo", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado"];

    private static readonly string[] MonthNames =
    [
        "enero", "febrero", "marzo", "abril", "mayo", "junio",
        "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"
    ];

    /// <param name="rows">Ya en el orden en que se registraron.</param>
    public static DailyCasesReportDto Build(DateOnly date, string? socialWorkerName, IEnumerable<DailyCaseRow> rows)
        => new(date, DateLabel(date), socialWorkerName, [.. rows.Where(r => r.AdmissionDate == date).Select(Case)]);

    /// <summary>"Lunes 16 de noviembre de 2026".</summary>
    public static string DateLabel(DateOnly date)
        => $"{DayNames[(int)date.DayOfWeek]} {date.Day} de {MonthNames[date.Month - 1]} de {date.Year}";

    public static string FormatDate(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static DailyCaseDto Case(DailyCaseRow row)
    {
        var code = row.GenderCode?.Trim().ToUpperInvariant();
        var sex = code is AdmissionReportBuilder.WomanCode or AdmissionReportBuilder.ManCode ? code : null;

        // Mismos grupos de edad que el reporte de admisiones (años cumplidos a la fecha de ingreso).
        var years = row.BirthDate is { } birth ? PatientAge.Years(birth, row.AdmissionDate) : null;
        var group = years switch
        {
            >= AdmissionReportBuilder.OlderFromAge => Older,
            >= AdmissionReportBuilder.AdultFromAge => Adult,
            _ => null
        };

        return new DailyCaseDto(
            row.Id,
            row.MedicalRecordNumber,
            row.PatientName,
            Age(row.BirthDate, row.AdmissionDate, years),
            row.Locality,
            sex,
            group,
            ConditionTypes.Code(row.Condition),
            row.Condition is { } condition ? ConditionTypes.Name(condition) : null,
            row.CanEdit);
    }

    /// <summary>
    /// Como se anota en la hoja: solo el número de años ("63"). A un bebé de menos de un año se le
    /// deja la unidad ("8 meses"), para que no parezca que falta la edad.
    /// </summary>
    private static string? Age(DateOnly? birth, DateOnly admission, int? years) => years switch
    {
        null => null,
        >= 1 => years.Value.ToString(CultureInfo.InvariantCulture),
        _ => PatientAge.Describe(birth!.Value, admission)
    };
}
