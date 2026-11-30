using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrabajoSocial.Application.Common.Exceptions;
using TrabajoSocial.Application.Common.Models;
using TrabajoSocial.Application.Reports;
using TrabajoSocial.Application.SocialWorkers;
using TrabajoSocial.Domain.Constants;
using TrabajoSocial.Domain.Entities.Catalogs;
using TrabajoSocial.Domain.Entities.Reports;
using TrabajoSocial.Domain.Entities.Security;
using TrabajoSocial.Domain.Entities.SocialWorkers;
using TrabajoSocial.Infrastructure.Persistence;
using TrabajoSocial.UnitTests.Support;

namespace TrabajoSocial.UnitTests;

public sealed class SocialReportServiceTests
{
    private static readonly DateOnly Today = new(2026, 11, 16); // fecha de TestHost.Time

    /// <summary>Crea una trabajadora social y, si se indica, un usuario vinculado a ella.</summary>
    internal static Task<(Guid WorkerId, Guid? UserId)> CreateWorker(
        TestHost host, string identityCard, string? username = null, string role = RoleNames.SocialWorker)
        => host.RunAsync(async sp =>
        {
            var db = sp.GetRequiredService<AppDbContext>();
            User? user = null;
            if (username is not null)
            {
                var roleId = (await db.Roles.SingleAsync(r => r.Name == role)).Id;
                user = new User { Username = username, FullName = username, RoleId = roleId, PasswordHash = "x" };
                db.Users.Add(user);
            }

            var worker = new SocialWorker
            {
                FirstNames = "María",
                LastNames = $"López {identityCard}",
                IdentityCard = identityCard,
                AntsRegistrationNumber = $"ANTS-{identityCard}",
                SocialWorkersAssociation = "Colegio de Trabajadores Sociales del Distrito Capital",
                GraduationYear = 2005,
                User = user
            };
            db.SocialWorkers.Add(worker);
            await db.SaveChangesAsync();
            return (worker.Id, user?.Id);
        });

    internal static Task<Guid> UserId(TestHost host, string username)
        => host.RunAsync(async sp => (await sp.GetRequiredService<AppDbContext>().Users.SingleAsync(u => u.Username == username)).Id);

    internal static void ActAs(TestHost host, Guid userId, string username)
    {
        host.CurrentUser.UserId = userId;
        host.CurrentUser.Username = username;
    }

    /// <summary>Informe válido mínimo: los obligatorios (incluidos sexo, nacimiento y tipo de condición).</summary>
    internal static SocialReportUpsertDto Report(TestHost host, Action<SocialReportUpsertDto>? customize = null)
    {
        var dto = new SocialReportUpsertDto
        {
            MedicalRecordNumber = "  123456 ",
            AdmissionDate = Today,
            LastNames = "Pérez González",
            FirstNames = "Ana Isabel",
            BirthDate = new DateOnly(1980, 5, 20),
            GenderId = host.FemaleGenderId,
            ConditionType = "P"
        };
        customize?.Invoke(dto);
        return dto;
    }

    private static Task<T> Run<T>(TestHost host, Func<ISocialReportService, Task<T>> action)
        => host.RunAsync(sp => action(sp.GetRequiredService<ISocialReportService>()));

    /// <summary>Id de un código de área sembrado (0212, 0412, 0414, 0424, 0416, 0426).</summary>
    internal static Task<Guid> AreaCode(TestHost host, string code)
        => host.RunAsync(async sp => (await sp.GetRequiredService<AppDbContext>().AreaCodes.SingleAsync(a => a.Code == code)).Id);

    private static Task<T> Db<T>(TestHost host, Func<AppDbContext, Task<T>> query)
        => host.RunAsync(sp => query(sp.GetRequiredService<AppDbContext>()));

    [Fact]
    public async Task Social_worker_signs_her_reports_and_data_is_normalized()
    {
        await using var host = await TestHost.CreateAsync();
        var (mine, userId) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, userId!.Value, "mlopez");
        var mobile = await AreaCode(host, "0414");

        var context = await Run(host, s => s.GetContextAsync());
        Assert.Equal(mine, context.SocialWorker?.Id);
        Assert.False(context.CanChooseSocialWorker);

