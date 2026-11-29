using Microsoft.Extensions.DependencyInjection;
using TrabajoSocial.Application.Common;
using TrabajoSocial.Application.Common.Exceptions;
using TrabajoSocial.Application.SocialWorkers;
using TrabajoSocial.Domain.Constants;
using TrabajoSocial.UnitTests.Support;

namespace TrabajoSocial.UnitTests;

public sealed class SocialWorkerServiceTests
{
    [Theory]
    [InlineData("V-12345678", "V-12345678")]
    [InlineData("v12.345.678", "V-12345678")]
    [InlineData(" e 1234567 ", "E-1234567")]
    [InlineData("X-12345678", null)]
    [InlineData("V-12", null)]
    public void Identity_card_is_normalized(string input, string? expected)
        => Assert.Equal(expected, IdentityCards.Normalize(input));

    [Theory]
    [InlineData("mariela villa", "Mariela Villa")]
    [InlineData("maría josé pérez de la cruz", "María José Pérez de la Cruz")]
    [InlineData("de la cruz", "De la Cruz")] // la partícula al inicio sí lleva mayúscula
    [InlineData("ana McDonald", "Ana McDonald")] // el resto de cada palabra no se toca
    [InlineData("ÁNGEL", "ÁNGEL")]
    public void Names_start_each_word_with_a_capital_letter(string input, string expected)
        => Assert.Equal(expected, TextCase.Name(input));

    [Theory]
    [InlineData("catia, caracas", "Catia, caracas")]
    [InlineData("¿vive sola? sí.", "¿Vive sola? sí.")]
    [InlineData("23 de enero", "23 de enero")] // empieza con número: no se cambia
    [InlineData("", "")]
    public void Texts_start_with_a_capital_letter(string input, string expected)
        => Assert.Equal(expected, TextCase.Sentence(input));

    [Fact]
    public async Task Social_worker_names_are_saved_with_capital_letters()
    {
        await using var host = await TestHost.CreateAsync();
        var dto = Worker("V-1234567", "A-1");
        dto.FirstNames = " mariela ";
        dto.LastNames = "villa de la rosa";
        dto.SocialWorkersAssociation = "colegio de Trabajadores Sociales";
        var created = await host.RunAsync(sp => sp.GetRequiredService<ISocialWorkerService>().CreateAsync(dto));

        Assert.Equal(("Mariela", "Villa de la Rosa", "Colegio de Trabajadores Sociales"),
            (created.FirstNames, created.LastNames, created.SocialWorkersAssociation));
    }

    private static SocialWorkerUpsertDto Worker(string identityCard, string ants, short year = 2005) => new()
    {
        FirstNames = "María José",
        LastNames = "Pérez",
        IdentityCard = identityCard,
        AntsRegistrationNumber = ants,
        SocialWorkersAssociation = "Colegio de Trabajadores Sociales del Distrito Capital",
        GraduationYear = year,
        StatusId = StatusIds.Active
    };

    [Fact]
    public async Task Duplicated_identity_card_or_ants_number_is_a_conflict()
    {
        await using var host = await TestHost.CreateAsync();
        await host.RunAsync(sp => sp.GetRequiredService<ISocialWorkerService>().CreateAsync(Worker("V-1234567", "A-1")));

        var byCard = await Assert.ThrowsAsync<ConflictException>(() => host.RunAsync(sp =>
            sp.GetRequiredService<ISocialWorkerService>().CreateAsync(Worker("v1.234.567", "A-2"))));
        Assert.Equal("identityCard", byCard.Field);

        var byAnts = await Assert.ThrowsAsync<ConflictException>(() => host.RunAsync(sp =>
            sp.GetRequiredService<ISocialWorkerService>().CreateAsync(Worker("V-7654321", "A-1"))));
        Assert.Equal("antsRegistrationNumber", byAnts.Field);
    }

    [Fact]
    public async Task Future_graduation_year_is_rejected()
    {
        await using var host = await TestHost.CreateAsync();

        var ex = await Assert.ThrowsAsync<ValidationException>(() => host.RunAsync(sp =>
            sp.GetRequiredService<ISocialWorkerService>().CreateAsync(Worker("V-1234567", "A-1", year: 2030))));
        Assert.Contains("graduationYear", ex.Errors.Keys);
    }
}
