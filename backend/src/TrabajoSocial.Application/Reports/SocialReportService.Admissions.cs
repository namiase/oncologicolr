using Microsoft.EntityFrameworkCore;
using TrabajoSocial.Application.Common.Exceptions;
using TrabajoSocial.Domain.Entities.Reports;
using TrabajoSocial.Domain.Entities.Settings;

namespace TrabajoSocial.Application.Reports;

/// <summary>
/// Relación por vulnerabilidad: admisiones por género, edad y tipo de condición. Cuenta los informes
/// de todas las trabajadoras sociales o los de una (cualquier usuario con permiso puede elegir).
/// </summary>
public sealed partial class SocialReportService
{
    public const string PdfFormat = "pdf";
    public const string ExcelFormat = "xlsx";

    private const string PdfContentType = "application/pdf";
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public async Task<AdmissionReportDto> GetAdmissionReportAsync(AdmissionReportQuery query, CancellationToken ct = default)
    {
        var (from, to) = CheckRange(query);
        var actor = await GetActorAsync(ct);
        var (q, socialWorkerName) = await ScopeAsync(query.SocialWorkerId, ct);
        var (isAdministrator, username, workerId) = (actor.IsAdministrator, actor.Username, actor.SocialWorker?.Id);

        var rows = await q
            .Where(r => r.AdmissionDate >= from && r.AdmissionDate <= to)
            .Select(r => new AdmissionRow(
                r.Id,
                r.MedicalRecordNumber,
                r.LastNames + ", " + r.FirstNames,
                r.AdmissionDate,
                r.Gender != null ? r.Gender.Code : null,
                r.BirthDate,
                r.ConditionType,
                isAdministrator || r.CreatedBy == username || r.SocialWorkerId == workerId))
            .ToListAsync(ct);

        return AdmissionReportBuilder.Build(from, to, socialWorkerName, rows);
    }

    public async Task<ReportFile> GetAdmissionReportFileAsync(AdmissionReportQuery query, string format, CancellationToken ct = default)
    {
        var excel = IsExcel(format);
        var report = await GetAdmissionReportAsync(query, ct);
        var (institution, headerImage) = await PrintHeaderAsync(withImage: !excel, ct);
        var print = new AdmissionReportPrint(report, institution, headerImage);

        var name = $"Relacion-por-vulnerabilidad-{report.From:yyyy-MM-dd}-al-{report.To:yyyy-MM-dd}";
        return excel
            ? new ReportFile(admissionRenderer.RenderExcel(print), $"{name}.xlsx", ExcelContentType)
            : new ReportFile(admissionRenderer.RenderPdf(print), $"{name}.pdf", PdfContentType);
    }

    /// <summary>
    /// Informes que entran en un reporte. Cualquier usuario con permiso del reporte consulta el suyo o
    /// el de cualquier trabajadora social: sin <paramref name="socialWorkerId"/>, los de todas; con él,
    /// solo los de ella. Devuelve también el nombre de la trabajadora del encabezado (null = todas).
    /// No es lo mismo que "Informes registrados", donde cada trabajadora ve solo los suyos.
    /// </summary>
    private async Task<(IQueryable<SocialReport> Reports, string? SocialWorkerName)> ScopeAsync(
        Guid? socialWorkerId, CancellationToken ct)
    {
        var q = reports.Query().IgnoreQueryFilters().Where(r => !r.IsDeleted);
        if (socialWorkerId is not { } workerId)
        {
            return (q, null);
        }

        var name = await socialWorkers.Query().IgnoreQueryFilters()
                       .Where(w => w.Id == workerId && !w.IsDeleted)
                       .Select(w => w.FirstNames + " " + w.LastNames)
                       .FirstOrDefaultAsync(ct)
                   ?? throw new ValidationException("socialWorkerId", "La trabajadora social seleccionada no existe.");
        return (q.Where(r => r.SocialWorkerId == workerId), name);
    }

    /// <summary>true si se pide Excel, false si PDF; otro formato es un error.</summary>
    private static bool IsExcel(string format)
    {
        if (string.Equals(format, ExcelFormat, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(format, PdfFormat, StringComparison.OrdinalIgnoreCase)
            ? false
            : throw new ValidationException("format", "Formato no válido. Use pdf o xlsx.");
    }

    /// <summary>Nombre de la institución y, si se pide, el membrete configurado en Empresa y logo.</summary>
    private async Task<(string InstitutionName, byte[]? HeaderImage)> PrintHeaderAsync(bool withImage, CancellationToken ct)
    {
        var branding = await settings.Query().OrderBy(s => s.CreatedAt).FirstOrDefaultAsync(ct);
        var headerImage = withImage && branding?.ReportHeaderPath is { } headerPath ? await fileStorage.ReadAsync(headerPath, ct) : null;
        return (InstitutionName(branding), headerImage);
    }

    /// <summary>Nombre que encabeza los informes impresos; si no se configuró, el de la empresa.</summary>
    private static string InstitutionName(CompanySetting? branding)
        => (string.IsNullOrWhiteSpace(branding?.ReportInstitutionName) ? branding?.CompanyName : branding.ReportInstitutionName)
           ?? string.Empty;

    private static (DateOnly From, DateOnly To) CheckRange(AdmissionReportQuery query)
    {
        var errors = new Dictionary<string, string[]>();
        if (query.From is null)
        {
            errors["from"] = ["Indique la fecha inicial."];
        }

        if (query.To is null)
        {
            errors["to"] = ["Indique la fecha final."];
        }

        // Como máximo dos meses: el de la fecha inicial y el siguiente (p. ej., del 16 de noviembre al 10 de diciembre).
        if (query is { From: { } from, To: { } to })
        {
            if (to < from)
            {
                errors["to"] = ["La fecha final debe ser igual o posterior a la inicial."];
            }
            else if (AdmissionReportBuilder.MonthsSpanned(from, to) > AdmissionReportBuilder.MaxMonths)
            {
                errors["to"] = ["Como máximo dos meses: la fecha final debe ser del mismo mes o del siguiente."];
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        return (query.From!.Value, query.To!.Value);
    }
}
