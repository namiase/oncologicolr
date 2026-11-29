using Microsoft.EntityFrameworkCore;
using TrabajoSocial.Domain.Entities.Reports;

namespace TrabajoSocial.Application.Reports;

/// <summary>Historial de guardados: cada vez que se crea o se edita un informe queda quién, cuándo y qué cambió.</summary>
public sealed partial class SocialReportService
{
    private const string FieldSeparator = "; ";

    public async Task<IReadOnlyList<SocialReportChangeDto>> GetHistoryAsync(Guid id, CancellationToken ct = default)
    {
        var actor = await GetActorAsync(ct);
        if (!await Visible(actor).AnyAsync(r => r.Id == id, ct))
        {
            throw NotFound();
        }

        var rows = await changes.Query()
            .Where(c => c.SocialReportId == id)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new { c.Id, c.CreatedAt, c.Action, c.CreatedBy, c.UserFullName, c.ChangedFields })
            .ToListAsync(ct);

        return rows
            .Select(c => new SocialReportChangeDto(
                c.Id,
                DateTime.SpecifyKind(c.CreatedAt, DateTimeKind.Utc),
                c.Action == ReportChangeAction.Created ? "created" : "updated",
                c.CreatedBy,
                c.UserFullName,
                c.ChangedFields?.Split(FieldSeparator, StringSplitOptions.RemoveEmptyEntries)))
            .ToList();
    }

    private Task RecordChangeAsync(SocialReport report, ReportChangeAction action, Actor actor, IEnumerable<string>? changedFields, CancellationToken ct)
    {
        var fields = changedFields is null ? null : string.Join(FieldSeparator, changedFields);
        if (fields?.Length > SocialReportChangeLimits.ChangedFields)
        {
            fields = fields[..(SocialReportChangeLimits.ChangedFields - 1)] + "…";
        }

        return changes.AddAsync(new SocialReportChange
        {
            SocialReport = report,
            Action = action,
            UserFullName = actor.FullName.Length > SocialReportChangeLimits.UserFullName
                ? actor.FullName[..SocialReportChangeLimits.UserFullName]
                : actor.FullName,
            ChangedFields = fields
        }, ct);
    }

    /// <summary>Campos que cambiaron entre dos fotos del informe, con el nombre del formulario en papel.</summary>
    private static List<string> ChangedFields(IReadOnlyDictionary<string, string?> before, IReadOnlyDictionary<string, string?> after)
        => after.Where(field => !string.Equals(before.GetValueOrDefault(field.Key), field.Value, StringComparison.Ordinal))
            .Select(field => field.Key)
            .ToList();

    /// <summary>Foto de los datos del informe (en el orden del formulario) para saber qué cambió al editar.</summary>
    private static Dictionary<string, string?> Snapshot(SocialReport r)
    {
        string Phones(IEnumerable<SocialReportPhone> phones) => string.Join(
            " / ",
            phones.Where(p => !p.IsDeleted).OrderBy(p => p.SortOrder).Select(p => $"{p.AreaCodeId}-{p.Number}"));
        string PhonesOf(ReportPhoneKind kind) => Phones(r.Phones.Where(p => p.Kind == kind));

        // Los teléfonos nuevos de un familiar todavía no están en contact.Phones: se buscan por su familiar.
        var contacts = r.Contacts.Where(c => !c.IsDeleted).OrderBy(c => c.SortOrder).ToList();
        var contactPhones = r.Phones.Where(p => p.Kind == ReportPhoneKind.Contact).ToList();

        return new Dictionary<string, string?>
        {
            ["Historia clínica"] = r.MedicalRecordNumber,
            ["Fecha de ingreso"] = r.AdmissionDate.ToString("O"),
            ["Religión"] = r.ReligionId?.ToString(),
            ["Apellidos"] = r.LastNames,
            ["Nombres"] = r.FirstNames,
            ["Cédula"] = r.IdentityCard,
            ["Pasaporte"] = r.PassportNumber,
            ["Lugar de nacimiento"] = r.BirthPlace,
            ["País de nacimiento"] = r.BirthCountryId?.ToString(),
            ["Estado de nacimiento"] = r.BirthStateId?.ToString(),
            ["Fecha de nacimiento"] = r.BirthDate?.ToString("O"),
            ["Sexo"] = r.GenderId?.ToString(),
            ["Estado civil"] = r.MaritalStatusId?.ToString(),
            ["Grado de instrucción"] = r.EducationLevelId?.ToString(),
            ["Profesión u oficio"] = $"{r.ProfessionId}|{r.OccupationId}",
            ["Dirección de habitación"] = r.HomeAddress,
            ["Localidad"] = r.Locality,
            ["Teléfonos"] = PhonesOf(ReportPhoneKind.Patient),
            ["IVSS"] = r.HasIvss?.ToString(),
            ["Otra seguridad social"] = r.OtherSocialSecurity,
            ["Lugar de trabajo"] = r.Workplace,
            ["Dirección del trabajo"] = r.WorkAddress,
            ["Horario"] = r.WorkSchedule,
            ["Teléfonos del trabajo"] = PhonesOf(ReportPhoneKind.Work),
            ["Dirección de familiares"] = r.ContactAddress,
            ["Familiares o conocidos"] = string.Join(" / ", contacts.Select(c => $"{c.FullName}|{c.KinshipId}")),
            ["Teléfonos de familiares"] = string.Join(
                " | ", contacts.Select(c => Phones(contactPhones.Where(p => p.Contact == c || (p.ContactId == c.Id && c.Id != Guid.Empty))))),
            ["Área socioeconómica"] = r.SocioeconomicArea,
            ["Área físico ambiental"] = r.PhysicalEnvironmentArea,
            ["Área psicosocial"] = r.PsychosocialArea,
            ["Área médico social"] = r.MedicalSocialArea,
            ["Servicios a que refieren"] = r.ReferralServices,
            ["Observaciones"] = r.Observations,
            ["Tipo de condición"] = ConditionTypes.Code(r.ConditionType)
        };
    }
}
