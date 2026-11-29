using Microsoft.EntityFrameworkCore;
using TrabajoSocial.Application.Common.Exceptions;

namespace TrabajoSocial.Application.Reports;

/// <summary>
/// Relación diaria Admisión (la hoja "Relación diaria de casos atendidos en servicio de admisión"):
/// las entrevistas con fecha de ingreso en el día, de todas las trabajadoras sociales o de una.
/// </summary>
public sealed partial class SocialReportService
{
    public async Task<DailyCasesReportDto> GetDailyCasesAsync(DailyCasesQuery query, CancellationToken ct = default)
    {
        var date = query.Date ?? throw new ValidationException("date", "Indique la fecha.");
        var actor = await GetActorAsync(ct);
        var (q, socialWorkerName) = await ScopeAsync(query.SocialWorkerId, ct);
        var (isAdministrator, username, workerId) = (actor.IsAdministrator, actor.Username, actor.SocialWorker?.Id);

        // En el orden en que se registraron, como se van anotando en la hoja.
        var rows = await q
            .Where(r => r.AdmissionDate == date)
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.MedicalRecordNumber)
            .Select(r => new DailyCaseRow(
                r.Id,
                r.MedicalRecordNumber,
                r.LastNames + ", " + r.FirstNames,
                r.AdmissionDate,
                r.BirthDate,
                r.Gender != null ? r.Gender.Code : null,
                r.Locality,
                r.ConditionType,
                isAdministrator || r.CreatedBy == username || r.SocialWorkerId == workerId))
            .ToListAsync(ct);

        return DailyCasesBuilder.Build(date, socialWorkerName, rows);
    }

    public async Task<ReportFile> GetDailyCasesFileAsync(DailyCasesQuery query, string format, CancellationToken ct = default)
    {
        var excel = IsExcel(format);
        var report = await GetDailyCasesAsync(query, ct);
        var (institution, headerImage) = await PrintHeaderAsync(withImage: !excel, ct);
        var print = new DailyCasesPrint(report, institution, headerImage);

        var name = $"Relacion-diaria-admision-{report.Date:yyyy-MM-dd}";
        return excel
            ? new ReportFile(dailyCasesRenderer.RenderExcel(print), $"{name}.xlsx", ExcelContentType)
            : new ReportFile(dailyCasesRenderer.RenderPdf(print), $"{name}.pdf", PdfContentType);
    }
}
