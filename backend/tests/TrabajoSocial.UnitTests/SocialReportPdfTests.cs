using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PdfSharp.Pdf.IO;
using TrabajoSocial.Infrastructure;
using TrabajoSocial.Application.Common.Exceptions;
using TrabajoSocial.Application.Reports;
using TrabajoSocial.Application.Settings;
using TrabajoSocial.Domain.Entities.Reports;
using TrabajoSocial.Infrastructure.Persistence;
using TrabajoSocial.UnitTests.Support;
using static TrabajoSocial.UnitTests.SocialReportServiceTests;

namespace TrabajoSocial.UnitTests;

public sealed class SocialReportPdfTests
{
    /// <summary>PNG de 1×1 píxel.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private const string Sample =
        "La paciente refiere que vive con su madre y dos hijos menores en una vivienda alquilada de dos habitaciones; " +
        "el ingreso familiar proviene de trabajos ocasionales y de la ayuda de familiares que residen en Caracas. ";

    /// <summary>Texto realista de exactamente <paramref name="length"/> caracteres.</summary>
    private static string Text(int length)
    {
        var builder = new StringBuilder();
        while (builder.Length < length)
        {
            builder.Append(Sample);
        }

        return builder.ToString(0, length);
    }

    private static int PageCount(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        return PdfReader.Open(stream, PdfDocumentOpenMode.Import).PageCount;
    }

    /// <summary>El renderer tal como lo registra la infraestructura (sin base de datos).</summary>
    private static ISocialReportPdfRenderer CreateRenderer()
        => new ServiceCollection()
            .AddInfrastructureServices(new ConfigurationBuilder().Build())
            .BuildServiceProvider()
            .GetRequiredService<ISocialReportPdfRenderer>();

    private static SocialReportPrintModel Minimal => new()
    {
        InstitutionName = "Instituto de Oncología Dr. Luis Razetti",
        MedicalRecordNumber = "123456",
        AdmissionDate = "16/11/2026",
        PatientName = "Pérez González, Ana Isabel",
        SocialWorkerName = "María López",
        SocialWorkerIdentityCard = "V-11111111",
        SocialWorkerAntsNumber = "12345",
        SocialWorkerAssociation = "Colegio de Trabajadores Sociales del Distrito Capital"
    };

    /// <summary>Todos los campos al máximo permitido.</summary>
    internal static SocialReportPrintModel Full => Minimal with
    {
        Religion = "Católica",
        PatientName = $"{Text(SocialReportLimits.Names)}, {Text(SocialReportLimits.Names)}",
        IdentityNumber = "12345678",
        Nationality = [new PrintOption("V", true), new PrintOption("E", false)],
        PassportNumber = Text(SocialReportLimits.PassportNumber),
        BirthPlace = Text(SocialReportLimits.BirthPlace),
        BirthCountry = "Venezuela",
        BirthState = "Distrito Capital",
        BirthDate = "20/05/1980",
        Age = "46 años",
        Gender = [new PrintOption("F", true), new PrintOption("M", false)],
        MaritalStatus =
        [
            new PrintOption("Soltero(a)", false), new PrintOption("Casado(a)", true), new PrintOption("Divorciado(a)", false),
            new PrintOption("Viudo(a)", false), new PrintOption("Unión estable de hecho", false)
        ],
        EducationLevel = "Técnico superior universitario (TSU)",
        ProfessionOrOccupation = "Licenciado(a) en Educación",
        HomeAddress = Text(SocialReportLimits.Address),
        Phones = "0414-1234567 / 0212-7654321 / 0416-1112233 / 0426-4445566",
        Ivss = [new PrintOption("Sí", true), new PrintOption("No", false)],
        OtherSocialSecurity = Text(SocialReportLimits.SocialSecurity),
        Workplace = Text(SocialReportLimits.FullLine),
        WorkAddress = Text(SocialReportLimits.Address),
        WorkPhones = "0212-5551234 / 0212-5559876",
        WorkSchedule = Text(SocialReportLimits.WorkSchedule),
        ContactAddress = Text(SocialReportLimits.Address),
        // Todos los familiares, cada uno con todos sus teléfonos y un parentesco escrito en "Otros" al máximo.
        Contacts = [.. Enumerable.Range(1, SocialReportLimits.Contacts).Select(_ => new PrintContact(
            Text(SocialReportLimits.FullLine),
            string.Join(" / ", Enumerable.Range(1, SocialReportLimits.ContactPhones).Select(i => $"0414-123456{i}"))
            + $" ({Text(SocialReportLimits.OtherKinship)})"))],
        SocioeconomicArea = Text(SocialReportLimits.SocioeconomicArea),
        PhysicalEnvironmentArea = Text(SocialReportLimits.PhysicalEnvironmentArea),
        PsychosocialArea = Text(SocialReportLimits.PsychosocialArea),
        MedicalSocialArea = Text(SocialReportLimits.MedicalSocialArea),
        ReferralServices = Text(SocialReportLimits.ReferralServices),
        Observations = Text(SocialReportLimits.Observations)
    };

    [Fact]
    public void Empty_and_full_reports_are_always_two_letter_pages()
    {
        var renderer = CreateRenderer();

        var withoutSigner = Full with
        {
            SocialWorkerName = null, SocialWorkerIdentityCard = null, SocialWorkerAntsNumber = null, SocialWorkerAssociation = null
        };
        foreach (var model in new[] { Minimal, Full, Full with { HeaderImage = Png }, Full with { Logo = Png }, withoutSigner })
        {
            var pdf = renderer.Render(model);
            Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
            Assert.Equal(2, PageCount(pdf));
        }
    }