        var created = await Run(host, s => s.CreateAsync(Report(host, r =>
        {
            r.IdentityCard = "v12.345.678";
            r.Phones = [new() { AreaCodeId = mobile, Number = "123 45 67" }, new()]; // la fila vacía se ignora
            r.SocioeconomicArea = "Vive con su madre.  \r\n\r\nIngreso familiar bajo.   ";
        })));

        Assert.Equal(mine, created.SocialWorkerId);
        Assert.Equal("123456", created.MedicalRecordNumber);
        Assert.Equal("V-12345678", created.IdentityCard);
        var phone = Assert.Single(created.Phones);
        Assert.Equal(("0414", "1234567"), (phone.AreaCode, phone.Number));
        Assert.Equal("Vive con su madre.\n\nIngreso familiar bajo.", created.SocioeconomicArea);
        Assert.Equal("mlopez", created.CreatedBy);
    }

    [Fact]
    public async Task Names_and_texts_are_saved_starting_with_a_capital_letter()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");

        var created = await Run(host, s => s.CreateAsync(Report(host, r =>
        {
            r.LastNames = "pérez de la cruz";
            r.FirstNames = "maría josé";
            r.Locality = "catia, caracas";
            r.HomeAddress = "23 de enero, bloque 4"; // empieza con número: queda igual
            r.Observations = "¿vive sola? sí.";
            r.Contacts = [new() { FullName = "gómez, luis" }];
        })));

        Assert.Equal(("Pérez de la Cruz", "María José"), (created.LastNames, created.FirstNames));
        Assert.Equal(("Catia, caracas", "23 de enero, bloque 4", "¿Vive sola? sí."),
            (created.Locality, created.HomeAddress, created.Observations));
        Assert.Equal("Gómez, Luis", Assert.Single(created.Contacts).FullName);
    }

    [Fact]
    public async Task Administrator_without_link_creates_reports_and_chooses_the_signer_when_printing()
    {
        await using var host = await TestHost.CreateAsync();
        var (worker, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, await UserId(host, "admin"), "admin");

        var context = await Run(host, s => s.GetContextAsync());
        Assert.Null(context.SocialWorker);
        Assert.True(context.CanChooseSocialWorker);

        var created = await Run(host, s => s.CreateAsync(Report(host)));
        Assert.Null(created.SocialWorkerId);

        // Sin firma elegida, el PDF sale con la firma en blanco; con firma, con la trabajadora.
        Assert.NotEmpty((await Run(host, s => s.GetPdfAsync(created.Id))).Content);
        Assert.NotEmpty((await Run(host, s => s.GetPdfAsync(created.Id, worker))).Content);
        var missing = await Assert.ThrowsAsync<ValidationException>(() => Run(host, s => s.GetPdfAsync(created.Id, Guid.NewGuid())));
        Assert.Contains("socialWorkerId", missing.Errors.Keys);

        // Una trabajadora social no puede cambiar la firma: el parámetro se ignora.
        ActAs(host, mlopez!.Value, "mlopez");
        var own = await Run(host, s => s.CreateAsync(Report(host)));
        Assert.NotEmpty((await Run(host, s => s.GetPdfAsync(own.Id, Guid.NewGuid()))).Content);
    }

    [Fact]
    public async Task User_without_linked_social_worker_chooses_one_for_the_report()
    {
        await using var host = await TestHost.CreateAsync();
        var (mlopez, _) = await CreateWorker(host, "V-1111111");
        var (jperez, _) = await CreateWorker(host, "V-2222222");
        var userId = await Db(host, async db =>
        {
            var roleId = (await db.Roles.SingleAsync(r => r.Name == RoleNames.SocialWorker)).Id;
            var user = new User { Username = "sinvinculo", FullName = "Sin vínculo", RoleId = roleId, PasswordHash = "x" };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        ActAs(host, userId, "sinvinculo");

        // Sin elegir, no se puede guardar; con una que no existe, tampoco.
        var missing = await Assert.ThrowsAsync<ValidationException>(() => Run(host, s => s.CreateAsync(Report(host))));
        Assert.Contains("socialWorkerId", missing.Errors.Keys);
        var unknown = await Assert.ThrowsAsync<ValidationException>(() =>
            Run(host, s => s.CreateAsync(Report(host, r => r.SocialWorkerId = Guid.NewGuid()))));
        Assert.Contains("socialWorkerId", unknown.Errors.Keys);

        var created = await Run(host, s => s.CreateAsync(Report(host, r => r.SocialWorkerId = mlopez)));
        Assert.Equal(mlopez, created.SocialWorkerId);

        // Al editar la puede cambiar; el informe sigue visible para quien lo creó.
        var updated = await Run(host, s => s.UpdateAsync(created.Id, Report(host, r => r.SocialWorkerId = jperez)));
        Assert.Equal(jperez, updated.SocialWorkerId);
    }

    [Fact]
    public async Task User_with_linked_social_worker_cannot_choose_another()
    {
        await using var host = await TestHost.CreateAsync();
        var (mine, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        var (other, _) = await CreateWorker(host, "V-2222222");
        ActAs(host, mlopez!.Value, "mlopez");

        var created = await Run(host, s => s.CreateAsync(Report(host, r => r.SocialWorkerId = other)));
        Assert.Equal(mine, created.SocialWorkerId);
        var updated = await Run(host, s => s.UpdateAsync(created.Id, Report(host, r => r.SocialWorkerId = other)));
        Assert.Equal(mine, updated.SocialWorkerId);
    }

    [Fact]
    public async Task Reports_are_only_visible_to_their_author_treating_worker_and_administrators()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        var (_, jperez) = await CreateWorker(host, "V-2222222", "jperez");

        ActAs(host, mlopez!.Value, "mlopez");
        var report = await Run(host, s => s.CreateAsync(Report(host)));

        ActAs(host, jperez!.Value, "jperez");
        Assert.Null(await Run(host, s => s.GetByIdAsync(report.Id)));
        await Assert.ThrowsAsync<NotFoundException>(() => Run(host, s => s.UpdateAsync(report.Id, Report(host))));
        await Assert.ThrowsAsync<NotFoundException>(() => Run(host, s => s.GetPdfAsync(report.Id)));
        Assert.Empty((await Run(host, s => s.GetPagedAsync(new SocialReportListQuery()))).Items);

        ActAs(host, await UserId(host, "admin"), "admin");
        var all = await Run(host, s => s.GetPagedAsync(new SocialReportListQuery { Search = "123456" }));
        Assert.Equal("Pérez González, Ana Isabel", Assert.Single(all.Items).PatientName);
    }

    [Fact]
    public async Task Registered_reports_can_be_filtered_by_creation_date()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");

        // Hora de Venezuela (UTC-4): la de las 10:00 p. m. del 15/11 ya es 16/11 en UTC.
        var venezuela = TimeSpan.FromHours(-4);
        foreach (var (record, created) in new[]
                 {
                     ("HC-1", new DateTimeOffset(2026, 11, 15, 22, 0, 0, venezuela)),
                     ("HC-2", new DateTimeOffset(2026, 11, 16, 8, 0, 0, venezuela)),
                     ("HC-3", new DateTimeOffset(2026, 11, 16, 23, 30, 0, venezuela))
                 })
        {
            host.Time.Now = created;
            await Run(host, s => s.CreateAsync(Report(host, r => r.MedicalRecordNumber = record)));
        }

        // El navegador manda el inicio de cada día en su hora local: el 16/11 completo.
        async Task<string[]> Records(DateTimeOffset? from, DateTimeOffset? to) =>
            (await Run(host, s => s.GetPagedAsync(new SocialReportListQuery { CreatedFrom = from, CreatedTo = to })))
            .Items.Select(i => i.MedicalRecordNumber).OrderBy(r => r).ToArray();

        var day = new DateTimeOffset(2026, 11, 16, 0, 0, 0, venezuela);
        Assert.Equal(["HC-2", "HC-3"], await Records(day, day.AddDays(1)));
        Assert.Equal(["HC-1"], await Records(null, day));
        Assert.Equal(["HC-1", "HC-2", "HC-3"], await Records(null, null));

        var error = await Assert.ThrowsAsync<ValidationException>(() => Records(day, day));
        Assert.Contains("createdTo", error.Errors.Keys);
    }

    [Fact]
    public async Task Registered_reports_can_be_filtered_by_admission_date_range()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        foreach (var (record, daysAgo) in new[] { ("HC-1", 20), ("HC-2", 10), ("HC-3", 0) })
        {
            await Run(host, s => s.CreateAsync(Report(host, r =>
            {
                r.MedicalRecordNumber = record;
                r.AdmissionDate = Today.AddDays(-daysAgo);
            })));
        }

        async Task<string[]> Records(DateOnly? from, DateOnly? to) =>
            (await Run(host, s => s.GetPagedAsync(new SocialReportListQuery { AdmissionFrom = from, AdmissionTo = to })))
            .Items.Select(i => i.MedicalRecordNumber).OrderBy(r => r).ToArray();

        // Sin fechas: todos. Los extremos del rango se incluyen. Se puede indicar solo uno.
        Assert.Equal(["HC-1", "HC-2", "HC-3"], await Records(null, null));
        Assert.Equal(["HC-1", "HC-2"], await Records(Today.AddDays(-20), Today.AddDays(-10)));
        Assert.Equal(["HC-2", "HC-3"], await Records(Today.AddDays(-10), null));
        Assert.Equal(["HC-1"], await Records(null, Today.AddDays(-11)));

        var error = await Assert.ThrowsAsync<ValidationException>(() => Records(Today, Today.AddDays(-1)));
        Assert.Contains("admissionTo", error.Errors.Keys);
    }

    [Fact]
    public async Task Each_save_is_recorded_with_who_when_and_what_changed()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        var movistar = await AreaCode(host, "0414");
        ActAs(host, mlopez!.Value, "mlopez");
        var created = host.Time.Now;
        var report = await Run(host, s => s.CreateAsync(Report(host)));

        SocialReportUpsertDto Edited() => Report(host, r =>
        {
            r.LastNames = "Pérez Gómez";
            r.Observations = "Control en 15 días.";
            r.Phones = [new SocialReportPhoneInput { AreaCodeId = movistar, Number = "1234567" }];
        });

        host.Time.Now = created.AddMinutes(5);
        await Run(host, s => s.UpdateAsync(report.Id, Edited()));
        host.Time.Now = created.AddMinutes(9);
        await Run(host, s => s.UpdateAsync(report.Id, Edited())); // mismo contenido: guardó sin cambios

        var history = await Run(host, s => s.GetHistoryAsync(report.Id));
        Assert.Equal(["updated", "updated", "created"], history.Select(h => h.Action));
        Assert.Equal([created.AddMinutes(9).UtcDateTime, created.AddMinutes(5).UtcDateTime, created.UtcDateTime], history.Select(h => h.At));
        Assert.All(history, h => Assert.Equal("mlopez", h.Username));
        Assert.Equal(["Apellidos", "Teléfonos", "Observaciones"], history[1].ChangedFields);
        Assert.Empty(history[0].ChangedFields!);
        Assert.Null(history[2].ChangedFields);

        // Quien no ve el informe tampoco ve su historial.
        var (_, jperez) = await CreateWorker(host, "V-2222222", "jperez");
        ActAs(host, jperez!.Value, "jperez");
        await Assert.ThrowsAsync<NotFoundException>(() => Run(host, s => s.GetHistoryAsync(report.Id)));
    }

    [Fact]
    public async Task Other_values_are_added_once_to_the_master_tables()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");

        var first = await Run(host, s => s.CreateAsync(Report(host, r =>
        {
            r.ReligionOther = "  pentecostal ";
            r.ProfessionOther = "Bioanalista";
            r.Contacts = [new() { KinshipOther = "vecina", Phones = [new() { AreaCodeOther = "0261", Number = "7654321" }] }];
        })));

        // El mismo valor escrito de otra forma reutiliza el registro: no se duplica.
        var second = await Run(host, s => s.CreateAsync(Report(host, r =>
        {
            r.ReligionOther = "PENTECOSTAL";
            r.Contacts = [new() { KinshipOther = "Vecina", Phones = [new() { AreaCodeOther = "0261", Number = "1112233" }] }];
        })));

        var religions = await Db(host, db => db.Religions.Where(x => x.Name.ToLower() == "pentecostal").ToListAsync());
        var religion = Assert.Single(religions);
        Assert.Equal("Pentecostal", religion.Name);
        Assert.Equal(StatusIds.Active, religion.StatusId);
        Assert.Equal("mlopez", religion.CreatedBy);
        Assert.Equal(religion.Id, first.ReligionId);
        Assert.Equal(religion.Id, second.ReligionId);

        var areaCode = Assert.Single(await Db(host, db => db.AreaCodes.Where(a => a.Code == "0261").ToListAsync()));
        Assert.Equal("0261", areaCode.Name);
        Assert.Single(await Db(host, db => db.Kinships.Where(k => k.Name == "Vecina").ToListAsync()));
        Assert.NotNull(first.ProfessionId);
        var contact = Assert.Single(first.Contacts);
        Assert.Equal("0261-7654321 · Vecina", $"{contact.Phones[0].AreaCode}-{contact.Phones[0].Number} · {contact.Kinship}");
    }

    [Fact]
    public async Task Editing_keeps_the_treating_social_worker_and_syncs_the_phones()
    {
        await using var host = await TestHost.CreateAsync();
        var (mine, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        var (mobile, landline) = (await AreaCode(host, "0414"), await AreaCode(host, "0212"));
        var report = await Run(host, s => s.CreateAsync(Report(host, r => r.Phones =
        [
            new() { AreaCodeId = mobile, Number = "1111111" },
            new() { AreaCodeId = landline, Number = "2222222" },
            new() { AreaCodeId = mobile, Number = "3333333" }
        ])));

        var updated = await Run(host, s => s.UpdateAsync(report.Id, Report(host, r =>
        {
            r.Observations = "Se refiere a farmacia.";
            r.Phones = [new() { AreaCodeId = landline, Number = "4444444" }];
        })));

        Assert.Equal(mine, updated.SocialWorkerId);
        Assert.Equal("Se refiere a farmacia.", updated.Observations);
        Assert.Equal("mlopez", updated.UpdatedBy);
        Assert.Equal(("0212", "4444444"), (Assert.Single(updated.Phones).AreaCode, updated.Phones[0].Number));

        // Los que sobran quedan con borrado lógico, como el resto del sistema.
        var rows = await Db(host, db => db.SocialReportPhones.IgnoreQueryFilters().Where(p => p.SocialReportId == report.Id).ToListAsync());
        Assert.Equal(3, rows.Count);
        Assert.Equal(2, rows.Count(p => p.IsDeleted));
    }

    [Fact]
    public async Task Each_relative_has_its_own_name_kinship_and_phones()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        var (mobile, landline) = (await AreaCode(host, "0414"), await AreaCode(host, "0212"));

        var report = await Run(host, s => s.CreateAsync(Report(host, r => r.Contacts =
        [
            new()
            {
                FullName = " Pérez, Rosa ", KinshipOther = "Tía abuela",
                Phones = [new() { AreaCodeId = mobile, Number = "1111111" }, new() { AreaCodeId = landline, Number = "2222222" }]
            },
            new(), // familiar vacío: se ignora
            new() { FullName = "Gómez, Luis", KinshipOther = "Vecino", Phones = [new() { AreaCodeId = mobile, Number = "3333333" }] }
        ])));

        Assert.Equal(
            ["Pérez, Rosa · Tía abuela · 0414-1111111, 0212-2222222", "Gómez, Luis · Vecino · 0414-3333333"],
            report.Contacts.Select(c => $"{c.FullName} · {c.Kinship} · {string.Join(", ", c.Phones.Select(p => $"{p.AreaCode}-{p.Number}"))}"));

        // Se quita el primero: el segundo pasa a ser el familiar 1 y lo que sobra queda con borrado lógico.
        var luis = report.Contacts[1];
        var updated = await Run(host, s => s.UpdateAsync(report.Id, Report(host, r => r.Contacts =
        [
            new() { FullName = luis.FullName, KinshipId = luis.KinshipId, Phones = [new() { AreaCodeId = mobile, Number = "3333333" }] }
        ])));

        var only = Assert.Single(updated.Contacts);
        Assert.Equal(("Gómez, Luis", "Vecino", "3333333"), (only.FullName, only.Kinship, Assert.Single(only.Phones).Number));

        var contactRows = await Db(host, db => db.SocialReportContacts.IgnoreQueryFilters().Where(c => c.SocialReportId == report.Id).ToListAsync());
        Assert.Equal((2, 1), (contactRows.Count, contactRows.Count(c => c.IsDeleted)));
        var phoneRows = await Db(host, db => db.SocialReportPhones.IgnoreQueryFilters()
            .Where(p => p.SocialReportId == report.Id && p.Kind == ReportPhoneKind.Contact).ToListAsync());
        Assert.Equal((3, 2), (phoneRows.Count, phoneRows.Count(p => p.IsDeleted)));
        // Cada teléfono lleva una copia del parentesco de su familiar (columna de la versión anterior).
        Assert.Equal(luis.KinshipId, Assert.Single(phoneRows, p => !p.IsDeleted).KinshipId);

        var history = await Run(host, s => s.GetHistoryAsync(report.Id));
        Assert.Equal(["Familiares o conocidos", "Teléfonos de familiares"], history[0].ChangedFields);
    }

    [Fact]
    public async Task Invalid_data_is_rejected_field_by_field()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        var mobile = await AreaCode(host, "0414");

        var (profession, occupation, country, foreignState) = await Db(host, async db =>
        {
            var colombia = new Country { Code = "CO", Name = "Colombia" };
            var antioquia = new State { Name = "Antioquia", Parent = colombia };
            var p = new Profession { Name = "Docente" };
            var o = new Occupation { Name = "Albañil" };
            db.AddRange(colombia, antioquia, p, o);
            await db.SaveChangesAsync();
            var venezuela = await db.Countries.SingleAsync(c => c.Code == "VE");
            return (p.Id, o.Id, venezuela.Id, antioquia.Id);
        });

        var ex = await Assert.ThrowsAsync<ValidationException>(() => Run(host, s => s.CreateAsync(Report(host, r =>
        {
            r.MedicalRecordNumber = "   ";
            r.AdmissionDate = Today.AddDays(5);
            r.BirthDate = Today.AddDays(10);
            r.IdentityCard = "X-123";
            r.ProfessionId = profession;
            r.OccupationId = occupation;
            r.BirthCountryId = country;
            r.BirthStateId = foreignState;
            r.GenderId = Guid.NewGuid();
            r.ConditionType = "X";
            r.Phones = [new() { AreaCodeId = mobile, Number = "123" }, new() { Number = "1234567" }];
            r.WorkPhones = [new() { AreaCodeOther = "261", Number = "1234567" }];
            // Un familiar de más; el primero con un teléfono de más y el segundo con un número incompleto.
            r.Contacts = [.. Enumerable.Range(0, SocialReportLimits.Contacts + 1).Select(i => new SocialReportContactInput
            {
                FullName = $"Familiar {i}",
                Phones = i switch
                {
                    0 => [.. Enumerable.Range(0, SocialReportLimits.ContactPhones + 1)
                        .Select(_ => new SocialReportPhoneInput { AreaCodeId = mobile, Number = "1234567" })],
                    1 => [new() { AreaCodeId = mobile, Number = "12" }],
                    _ => []
                }
            })];
        }))));

        Assert.Equal(
            new[]
            {
                "admissionDate", "birthDate", "birthStateId", "conditionType", "contacts", "contacts[0].phones",
                "contacts[1].phones[0].number", "genderId", "identityCard", "medicalRecordNumber", "phones[0].number",
                "phones[1].areaCodeId", "professionId", "workPhones[0].areaCodeOther"
            },
            ex.Errors.Keys.Order());
    }

    [Fact]
    public async Task Sex_birth_date_and_condition_type_are_required_for_the_admissions_report()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");

        var missing = await Assert.ThrowsAsync<ValidationException>(() => Run(host, s => s.CreateAsync(Report(host, r =>
        {
            r.GenderId = null;
            r.BirthDate = null;
            r.ConditionType = "  ";
        }))));
        Assert.Equal(["birthDate", "conditionType", "genderId"], missing.Errors.Keys.Order());

        // El código se acepta sin importar mayúsculas y vuelve normalizado; cambiarlo queda en el historial.
        var report = await Run(host, s => s.CreateAsync(Report(host, r => r.ConditionType = "pe")));
        Assert.Equal("PE", report.ConditionType);
        var updated = await Run(host, s => s.UpdateAsync(report.Id, Report(host, r => r.ConditionType = "NA")));
        Assert.Equal("NA", updated.ConditionType);
        var history = await Run(host, s => s.GetHistoryAsync(report.Id));
        Assert.Equal(["Tipo de condición"], history[0].ChangedFields);
    }

    [Fact]
    public async Task Fields_removed_from_the_form_keep_their_saved_data_when_editing()
    {
        await using var host = await TestHost.CreateAsync();
        var (_, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        var report = await Run(host, s => s.CreateAsync(Report(host)));

        // Un informe de antes del cambio, con datos en las columnas que salieron del formulario.
        var raceId = await Db(host, async db =>
        {
            var race = new Race { Name = "Mestiza" };
            db.Races.Add(race);
            var entry = db.Entry(await db.SocialReports.SingleAsync(r => r.Id == report.Id));
            entry.Property("RaceId").CurrentValue = race.Id;
            entry.Property("HasIpasme").CurrentValue = true;
            entry.Property("ReferredBy").CurrentValue = "Hospital Vargas";
            entry.Property("IsPediatric").CurrentValue = true;
            entry.Property("GuardianFullName").CurrentValue = "Pérez, José";
            entry.Property("ClinicalDiagnosis").CurrentValue = "Carcinoma de mama";
            await db.SaveChangesAsync();
            return race.Id;
        });

        await Run(host, s => s.UpdateAsync(report.Id, Report(host, r => r.Observations = "Control en 15 días.")));

        var kept = await Db(host, db => db.SocialReports.Where(r => r.Id == report.Id)
            .Select(r => new
            {
                RaceId = EF.Property<Guid?>(r, "RaceId"),
                HasIpasme = EF.Property<bool?>(r, "HasIpasme"),
                ReferredBy = EF.Property<string?>(r, "ReferredBy"),
                IsPediatric = EF.Property<bool>(r, "IsPediatric"),
                Guardian = EF.Property<string?>(r, "GuardianFullName"),
                Diagnosis = EF.Property<string?>(r, "ClinicalDiagnosis")
            })
            .SingleAsync());
        Assert.Equal(raceId, kept.RaceId);
        Assert.True(kept.HasIpasme);
        Assert.Equal("Hospital Vargas", kept.ReferredBy);
        Assert.True(kept.IsPediatric);
        Assert.Equal("Pérez, José", kept.Guardian);
        Assert.Equal("Carcinoma de mama", kept.Diagnosis);

        // El historial solo nombra lo que se cambió en el formulario.
        var history = await Run(host, s => s.GetHistoryAsync(report.Id));
        Assert.Equal(["Observaciones"], history[0].ChangedFields);
    }

    [Fact]
    public async Task Social_worker_with_reports_cannot_be_deleted()
    {
        await using var host = await TestHost.CreateAsync();
        var (worker, mlopez) = await CreateWorker(host, "V-1111111", "mlopez");
        ActAs(host, mlopez!.Value, "mlopez");
        await Run(host, s => s.CreateAsync(Report(host)));

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            host.RunAsync(sp => sp.GetRequiredService<ISocialWorkerService>().DeleteAsync(worker)));
    }

    [Theory]
    [InlineData("1980-05-20", "2026-11-16", "46 años")]
    [InlineData("2025-11-16", "2026-11-16", "1 año")]
    [InlineData("2026-03-17", "2026-11-16", "7 meses")]
    [InlineData("2026-10-16", "2026-11-16", "1 mes")]
    [InlineData("2026-11-04", "2026-11-16", "12 días")]
    public void Age_is_described_at_the_admission_date(string birth, string admission, string expected)
        => Assert.Equal(expected, PatientAge.Describe(DateOnly.Parse(birth), DateOnly.Parse(admission)));
}
