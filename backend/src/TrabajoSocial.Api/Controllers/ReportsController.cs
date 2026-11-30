using Microsoft.AspNetCore.Mvc;
using TrabajoSocial.Api.Authorization;
using TrabajoSocial.Application.Reports;
using TrabajoSocial.Domain.Constants;

namespace TrabajoSocial.Api.Controllers;

/// <summary>
/// Reportes armados con las entrevistas preliminares que el usuario puede ver; un administrador
/// puede filtrar por trabajadora social (?socialWorkerId=).
/// <list type="bullet">
/// <item>Relación por vulnerabilidad (admisiones por género y edad): por día de ingreso, mujeres y hombres adultos (18 a 54) y
/// adultos mayores (55 o más), con su tipo de condición (P, PE, NA).</item>
/// <item>Relación diaria de casos atendidos en servicio de admisión: los pacientes de un día de ingreso.</item>
/// </list>
/// </summary>
[ApiController]
[Route("api/reports")]
[Produces("application/json")]
public sealed class ReportsController(ISocialReportService reports) : ControllerBase
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Reporte de admisiones del rango ?from=aaaa-mm-dd&amp;to=aaaa-mm-dd (como máximo dos meses: la final, del mismo mes o del siguiente).</summary>
    [HttpGet("admissions")]
    [HasPermission(MenuCodes.Reports, PermissionAction.View)]
    public async Task<ActionResult<AdmissionReportDto>> GetAdmissions([FromQuery] AdmissionReportQuery query, CancellationToken ct)
        => Ok(await reports.GetAdmissionReportAsync(query, ct));

    /// <summary>El mismo reporte para descargar: "pdf" (Carta horizontal) o "xlsx" (Excel).</summary>
    [HttpGet("admissions/{format}")]
    [HasPermission(MenuCodes.Reports, PermissionAction.View)]
    [Produces("application/pdf", ExcelContentType)]
    public async Task<IActionResult> DownloadAdmissions(string format, [FromQuery] AdmissionReportQuery query, CancellationToken ct)
        => Download(await reports.GetAdmissionReportFileAsync(query, format, ct));

    /// <summary>Relación diaria de casos del día ?date=aaaa-mm-dd.</summary>
    [HttpGet("daily-cases")]
    [HasPermission(MenuCodes.DailyCases, PermissionAction.View)]
    public async Task<ActionResult<DailyCasesReportDto>> GetDailyCases([FromQuery] DailyCasesQuery query, CancellationToken ct)
        => Ok(await reports.GetDailyCasesAsync(query, ct));

    /// <summary>La misma relación para descargar: "pdf" (Carta vertical, como la hoja) o "xlsx" (Excel).</summary>
    [HttpGet("daily-cases/{format}")]
    [HasPermission(MenuCodes.DailyCases, PermissionAction.View)]
    [Produces("application/pdf", ExcelContentType)]
    public async Task<IActionResult> DownloadDailyCases(string format, [FromQuery] DailyCasesQuery query, CancellationToken ct)
        => Download(await reports.GetDailyCasesFileAsync(query, format, ct));

    private FileContentResult Download(ReportFile file) => File(file.Content, file.ContentType, file.FileName);
}
