using ClosedXML.Excel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrabajoSocial.Infrastructure;
using PdfSharp.Pdf.IO;
using TrabajoSocial.Application.Common.Exceptions;
using TrabajoSocial.Application.Reports;
using TrabajoSocial.Domain.Entities.Reports;
using TrabajoSocial.UnitTests.Support;
using static TrabajoSocial.UnitTests.SocialReportServiceTests;

namespace TrabajoSocial.UnitTests;

/// <summary>Relación por vulnerabilidad: admisiones por género y edad (la hoja de Trabajo Social).</summary>
public sealed class AdmissionReportTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);

    private static AdmissionRow Row(DateOnly admission, string? gender, DateOnly? birth, ConditionType? condition, string record = "1")
        => new(Guid.NewGuid(), record, "Pérez, Ana", admission, gender, birth, condition);

    /// <summary>Nacido hace exactamente <paramref name="years"/> años (o un día después: aún no los cumple).</summary>
    private static DateOnly Born(int years, bool dayAfter = false) => Monday.AddYears(-years).AddDays(dayAfter ? 1 : 0);

    [Fact]
    public void Counts_women_and_men_by_age_group_and_condition()
    {
        var rows = new[]
        {
            Row(Monday, "F", Born(18), ConditionType.Poverty), // cumple 18 ese día: MA
            Row(Monday, "F", Born(18, dayAfter: true), ConditionType.Poverty), // 17: solo cuenta como mujer
            Row(Monday, "F", Born(55, dayAfter: true), ConditionType.ExtremePoverty), // 54: MA
            Row(Monday, "f", Born(55), ConditionType.NotApplicable), // 55: MAM
            Row(Monday, "M", Born(30), ConditionType.Poverty),
            Row(Monday, "M", Born(70), ConditionType.ExtremePoverty),
            Row(Monday, null, null, null, "HC-9") // sin datos: solo suma en Admisión
        };

        var report = AdmissionReportBuilder.Build(Monday, Monday, null, rows);

        var day = Assert.Single(Assert.Single(report.Weeks).Days);
        Assert.Equal("LUNES 16", day.Label);
        var c = day.Counts;
        Assert.Equal(4, c.Women);
        Assert.Equal(new AdmissionGroupCounts(2, 1, 1, 0), c.AdultWomen);
        Assert.Equal(new AdmissionGroupCounts(1, 0, 0, 1), c.OlderWomen);
        Assert.Equal(2, c.Men);
        Assert.Equal(new AdmissionGroupCounts(1, 1, 0, 0), c.AdultMen);
        Assert.Equal(new AdmissionGroupCounts(1, 0, 1, 0), c.OlderMen);
        Assert.Equal(7, c.Admissions);
        Assert.Equal(c, report.Total);

        // "Condición del mes" por género: todas las mujeres y todos los hombres, también la menor de 17.
        Assert.Equal(new AdmissionGroupCounts(4, 2, 1, 1), c.WomenConditions);
        Assert.Equal(new AdmissionGroupCounts(2, 1, 1, 0), c.MenConditions);

        var incomplete = Assert.Single(report.Incomplete);
        Assert.Equal("HC-9", incomplete.MedicalRecordNumber);
        Assert.Equal(["sexo", "fecha de nacimiento", "tipo de condición"], incomplete.Missing);
    }

    [Fact]
    public void Lists_monday_to_thursday_and_other_days_only_with_admissions()
    {
        var sunday = Monday.AddDays(13);
        var rows = new[]
        {
            Row(Monday.AddDays(4), "F", Born(40), ConditionType.Poverty), // viernes 20
            Row(Monday.AddDays(7), "M", Born(60), ConditionType.NotApplicable), // lunes 23
            Row(Monday.AddDays(12), "F", Born(20), ConditionType.ExtremePoverty) // sábado 28
        };

        var report = AdmissionReportBuilder.Build(Monday, sunday, null, rows);

        Assert.Equal(2, report.Weeks.Count);
        Assert.Equal(
            ["LUNES 16", "MARTES 17", "MIÉRCOLES 18", "JUEVES 19", "VIERNES 20"],
            report.Weeks[0].Days.Select(d => d.Label));
        Assert.Equal(
            ["LUNES 23", "MARTES 24", "MIÉRCOLES 25", "JUEVES 26", "SÁBADO 28"],
            report.Weeks[1].Days.Select(d => d.Label));
        Assert.Equal(1, report.Weeks[0].Total.Admissions);
        Assert.Equal(2, report.Weeks[1].Total.Admissions);
        Assert.Equal(1, report.Weeks[1].Total.OlderMen.NotApplicable);
        Assert.Equal(3, report.Total.Admissions);

        // Un rango que empieza a mitad de semana se recorta.
        var partial = AdmissionReportBuilder.Build(Monday.AddDays(2), Monday.AddDays(8), null, rows);
        Assert.Equal(["MIÉRCOLES 18", "JUEVES 19", "VIERNES 20"], partial.Weeks[0].Days.Select(d => d.Label));
        Assert.Equal(["LUNES 23", "MARTES 24"], partial.Weeks[1].Days.Select(d => d.Label));
    }

    [Fact]
    public void Period_is_the_month_name_when_the_range_is_a_whole_month()
    {
        Assert.Equal("Diciembre 2026", AdmissionReportBuilder.Period(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));
        Assert.Equal("16/11/2026 al 30/11/2026", AdmissionReportBuilder.Period(Monday, new DateOnly(2026, 11, 30)));
        Assert.Equal("Noviembre 2026", AdmissionReportBuilder.Build(Monday, new DateOnly(2026, 11, 30), null, []).Month);

        // Dos meses completos, también si cambia el año.
        Assert.Equal("Noviembre – Diciembre 2026", AdmissionReportBuilder.Period(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31)));
        Assert.Equal("Diciembre 2026 – Enero 2027", AdmissionReportBuilder.Period(new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31)));
        Assert.Equal("16/11/2026 al 10/12/2026", AdmissionReportBuilder.Period(Monday, new DateOnly(2026, 12, 10)));
    }

    [Fact]
    public void A_two_month_report_keeps_the_week_that_crosses_months_and_shows_the_month_of_each_day()
    {
        var rows = new[]
        {
            Row(new DateOnly(2026, 11, 30), "F", Born(40), ConditionType.Poverty), // lunes 30 de noviembre
            Row(new DateOnly(2026, 12, 2), "M", Born(60), ConditionType.ExtremePoverty), // miércoles 2 de diciembre
            Row(new DateOnly(2026, 12, 10), "F", Born(30), ConditionType.NotApplicable) // jueves 10 de diciembre
        };

        // Del 16 de noviembre al 10 de diciembre.
        var report = AdmissionReportBuilder.Build(Monday, new DateOnly(2026, 12, 10), null, rows);

        Assert.Equal("Noviembre – Diciembre 2026", report.Month);
        Assert.Equal("16/11/2026 al 10/12/2026", report.Period);
        Assert.Equal(4, report.Weeks.Count);
        Assert.Equal(["LUNES 16/11", "MARTES 17/11", "MIÉRCOLES 18/11", "JUEVES 19/11"], report.Weeks[0].Days.Select(d => d.Label));
        // La semana del 30 de noviembre al 6 de diciembre va entera.
        Assert.Equal(["LUNES 30/11", "MARTES 01/12", "MIÉRCOLES 02/12", "JUEVES 03/12"], report.Weeks[2].Days.Select(d => d.Label));
        Assert.Equal(2, report.Weeks[2].Total.Admissions);
        Assert.Equal(["LUNES 07/12", "MARTES 08/12", "MIÉRCOLES 09/12", "JUEVES 10/12"], report.Weeks[3].Days.Select(d => d.Label));
        Assert.Equal(3, report.Total.Admissions);
        Assert.Equal(1, report.Total.OlderMen.ExtremePoverty);
    }

    [Fact]
    public async Task Any_user_sees_all_social_workers_or_filters_by_one()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        var (jperezWorker, jperez) = await CreateWorker(host, "V-2222222", "jperez");
        var lastWeek = Monday.AddDays(-7);

        ActAs(host, mlopez!.Value, "mlopez");
        await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().CreateAsync(Report(host, r => r.AdmissionDate = lastWeek)));
        await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().CreateAsync(Report(host, r =>
        {
            r.AdmissionDate = lastWeek.AddDays(1);
            r.GenderId = host.MaleGenderId;
            r.BirthDate = new DateOnly(1950, 1, 1);
            r.ConditionType = "PE";
        })));
        ActAs(host, jperez!.Value, "jperez");
        await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().CreateAsync(Report(host, r => r.AdmissionDate = lastWeek)));

        Task<AdmissionReportDto> Get(Guid? worker = null) => host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>()
            .GetAdmissionReportAsync(new AdmissionReportQuery { From = lastWeek, To = Monday.AddDays(-1), SocialWorkerId = worker }));

        // Una trabajadora consulta los de todas o los de cualquiera (no solo los suyos).
        ActAs(host, mlopez.Value, "mlopez");
        var all = await Get();
        Assert.Equal(3, all.Total.Admissions);
        Assert.Equal(1, all.Total.OlderMen.ExtremePoverty);
        Assert.Null(all.SocialWorkerName);
        Assert.Equal("09/11/2026 al 15/11/2026", all.Period);
        var other = await Get(jperezWorker);
        Assert.Equal(1, other.Total.Admissions);
        Assert.Equal("María López V-2222222", other.SocialWorkerName);

        ActAs(host, await UserId(host, "admin"), "admin");
        Assert.Equal(3, (await Get()).Total.Admissions);
        Assert.Equal(1, (await Get(jperezWorker)).Total.Admissions);

        await Assert.ThrowsAsync<ValidationException>(() => Get(Guid.NewGuid()));
    }

    [Fact]
    public async Task The_date_range_is_required_and_takes_at_most_two_months()
    {
        await using var host = await TestHost.CreateAsync();
        ActAs(host, await UserId(host, "admin"), "admin");

        Task<AdmissionReportDto> Get(DateOnly? from, DateOnly? to) => host.RunAsync(sp =>
            sp.GetRequiredService<ISocialReportService>().GetAdmissionReportAsync(new AdmissionReportQuery { From = from, To = to }));

        async Task<string[]> Errors(DateOnly? from, DateOnly? to)
        {
            var error = await Assert.ThrowsAsync<ValidationException>(() => Get(from, to));
            return [.. error.Errors.Keys.Order()];
        }

        Assert.Equal(["from", "to"], await Errors(null, null));
        Assert.Equal(["to"], await Errors(Monday, Monday.AddDays(-1)));
        // Como máximo dos meses: el de la fecha inicial y el siguiente.
        Assert.Equal(["to"], await Errors(new DateOnly(2026, 6, 20), new DateOnly(2026, 8, 1)));
        Assert.Equal(["to"], await Errors(new DateOnly(2025, 11, 1), new DateOnly(2026, 11, 30)));

        Assert.Equal("16/11/2026 al 10/12/2026", (await Get(Monday, new DateOnly(2026, 12, 10))).Period);
        Assert.Equal("Diciembre 2026 – Enero 2027", (await Get(new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31))).Period);
    }

    /// <summary>
    /// Escribe un PDF y un Excel de muestra (4 semanas con datos variados) para revisarlos a ojo.
    /// Solo corre si se define la variable de entorno REPORT_PDF_SAMPLES con la carpeta de salida.
    /// </summary>
    [Fact]
    public void Write_samples_when_requested()
    {
        var folder = Environment.GetEnvironmentVariable("REPORT_PDF_SAMPLES");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        var random = new Random(7);
        var conditions = new ConditionType?[] { ConditionType.Poverty, ConditionType.ExtremePoverty, ConditionType.NotApplicable };
        var rows = Enumerable.Range(0, 120)
            .Select(i => Row(
                new DateOnly(2026, 11, 1).AddDays(random.Next(0, 30)),
                random.Next(2) == 0 ? "F" : "M",
                Monday.AddYears(-random.Next(5, 85)).AddDays(-random.Next(0, 365)),
                conditions[random.Next(3)],
                $"{1000 + i}"))
            .Append(Row(Monday, null, null, null, "999"))
            .ToList();
        var report = AdmissionReportBuilder.Build(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), null, rows);
        var print = new AdmissionReportPrint(report, "Instituto de Oncología Dr. Luis Razetti", null);

        Directory.CreateDirectory(folder);
        var renderer = new ServiceCollection()
            .AddInfrastructureServices(new ConfigurationBuilder().Build())
            .BuildServiceProvider()
            .GetRequiredService<IAdmissionReportRenderer>();
        File.WriteAllBytes(Path.Combine(folder, "relacion-vulnerabilidad.pdf"), renderer.RenderPdf(print));
        File.WriteAllBytes(Path.Combine(folder, "relacion-vulnerabilidad.xlsx"), renderer.RenderExcel(print));

        // Dos meses completos (noviembre y diciembre): el PDF sigue en una segunda hoja.
        var twoMonths = AdmissionReportBuilder.Build(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31), null, rows);
        var twoMonthsPrint = new AdmissionReportPrint(twoMonths, "Instituto de Oncología Dr. Luis Razetti", null);
        File.WriteAllBytes(Path.Combine(folder, "relacion-vulnerabilidad-2-meses.pdf"), renderer.RenderPdf(twoMonthsPrint));
        File.WriteAllBytes(Path.Combine(folder, "relacion-vulnerabilidad-2-meses.xlsx"), renderer.RenderExcel(twoMonthsPrint));
    }

    [Fact]
    public void A_two_month_pdf_continues_on_another_page_and_the_excel_shows_both_months()
    {
        // Ingresos todos los días de noviembre y diciembre: la tabla no cabe en una hoja.
        var rows = Enumerable.Range(0, 61)
            .Select(i => Row(new DateOnly(2026, 11, 1).AddDays(i), i % 2 == 0 ? "F" : "M", Born(40), ConditionType.Poverty, $"{i}"))
            .ToList();
        var report = AdmissionReportBuilder.Build(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31), null, rows);
        var print = new AdmissionReportPrint(report, "Instituto de Oncología Dr. Luis Razetti", null);
        var renderer = new ServiceCollection()
            .AddInfrastructureServices(new ConfigurationBuilder().Build())
            .BuildServiceProvider()
            .GetRequiredService<IAdmissionReportRenderer>();

        using (var document = PdfReader.Open(new MemoryStream(renderer.RenderPdf(print)), PdfDocumentOpenMode.Import))
        {
            Assert.True(document.PageCount > 1);
        }

        using var workbook = new XLWorkbook(new MemoryStream(renderer.RenderExcel(print)));
        var sheet = workbook.Worksheet("Relación por vulnerabilidad");
        Assert.Equal("Período: Noviembre – Diciembre 2026 · Trabajadora social: todas", sheet.Cell(3, 1).GetString());
        Assert.Equal("Noviembre – Diciembre 2026", sheet.Cell(5, 1).GetString());
        Assert.Contains(sheet.Column(1).CellsUsed(), c => c.GetString() == "MARTES 01/12");
        var total = sheet.Column(1).CellsUsed().Single(c => c.GetString() == "TOTAL GENERAL").Address.RowNumber;
        Assert.Equal(61, sheet.Cell(total, 20).GetValue<int>());
    }

    [Fact]
    public async Task Report_downloads_as_pdf_and_excel_with_the_paper_columns()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().CreateAsync(Report(host)));
        var query = new AdmissionReportQuery { From = new DateOnly(2026, 11, 1), To = new DateOnly(2026, 11, 30) };

        Task<ReportFile> Download(string format) => host.RunAsync(sp =>
            sp.GetRequiredService<ISocialReportService>().GetAdmissionReportFileAsync(query, format));

        var pdf = await Download("pdf");
        Assert.Equal("application/pdf", pdf.ContentType);
        Assert.Equal("Relacion-por-vulnerabilidad-2026-11-01-al-2026-11-30.pdf", pdf.FileName);
        using (var document = PdfReader.Open(new MemoryStream(pdf.Content), PdfDocumentOpenMode.Import))
        {
            Assert.Equal(1, document.PageCount);
        }

        var excel = await Download("xlsx");
        Assert.EndsWith(".xlsx", excel.FileName);
        using var workbook = new XLWorkbook(new MemoryStream(excel.Content));
        var sheet = workbook.Worksheet("Relación por vulnerabilidad");
        Assert.Equal("INSTITUTO DE ONCOLOGÍA DR. LUIS RAZETTI", sheet.Cell(1, 1).GetString());
        Assert.Equal("RELACIÓN POR VULNERABILIDAD", sheet.Cell(2, 1).GetString());
        // Encabezado como la hoja: MA, MAM, HA y HAM ocupan las dos filas; "Condición" va sobre P, PE y NA.
        Assert.Equal(
            ["Noviembre 2026", "Género", "MA", "Condición", "", "", "MAM", "Condición", "", "", "Género", "HA", "Condición", "", "", "HAM", "Condición", "", "", "Total"],
            Enumerable.Range(1, 20).Select(c => sheet.Cell(5, c).GetString()));
        Assert.Equal(
            ["Fecha", "Mujer F", "", "P", "PE", "NA", "", "P", "PE", "NA", "Hombre M", "", "P", "PE", "NA", "", "P", "PE", "NA", "Admisión"],
            Enumerable.Range(1, 20).Select(c => sheet.Cell(6, c).GetString()));
        Assert.True(sheet.Cell(5, 3).IsMerged() && sheet.Cell(6, 3).IsMerged());
        Assert.Equal("D5:F5", sheet.Cell(5, 4).MergedRange().RangeAddress.ToString());

        // Fila "LUNES 16" (la paciente de 46 años con pobreza) y el total general.
        var monday = sheet.Column(1).CellsUsed().Single(c => c.GetString() == "LUNES 16").Address.RowNumber;
        Assert.Equal([1, 1, 1, 0, 0], Enumerable.Range(2, 5).Select(c => sheet.Cell(monday, c).GetValue<int>()));
        Assert.Equal(1, sheet.Cell(monday, 20).GetValue<int>());
        var total = sheet.Column(1).CellsUsed().Single(c => c.GetString() == "TOTAL GENERAL").Address.RowNumber;
        Assert.Equal(1, sheet.Cell(total, 20).GetValue<int>());

        await Assert.ThrowsAsync<ValidationException>(() => Download("docx"));
    }
}
