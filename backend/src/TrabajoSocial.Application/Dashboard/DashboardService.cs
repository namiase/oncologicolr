using Microsoft.EntityFrameworkCore;
using TrabajoSocial.Application.Common.Interfaces;
using TrabajoSocial.Domain.Constants;
using TrabajoSocial.Domain.Entities.Reports;
using TrabajoSocial.Domain.Entities.SocialWorkers;

namespace TrabajoSocial.Application.Dashboard;

/// <summary>
/// Inicio: entrevistas preliminares de todas las trabajadoras sociales, contadas por fecha de ingreso
/// (la misma fecha que usan la relación diaria y la relación por vulnerabilidad).
/// </summary>
/// <param name="Date">Día consultado (el de hoy en el navegador).</param>
/// <param name="InterviewsToday">Entrevistas con fecha de ingreso ese día.</param>
/// <param name="TodayBySocialWorker">
/// Las de hoy por trabajadora: todas las activas (también con 0) y, si las hay, las de una inactiva o
/// sin trabajadora. De más a menos entrevistas.
/// </param>
/// <param name="InterviewsThisMonth">Entrevistas del mes de ese día, hasta la fecha.</param>
/// <param name="MonthDays">Cada día del mes hasta la fecha, con sus entrevistas (0 si no hubo).</param>
/// <param name="LastMonths">Los últimos 3 meses (el actual incluido), del más antiguo al actual.</param>
public sealed record DashboardSummaryDto(
    DateOnly Date,
    int InterviewsToday,
    IReadOnlyList<DashboardWorkerCountDto> TodayBySocialWorker,
    int InterviewsThisMonth,
    IReadOnlyList<DashboardDayDto> MonthDays,
    IReadOnlyList<DashboardMonthDto> LastMonths);

/// <summary>Entrevistas de una trabajadora; sin id son las que no tienen trabajadora asignada.</summary>
public sealed record DashboardWorkerCountDto(Guid? SocialWorkerId, string Name, int Interviews);

public sealed record DashboardDayDto(DateOnly Date, int Interviews);

/// <summary>Entrevistas de un mes; los meses sin entrevistas vienen con 0.</summary>
public sealed record DashboardMonthDto(int Year, int Month, int Interviews);

public interface IDashboardService
{
    /// <param name="date">Hoy según el usuario; sin valor se usa la fecha UTC del servidor.</param>
    Task<DashboardSummaryDto> GetSummaryAsync(DateOnly? date = null, CancellationToken ct = default);
}

public sealed class DashboardService(
    IRepository<SocialReport> reports,
    IRepository<SocialWorker> socialWorkers,
    TimeProvider time) : IDashboardService
{
    /// <summary>Meses de la comparación, contando el actual.</summary>
    public const int ComparedMonths = 3;

    public const string WithoutSocialWorker = "Sin trabajadora asignada";

    public async Task<DashboardSummaryDto> GetSummaryAsync(DateOnly? date = null, CancellationToken ct = default)
    {
        var today = date ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var from = monthStart.AddMonths(-(ComparedMonths - 1));
        var to = monthStart.AddMonths(1);

        // Solo la fecha y la trabajadora de cada entrevista del período: se agrupa aquí, igual en SQL Server y en SQLite.
        var admissions = await reports.Query()
            .Where(r => r.AdmissionDate >= from && r.AdmissionDate < to)
            .Select(r => new { r.AdmissionDate, r.SocialWorkerId })
            .ToListAsync(ct);

        var months = Enumerable.Range(0, ComparedMonths)
            .Select(offset => from.AddMonths(offset))
            .Select(start => new DashboardMonthDto(
                start.Year,
                start.Month,
                admissions.Count(a => a.AdmissionDate.Year == start.Year && a.AdmissionDate.Month == start.Month)))
            .ToList();

        var days = Enumerable.Range(0, today.Day)
            .Select(offset => monthStart.AddDays(offset))
            .Select(day => new DashboardDayDto(day, admissions.Count(a => a.AdmissionDate == day)))
            .ToList();

        var todayRows = admissions.Where(a => a.AdmissionDate == today).ToList();
        return new DashboardSummaryDto(
            today,
            todayRows.Count,
            await ByWorkerAsync([.. todayRows.Select(a => a.SocialWorkerId)], ct),
            days.Sum(d => d.Interviews),
            days,
            months);
    }

    private async Task<List<DashboardWorkerCountDto>> ByWorkerAsync(List<Guid?> workerIds, CancellationToken ct)
    {
        var withInterviews = workerIds.OfType<Guid>().Distinct().ToList();
        var workers = await socialWorkers.Query()
            .Where(w => w.StatusId == StatusIds.Active || withInterviews.Contains(w.Id))
            .Select(w => new { w.Id, w.FirstNames, w.LastNames })
            .ToListAsync(ct);

        var counts = workers
            .Select(w => new DashboardWorkerCountDto(w.Id, $"{w.FirstNames} {w.LastNames}".Trim(), workerIds.Count(id => id == w.Id)))
            .ToList();
        var unassigned = workerIds.Count(id => id is null);
        if (unassigned > 0) counts.Add(new DashboardWorkerCountDto(null, WithoutSocialWorker, unassigned));

        return [.. counts.OrderByDescending(c => c.Interviews).ThenBy(c => c.Name, StringComparer.CurrentCulture)];
    }
}
