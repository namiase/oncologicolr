using ClosedXML.Excel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PdfSharp.Pdf.IO;
using TrabajoSocial.Application.Common.Exceptions;
using TrabajoSocial.Application.Reports;
using TrabajoSocial.Domain.Entities.Reports;
using TrabajoSocial.Infrastructure;
using TrabajoSocial.UnitTests.Support;
using static TrabajoSocial.UnitTests.SocialReportServiceTests;

namespace TrabajoSocial.UnitTests;

/// <summary>Relación diaria Admisión: "Relación diaria de casos atendidos en servicio de admisión" (la hoja de Trabajo Social).</summary>
public sealed class DailyCasesReportTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);

    private static DailyCaseRow Row(
        string record, string? gender, DateOnly? birth, ConditionType? condition = ConditionType.Poverty, DateOnly? admission = null)
        => new(Guid.NewGuid(), record, $"Paciente {record}", admission ?? Monday, birth, gender, "Catia, Caracas", condition);

    private static ISocialReportService Service(IServiceProvider sp) => sp.GetRequiredService<ISocialReportService>();

    [Fact]
    public void Each_case_marks_adult_or_older_adult_by_sex_and_shows_the_condition()
    {
        var report = DailyCasesBuilder.Build(Monday, "María López",
        [
            Row("1", "F", Monday.AddYears(-46)),
            Row("2", "m", Monday.AddYears(-60), ConditionType.ExtremePoverty),
            Row("3", "F", Monday.AddYears(-55).AddDays(1)), // cumple 55 mañana: todavía es adulta
            Row("4", "M", Monday.AddYears(-10), ConditionType.NotApplicable), // menor: sin marca
            Row("5", null, null, null), // sin sexo ni nacimiento: la fila sale, sin marca ni edad
            Row("6", "F", Monday.AddYears(-30), admission: Monday.AddDays(-1)), // otro día: no va
            Row("7", "M", Monday.AddMonths(-8)) // bebé: la edad lleva la unidad
        ]);

        Assert.Equal("Lunes 16 de noviembre de 2026", report.DateLabel);
        // La edad, como en la hoja: solo el número de años. La condición va con su nombre en "Graffar estrato".
        Assert.Equal(
            [
                "1 46 F adult Pobreza", "2 60 M older Pobreza extrema", "3 54 F adult Pobreza", "4 10 M - No aplica",
                "5 - - - -", "7 8 meses M - Pobreza"
            ],
            report.Cases.Select(c => $"{c.MedicalRecordNumber} {c.Age ?? "-"} {c.Sex ?? "-"} {c.AgeGroup ?? "-"} {c.ConditionName ?? "-"}"));
        Assert.Equal(["P", "PE", "P", "NA", null, "P"], report.Cases.Select(c => c.ConditionType));
    }

    [Fact]
    public async Task Any_user_sees_the_cases_of_all_social_workers_or_of_one()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        var (jperezWorker, jperez) = await CreateWorker(host, "V-2222222", "jperez");
        var start = host.Time.Now;

        ActAs(host, mlopez!.Value, "mlopez");
        await host.RunAsync(sp => Service(sp).CreateAsync(Report(host, r =>
        {
            r.MedicalRecordNumber = "HC-2";
            r.Locality = "  Petare ";
            r.Observations = "Viene referida de Barcelona.";
        })));
        host.Time.Now = start.AddMinutes(-30); // registrada antes: va primero
        await host.RunAsync(sp => Service(sp).CreateAsync(Report(host, r => r.MedicalRecordNumber = "HC-1")));
        await host.RunAsync(sp => Service(sp).CreateAsync(Report(host, r =>
        {
            r.MedicalRecordNumber = "HC-AYER";
            r.AdmissionDate = Monday.AddDays(-1);
        })));
        host.Time.Now = start.AddMinutes(10); // la última del día
        ActAs(host, jperez!.Value, "jperez");
        await host.RunAsync(sp => Service(sp).CreateAsync(Report(host, r => r.MedicalRecordNumber = "HC-3")));

        Task<DailyCasesReportDto> Get(Guid? worker = null, DateOnly? date = null) => host.RunAsync(sp =>
            Service(sp).GetDailyCasesAsync(new DailyCasesQuery { Date = date ?? Monday, SocialWorkerId = worker }));

        // Una trabajadora ve los casos de todas, en el orden en que se registraron, o los de cualquiera.
        // Solo puede abrir en Editar los suyos.
        ActAs(host, mlopez.Value, "mlopez");
        var all = await Get();
        Assert.Equal(["HC-1", "HC-2", "HC-3"], all.Cases.Select(c => c.MedicalRecordNumber));
        Assert.Null(all.SocialWorkerName);
        Assert.Equal([true, true, false], all.Cases.Select(c => c.CanEdit));
        var second = all.Cases[1];
        Assert.Equal(("Pérez González, Ana Isabel", "46", "Petare", "F", "adult", "Pobreza"),
            (second.PatientName, second.Age, second.Locality, second.Sex, second.AgeGroup, second.ConditionName));
        var other = await Get(jperezWorker);
        Assert.Equal(["HC-3"], other.Cases.Select(c => c.MedicalRecordNumber));
        Assert.Equal("María López V-2222222", other.SocialWorkerName);

        ActAs(host, await UserId(host, "admin"), "admin");
        Assert.All((await Get()).Cases, c => Assert.True(c.CanEdit));
        Assert.Equal(["HC-AYER"], (await Get(date: Monday.AddDays(-1))).Cases.Select(c => c.MedicalRecordNumber));

        await Assert.ThrowsAsync<ValidationException>(() => Get(Guid.NewGuid()));
        var noDate = await Assert.ThrowsAsync<ValidationException>(() => host.RunAsync(sp =>
            Service(sp).GetDailyCasesAsync(new DailyCasesQuery())));
        Assert.Contains("date", noDate.Errors.Keys);
    }

    [Fact]
    public async Task Locality_is_saved_and_recorded_in_the_history()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        var report = await host.RunAsync(sp => Service(sp).CreateAsync(Report(host)));
        Assert.Null(report.Locality);

        var updated = await host.RunAsync(sp => Service(sp).UpdateAsync(report.Id, Report(host, r => r.Locality = " Catia, Caracas ")));
        Assert.Equal("Catia, Caracas", updated.Locality);
        var history = await host.RunAsync(sp => Service(sp).GetHistoryAsync(report.Id));
        Assert.Equal(["Localidad"], history[0].ChangedFields);
    }

    [Fact]
    public async Task Downloads_as_portrait_pdf_and_excel_with_the_paper_columns()
    {
        await using var host = await TestHost.CreateAsync();
        var (worker, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        await host.RunAsync(sp => Service(sp).CreateAsync(Report(host, r =>
        {
            r.Locality = "Petare";
            r.Observations = "Observación de la entrevista: no va en la relación diaria.";
        })));
        var query = new DailyCasesQuery { Date = Monday, SocialWorkerId = worker };

        Task<ReportFile> Download(string format) => host.RunAsync(sp => Service(sp).GetDailyCasesFileAsync(query, format));

        var pdf = await Download("pdf");
        Assert.Equal(("application/pdf", "Relacion-diaria-admision-2026-11-16.pdf"), (pdf.ContentType, pdf.FileName));
        using (var document = PdfReader.Open(new MemoryStream(pdf.Content), PdfDocumentOpenMode.Import))
        {
            Assert.Equal(1, document.PageCount);
            Assert.True(document.Pages[0].Height.Point > document.Pages[0].Width.Point); // vertical
        }

        var excel = await Download("xlsx");
        Assert.Equal("Relacion-diaria-admision-2026-11-16.xlsx", excel.FileName);
        using var workbook = new XLWorkbook(new MemoryStream(excel.Content));
        var sheet = workbook.Worksheet("Relación diaria Admisión");
        Assert.Equal("RELACIÓN DIARIA DE CASOS ATENDIDOS EN SERVICIO DE ADMISIÓN", sheet.Cell(2, 1).GetString());
        Assert.Equal("Fecha: 16/11/2026 · Trabajadora social: María López V-1111111", sheet.Cell(3, 1).GetString());
        // Encabezado como la hoja: ADULTO y ADULTO MAYOR sobre sus F y M; las demás ocupan las dos filas.
        Assert.Equal(
            ["HISTORIA\nCLÍNICA", "APELLIDO Y NOMBRE", "EDAD", "LOCALIDAD", "ADULTO", "", "ADULTO\nMAYOR", "", "GRAFFAR\nESTRATO", "OBSERVACIÓN"],
            Enumerable.Range(1, 10).Select(c => sheet.Cell(5, c).GetString()));
        Assert.Equal(["", "", "", "", "F", "M", "F", "M", "", ""], Enumerable.Range(1, 10).Select(c => sheet.Cell(6, c).GetString()));
        Assert.Equal("A5:A6", sheet.Cell(5, 1).MergedRange().RangeAddress.ToString());
        Assert.Equal("E5:F5", sheet.Cell(5, 5).MergedRange().RangeAddress.ToString());
        // La observación sale vacía, para escribir a mano: no es la de la entrevista.
        Assert.Equal(
            ["123456", "Pérez González, Ana Isabel", "46", "Petare", "X", "", "", "", "Pobreza", ""],
            Enumerable.Range(1, 10).Select(c => sheet.Cell(7, c).GetString()));
        // La edad va como número; la historia clínica, como texto (puede tener ceros a la izquierda).
        Assert.Equal((XLDataType.Text, XLDataType.Number), (sheet.Cell(7, 1).DataType, sheet.Cell(7, 3).DataType));
    }

    [Fact]
    public void A_long_day_continues_on_another_page_and_every_page_is_filled_with_rows()
    {
        var rows = Enumerable.Range(1, 40).Select(i => Row($"{i}", i % 2 == 0 ? "F" : "M", Monday.AddYears(-20 - i))).ToList();
        var report = DailyCasesBuilder.Build(Monday, null, rows);
        var renderer = Renderer();

        foreach (var (model, pages) in new[] { (report, 2), (report with { Cases = [] }, 1) })
        {
            var pdf = renderer.RenderPdf(new DailyCasesPrint(model, "Instituto de Oncología Dr. Luis Razetti", null));
            using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
            Assert.Equal(pages, document.PageCount);
        }
    }

    private static IDailyCasesReportRenderer Renderer()
        => new ServiceCollection()
            .AddInfrastructureServices(new ConfigurationBuilder().Build())
            .BuildServiceProvider()
            .GetRequiredService<IDailyCasesReportRenderer>();

    /// <summary>
    /// Escribe un PDF y un Excel de muestra para revisarlos a ojo. Solo corre si se define la variable
    /// de entorno REPORT_PDF_SAMPLES con la carpeta de salida.
    /// </summary>
    [Fact]
    public void Write_samples_when_requested()
    {
        var folder = Environment.GetEnvironmentVariable("REPORT_PDF_SAMPLES");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        var random = new Random(11);
        string[] names = ["Pérez González, Ana Isabel", "Rodríguez, Carmen", "Gómez Hernández, Luis Alberto", "Díaz, José"];
        string[] places = ["Catia, Caracas", "Petare", "Los Teques, Miranda", "Guarenas"];
        var conditions = new ConditionType?[] { ConditionType.Poverty, ConditionType.ExtremePoverty, ConditionType.NotApplicable };
        var rows = Enumerable.Range(0, 18)
            .Select(i => new DailyCaseRow(
                Guid.NewGuid(), $"{204500 + i}", names[i % names.Length], Monday,
                Monday.AddYears(-random.Next(12, 85)).AddDays(-random.Next(0, 365)),
                random.Next(2) == 0 ? "F" : "M", places[i % places.Length], conditions[random.Next(3)]))
            .ToList();
        var print = new DailyCasesPrint(DailyCasesBuilder.Build(Monday, "María López", rows), "Instituto de Oncología Dr. Luis Razetti", null);

        Directory.CreateDirectory(folder);
        var renderer = Renderer();
        File.WriteAllBytes(Path.Combine(folder, "relacion-diaria.pdf"), renderer.RenderPdf(print));
        File.WriteAllBytes(Path.Combine(folder, "relacion-diaria.xlsx"), renderer.RenderExcel(print));
    }
}
