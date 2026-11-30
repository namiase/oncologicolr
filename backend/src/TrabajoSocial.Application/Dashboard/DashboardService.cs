using Microsoft.EntityFrameworkCore;
using TrabajoSocial.Application.Common.Interfaces;
using TrabajoSocial.Domain.Entities.Reports;

namespace TrabajoSocial.Application.Dashboard;

/// <summary>
/// Inicio: entrevistas preliminares de todas las trabajadoras sociales, contadas por fecha de ingreso
/// (la misma fecha que usan la relación diaria y la relación por vulnerabilidad).
/// </summary>
/// <param name="Date">Día consultado (el de hoy en el navegador).</param>
/// <param name="InterviewsToday">Entrevistas con fecha de ingreso ese día.</param>
/// <param name="InterviewsThisMonth">Entrevistas del mes de ese día, hasta la fecha.</param>
/// <param name="LastMonths">Los últimos 3 meses (el actual incluido), del más antiguo al actual.</param>
public sealed record DashboardSummaryDto(
    DateOnly Date,
    int InterviewsToday,
    int InterviewsThisMonth,
    IReadOnlyList<DashboardMonthDto> LastMonths);

/// <summary>Entrevistas de un mes; los meses sin entrevistas vienen con 0.</summary>
public sealed record DashboardMonthDto(int Year, int Month, int Interviews);

public interface IDashboardService
{
    /// <param name="date">Hoy según el usuario; sin valor se usa la fecha UTC del servidor.</param>
    Task<DashboardSummaryDto> GetSummaryAsync(DateOnly? date = null, CancellationToken ct = default);
}

public sealed class DashboardService(IRepository<SocialReport> reports, TimeProvider time) : IDashboardService
{
    /// <summary>Meses de la comparación, contando el actual.</summary>
    public const int ComparedMonths = 3;

    public async Task<DashboardSummaryDto> GetSummaryAsync(DateOnly? date = null, CancellationToken ct = default)
    {
        var today = date ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var from = monthStart.AddMonths(-(ComparedMonths - 1));
        var to = monthStart.AddMonths(1);

        // Solo la fecha de cada entrevista del período: se agrupa aquí, igual en SQL Server y en SQLite.
        var admissions = await reports.Query()
            .Where(r => r.AdmissionDate >= from && r.AdmissionDate < to)
            .Select(r => r.AdmissionDate)
            .ToListAsync(ct);

        var months = Enumerable.Range(0, ComparedMonths)
            .Select(offset => from.AddMonths(offset))
            .Select(start => new DashboardMonthDto(
                start.Year,
                start.Month,
                admissions.Count(d => d.Year == start.Year && d.Month == start.Month)))
            .ToList();

        return new DashboardSummaryDto(
            today,
            admissions.Count(d => d == today),
            admissions.Count(d => d >= monthStart && d <= today),
            months);
    }
}
