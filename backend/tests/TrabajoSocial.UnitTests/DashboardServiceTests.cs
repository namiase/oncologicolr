using Microsoft.Extensions.DependencyInjection;
using TrabajoSocial.Application.Dashboard;
using TrabajoSocial.Application.Reports;
using TrabajoSocial.UnitTests.Support;
using static TrabajoSocial.UnitTests.SocialReportServiceTests;

namespace TrabajoSocial.UnitTests;

/// <summary>Inicio: entrevistas del día, del mes y de los últimos 3 meses (por fecha de ingreso).</summary>
public sealed class DashboardServiceTests
{
    private static readonly DateOnly Today = new(2026, 11, 16); // fecha de TestHost.Time

    [Fact]
    public async Task Counts_interviews_of_the_day_the_month_and_the_last_three_months()
    {
        await using var host = await TestHost.CreateAsync();
        var (mlopezWorker, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        var (jperezWorker, jperez) = await CreateWorker(host, "V-2222222", "jperez");
        var (idleWorker, _) = await CreateWorker(host, "V-3333333");

        async Task Interview(DateOnly admission) => await host.RunAsync(sp =>
            sp.GetRequiredService<ISocialReportService>().CreateAsync(Report(host, r => r.AdmissionDate = admission)));

        ActAs(host, mlopez!.Value, "mlopez");
        await Interview(Today);
        await Interview(Today);
        await Interview(Today.AddDays(-1));
        await Interview(new DateOnly(2026, 11, 1));
        await Interview(new DateOnly(2026, 9, 30));
        await Interview(new DateOnly(2026, 8, 31)); // fuera de los 3 meses
        // Cuentan las de todas las trabajadoras, no solo las del usuario.
        ActAs(host, jperez!.Value, "jperez");
        await Interview(Today);

        var summary = await host.RunAsync(sp => sp.GetRequiredService<IDashboardService>().GetSummaryAsync(Today));

        Assert.Equal(Today, summary.Date);
        Assert.Equal(3, summary.InterviewsToday);
        Assert.Equal(5, summary.InterviewsThisMonth);
        Assert.Equal(
            [new DashboardMonthDto(2026, 9, 1), new DashboardMonthDto(2026, 10, 0), new DashboardMonthDto(2026, 11, 5)],
            summary.LastMonths);

        // Hoy por trabajadora: de más a menos, también la activa que no tiene entrevistas.
        Assert.Equal(
            [(mlopezWorker, 2), (jperezWorker, 1), (idleWorker, 0)],
            summary.TodayBySocialWorker.Select(w => (w.SocialWorkerId!.Value, w.Interviews)));
        Assert.Equal("María López V-1111111", summary.TodayBySocialWorker[0].Name);

        // Un día por cada día del mes hasta hoy, con 0 en los días sin entrevistas.
        Assert.Equal(16, summary.MonthDays.Count);
        Assert.Equal(new DateOnly(2026, 11, 1), summary.MonthDays[0].Date);
        Assert.Equal([1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 3], summary.MonthDays.Select(d => d.Interviews));

        // Otro día: "hoy" y "este mes" son los de esa fecha (la del navegador).
        var yesterday = await host.RunAsync(sp => sp.GetRequiredService<IDashboardService>().GetSummaryAsync(Today.AddDays(-1)));
        Assert.Equal(1, yesterday.InterviewsToday);
        Assert.Equal(2, yesterday.InterviewsThisMonth);

        // Sin fecha se usa la del servidor.
        var byServer = await host.RunAsync(sp => sp.GetRequiredService<IDashboardService>().GetSummaryAsync());
        Assert.Equal(Today, byServer.Date);
    }

    [Fact]
    public async Task The_comparison_crosses_the_year()
    {
        await using var host = await TestHost.CreateAsync();

        var summary = await host.RunAsync(sp => sp.GetRequiredService<IDashboardService>().GetSummaryAsync(new DateOnly(2027, 1, 10)));

        Assert.Equal(
            [new DashboardMonthDto(2026, 11, 0), new DashboardMonthDto(2026, 12, 0), new DashboardMonthDto(2027, 1, 0)],
            summary.LastMonths);
        Assert.Equal(0, summary.InterviewsToday);
        Assert.Equal(10, summary.MonthDays.Count);
    }

    [Fact]
    public async Task Interviews_without_social_worker_are_counted_apart()
    {
        await using var host = await TestHost.CreateAsync();
        // El administrador sin trabajadora vinculada puede dejar el informe sin asignar.
        ActAs(host, await UserId(host, "admin"), "admin");
        await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().CreateAsync(Report(host)));

        var summary = await host.RunAsync(sp => sp.GetRequiredService<IDashboardService>().GetSummaryAsync(Today));

        var unassigned = Assert.Single(summary.TodayBySocialWorker, w => w.SocialWorkerId is null);
        Assert.Equal(DashboardService.WithoutSocialWorker, unassigned.Name);
        Assert.Equal(1, unassigned.Interviews);
    }
}