    [Fact]
    public void Unsupported_images_are_skipped()
    {
        var notAnImage = "RIFF....WEBPVP8 "u8.ToArray();
        var pdf = CreateRenderer().Render(Minimal with { HeaderImage = notAnImage, Logo = notAnImage });
        Assert.Equal(2, PageCount(pdf));
    }

    [Fact]
    public async Task Pdf_download_uses_the_saved_report_and_the_report_header()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");

        var header = await host.Files.SaveAsync(new MemoryStream(Png), "branding", ".png");
        await host.RunAsync(async sp =>
        {
            var db = sp.GetRequiredService<AppDbContext>();
            db.CompanySettings.Single().ReportHeaderPath = header;
            await db.SaveChangesAsync();
        });

        var report = await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().CreateAsync(Report(host)));
        var file = await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().GetPdfAsync(report.Id));

        Assert.Equal("Entrevista-HC123456-Perez-Gonzalez.pdf", file.FileName);
        Assert.Equal(2, PageCount(file.Content));
    }

    [Fact]
    public async Task Report_header_shows_the_institution_name_or_else_the_company_name()
    {
        var renderer = new CapturingRenderer();
        await using var host = await TestHost.CreateAsync(replaceServices: s => s.AddSingleton<ISocialReportPdfRenderer>(renderer));
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        var report = await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().CreateAsync(Report(host)));
        Task Download() => host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().GetPdfAsync(report.Id));

        // Datos precargados: el menú dice "Trabajo Social"; el informe, el nombre del instituto.
        var branding = await host.RunAsync(sp => sp.GetRequiredService<ISettingsService>().GetBrandingAsync());
        Assert.Equal("Trabajo Social", branding.CompanyName);
        Assert.Equal("Instituto de Oncología Dr. Luis Razetti", branding.ReportInstitutionName);
        await Download();
        Assert.Equal("Instituto de Oncología Dr. Luis Razetti", renderer.Last!.InstitutionName);

        // Sin nombre para los informes, se usa el de la empresa (el permiso lo revisa el controlador).
        branding = await host.RunAsync(sp => sp.GetRequiredService<ISettingsService>()
            .UpdateBrandingAsync(new UpdateBrandingCommand("Trabajo Social", null, false, ReportInstitutionName: "  ")));
        Assert.Null(branding.ReportInstitutionName);
        await Download();
        Assert.Equal("Trabajo Social", renderer.Last!.InstitutionName);

        var tooLong = new UpdateBrandingCommand("Trabajo Social", null, false, ReportInstitutionName: new string('x', 151));
        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            host.RunAsync(sp => sp.GetRequiredService<ISettingsService>().UpdateBrandingAsync(tooLong)));
        Assert.Contains("reportInstitutionName", error.Errors.Keys);
    }

    [Fact]
    public async Task Each_relative_prints_its_phones_and_kinship()
    {
        var renderer = new CapturingRenderer();
        await using var host = await TestHost.CreateAsync(replaceServices: s => s.AddSingleton<ISocialReportPdfRenderer>(renderer));
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        var mobile = await AreaCode(host, "0414");

        var report = await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().CreateAsync(Report(host, r => r.Contacts =
        [
            new()
            {
                FullName = "Pérez, Rosa", KinshipOther = "Tía abuela",
                Phones = [new() { AreaCodeId = mobile, Number = "1111111" }, new() { AreaCodeId = mobile, Number = "2222222" }]
            },
            new() { FullName = "Gómez, Luis" }
        ])));
        await host.RunAsync(sp => sp.GetRequiredService<ISocialReportService>().GetPdfAsync(report.Id));

        Assert.Equal(
            [new PrintContact("Pérez, Rosa", "0414-1111111 / 0414-2222222 (Tía abuela)"), new PrintContact("Gómez, Luis", null)],
            renderer.Last!.Contacts);
    }

    /// <summary>Guarda el último modelo que se mandó a imprimir.</summary>
    private sealed class CapturingRenderer : ISocialReportPdfRenderer
    {
        public SocialReportPrintModel? Last { get; private set; }

        public byte[] Render(SocialReportPrintModel model)
        {
            Last = model;
            return "%PDF"u8.ToArray();
        }
    }

    /// <summary>
    /// Genera PDFs de muestra para revisarlos a ojo. Solo corre si se define la variable de
    /// entorno REPORT_PDF_SAMPLES con la carpeta de salida.
    /// </summary>
    [Fact]
    public void Write_samples_when_requested()
    {
        var folder = Environment.GetEnvironmentVariable("REPORT_PDF_SAMPLES");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        var renderer = CreateRenderer();
        File.WriteAllBytes(Path.Combine(folder, "minimo.pdf"), renderer.Render(Minimal));
        File.WriteAllBytes(Path.Combine(folder, "completo.pdf"), renderer.Render(Full));
        File.WriteAllBytes(Path.Combine(folder, "sin-firma.pdf"), renderer.Render(Minimal with
        {
            SocialWorkerName = null, SocialWorkerIdentityCard = null, SocialWorkerAntsNumber = null, SocialWorkerAssociation = null
        }));
    }
}
