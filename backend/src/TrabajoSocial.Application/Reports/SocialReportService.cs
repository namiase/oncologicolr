using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TrabajoSocial.Application.Catalogs;
using TrabajoSocial.Application.Common;
using TrabajoSocial.Application.Common.Exceptions;
using TrabajoSocial.Application.Common.Interfaces;
using TrabajoSocial.Application.Common.Models;
using TrabajoSocial.Domain.Constants;
using TrabajoSocial.Domain.Entities.Reports;
using TrabajoSocial.Domain.Entities.Security;
using TrabajoSocial.Domain.Entities.Settings;
using TrabajoSocial.Domain.Entities.SocialWorkers;

namespace TrabajoSocial.Application.Reports;

public interface ISocialReportService
{
    Task<SocialReportContextDto> GetContextAsync(CancellationToken ct = default);
    Task<PagedResult<SocialReportListItemDto>> GetPagedAsync(SocialReportListQuery query, CancellationToken ct = default);
    Task<SocialReportDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<SocialReportDto> CreateAsync(SocialReportUpsertDto dto, CancellationToken ct = default);
    Task<SocialReportDto> UpdateAsync(Guid id, SocialReportUpsertDto dto, CancellationToken ct = default);

    /// <param name="signerId">Solo administradores: otra trabajadora social para la firma del PDF.</param>
    Task<SocialReportFile> GetPdfAsync(Guid id, Guid? signerId = null, CancellationToken ct = default);

    /// <summary>Cada vez que se guardó el informe (creación y ediciones), del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<SocialReportChangeDto>> GetHistoryAsync(Guid id, CancellationToken ct = default);

    /// <summary>Reporte de admisiones por género y edad, por día de ingreso.</summary>
    Task<AdmissionReportDto> GetAdmissionReportAsync(AdmissionReportQuery query, CancellationToken ct = default);

    /// <param name="format">"pdf" o "xlsx".</param>
    Task<ReportFile> GetAdmissionReportFileAsync(AdmissionReportQuery query, string format, CancellationToken ct = default);

    /// <summary>Relación diaria de casos atendidos en servicio de admisión (un día de ingreso).</summary>
    Task<DailyCasesReportDto> GetDailyCasesAsync(DailyCasesQuery query, CancellationToken ct = default);

    /// <param name="format">"pdf" (Carta vertical) o "xlsx".</param>
    Task<ReportFile> GetDailyCasesFileAsync(DailyCasesQuery query, string format, CancellationToken ct = default);
}

/// <summary>
/// Informes sociales (entrevista preliminar). Un administrador ve todos; los demás usuarios,
/// solo los que crearon o en los que son la trabajadora tratante. Para el resto, el informe
/// "no existe" (404): no se revela que existe.
/// </summary>
public sealed partial class SocialReportService(
    IRepository<SocialReport> reports,
    IRepository<SocialReportPhone> phones,
    IRepository<SocialReportContact> contacts,
    IRepository<SocialReportChange> changes,
    IRepository<SocialWorker> socialWorkers,
    IRepository<User> users,
    IRepository<CompanySetting> settings,
    ICatalogServiceFactory catalogs,
    ICurrentUserService currentUser,
    IFileStorage fileStorage,
    ISocialReportPdfRenderer pdfRenderer,
    IAdmissionReportRenderer admissionRenderer,
    IDailyCasesReportRenderer dailyCasesRenderer,
    IUnitOfWork unitOfWork,
    TimeProvider time) : ISocialReportService
{
    private static readonly DateOnly MinAdmissionDate = new(1950, 1, 1);
    private static readonly DateOnly MinBirthDate = new(1900, 1, 1);

    /// <summary>Usuario que hace la petición.</summary>
    private sealed record Actor(string Username, string FullName, bool IsAdministrator, SocialWorkerSummaryDto? SocialWorker);

    /// <summary>Valor de una lista: un registro de la tabla maestra o un texto nuevo ("Otro").</summary>
    private sealed record Choice(Guid? Id, string? Other)
    {
        public bool IsSet => Id is not null || Other is not null;
    }

    /// <summary>Teléfono validado, antes de resolver los "Otro".</summary>
    private sealed record PhoneDraft(Choice AreaCode, string Number);

    /// <summary>Teléfono listo para guardar.</summary>
    private sealed record PhoneRow(Guid AreaCodeId, string Number);

    /// <summary>Familiar o conocido validado, antes de resolver los "Otro".</summary>
    private sealed record ContactDraft(string? FullName, Choice Kinship, List<PhoneDraft> Phones);

    /// <summary>Familiar o conocido listo para guardar.</summary>
    private sealed record ContactRow(string? FullName, Guid? KinshipId, List<PhoneRow> Phones);

    public async Task<SocialReportContextDto> GetContextAsync(CancellationToken ct = default)
    {
        var actor = await GetActorAsync(ct);
        return new SocialReportContextDto(actor.SocialWorker, actor.IsAdministrator);
    }

    public async Task<PagedResult<SocialReportListItemDto>> GetPagedAsync(SocialReportListQuery query, CancellationToken ct = default)
    {
        if (query.AdmissionFrom is { } from && query.AdmissionTo is { } to && to < from)
        {
            throw new ValidationException("admissionTo", "La fecha final debe ser igual o posterior a la inicial.");
        }

        if (query.CreatedFrom is { } createdFrom && query.CreatedTo is { } createdTo && createdTo <= createdFrom)
        {
            throw new ValidationException("createdTo", "La fecha final debe ser igual o posterior a la inicial.");
        }

        var actor = await GetActorAsync(ct);
        var q = Visible(actor);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(r => r.MedicalRecordNumber.Contains(s) || r.LastNames.Contains(s)
                             || r.FirstNames.Contains(s) || (r.IdentityCard != null && r.IdentityCard.Contains(s)));
        }

        if (query.AdmissionFrom is { } admissionFrom)
        {
            q = q.Where(r => r.AdmissionDate >= admissionFrom);
        }

        if (query.AdmissionTo is { } admissionTo)
        {
            q = q.Where(r => r.AdmissionDate <= admissionTo);
        }

        // CreatedAt se guarda en UTC.
        if (query.CreatedFrom is { } since)
        {
            var sinceUtc = since.UtcDateTime;
            q = q.Where(r => r.CreatedAt >= sinceUtc);
        }

        if (query.CreatedTo is { } before)
        {
            var beforeUtc = before.UtcDateTime;
            q = q.Where(r => r.CreatedAt < beforeUtc);
        }

        var desc = query.SortDesc;
        q = query.SortBy?.ToLowerInvariant() switch
        {
            "medicalrecordnumber" => desc ? q.OrderByDescending(r => r.MedicalRecordNumber) : q.OrderBy(r => r.MedicalRecordNumber),
            "patientname" => desc
                ? q.OrderByDescending(r => r.LastNames).ThenByDescending(r => r.FirstNames)
                : q.OrderBy(r => r.LastNames).ThenBy(r => r.FirstNames),
            "admissiondate" => desc ? q.OrderByDescending(r => r.AdmissionDate) : q.OrderBy(r => r.AdmissionDate),
            _ => q.OrderByDescending(r => r.CreatedAt)
        };

        return await q
            .Select(r => new SocialReportListItemDto(
                r.Id,
                r.MedicalRecordNumber,
                r.LastNames + ", " + r.FirstNames,
                r.IdentityCard,
                r.AdmissionDate,
                r.SocialWorkerId,
                r.SocialWorker != null ? r.SocialWorker.FirstNames + " " + r.SocialWorker.LastNames : null,
                r.CreatedAt,
                r.UpdatedAt))
            .ToPagedResultAsync(query.Page, query.PageSize, ct);
    }

    public async Task<SocialReportDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await GetAsync(id, await GetActorAsync(ct), ct);

    public async Task<SocialReportDto> CreateAsync(SocialReportUpsertDto dto, CancellationToken ct = default)
    {
        var actor = await GetActorAsync(ct);
        var entity = new SocialReport();
        await ApplyAsync(entity, dto, actor, isNew: true, ct);
        await reports.AddAsync(entity, ct);
        await RecordChangeAsync(entity, ReportChangeAction.Created, actor, changedFields: null, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return (await GetAsync(entity.Id, actor, ct))!;
    }

    public async Task<SocialReportDto> UpdateAsync(Guid id, SocialReportUpsertDto dto, CancellationToken ct = default)
    {
        var actor = await GetActorAsync(ct);
        if (!await Visible(actor).AnyAsync(r => r.Id == id, ct))
        {
            throw NotFound();
        }

        var entity = await reports.QueryTracked()
                         .Include(r => r.Phones)
                         .Include(r => r.Contacts)
                         .FirstOrDefaultAsync(r => r.Id == id, ct)
                     ?? throw NotFound();
        var before = Snapshot(entity);
        await ApplyAsync(entity, dto, actor, isNew: false, ct);
        // Queda registrado quién guardó, a qué hora y qué campos cambió (vacío si guardó sin cambios).
        await RecordChangeAsync(entity, ReportChangeAction.Updated, actor, ChangedFields(before, Snapshot(entity)), ct);
        await unitOfWork.SaveChangesAsync(ct);
        return (await GetAsync(id, actor, ct))!;
    }

    public async Task<SocialReportFile> GetPdfAsync(Guid id, Guid? signerId = null, CancellationToken ct = default)
    {
        var actor = await GetActorAsync(ct);
        var row = await Visible(actor)
            .Where(r => r.Id == id)
            .Select(r => new
            {
                Report = r,
                Religion = r.Religion!.Name,
                BirthCountry = r.BirthCountry!.Name,
                BirthState = r.BirthState!.Name,
                GenderCode = r.Gender!.Code,
                GenderName = r.Gender!.Name,
                MaritalStatus = r.MaritalStatus!.Name,
                EducationLevel = r.EducationLevel!.Name,
                Profession = r.Profession!.Name,
                Occupation = r.Occupation!.Name,
                Worker = r.SocialWorker,
                Phones = r.Phones
                    .Where(p => !p.IsDeleted && p.Kind != ReportPhoneKind.Contact)
                    .OrderBy(p => p.SortOrder)
                    .Select(p => new { p.Kind, Phone = (p.AreaCode.Code ?? p.AreaCode.Name) + "-" + p.Number })
                    .ToList(),
                Contacts = r.Contacts
                    .Where(c => !c.IsDeleted)
                    .OrderBy(c => c.SortOrder)
                    .Select(c => new
                    {
                        c.FullName,
                        Kinship = c.Kinship != null ? c.Kinship.Name : null,
                        Phones = c.Phones
                            .Where(p => !p.IsDeleted)
                            .OrderBy(p => p.SortOrder)
                            .Select(p => (p.AreaCode.Code ?? p.AreaCode.Name) + "-" + p.Number)
                            .ToList()
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(ct) ?? throw NotFound();

        var r = row.Report;

        // Firma: la trabajadora del informe; un administrador puede elegir otra al imprimir.
        var signer = row.Worker;
        if (actor.IsAdministrator && signerId is { } chosen && chosen != signer?.Id)
        {
            signer = await socialWorkers.Query().FirstOrDefaultAsync(w => w.Id == chosen, ct)
                     ?? throw new ValidationException("socialWorkerId", "La trabajadora social seleccionada no existe.");
        }

        // Código de área + número, separados por "/".
        string? PhoneList(ReportPhoneKind kind) => Join(" / ", [.. row.Phones.Where(p => p.Kind == kind).Select(p => p.Phone)]);

        // Cada familiar: sus teléfonos y, al final, el parentesco ("0414-1234567 / 0212-8701234 (Hermana)").
        var contactLines = row.Contacts
            .Select(c => new PrintContact(c.FullName, Join(" ", Join(" / ", [.. c.Phones]), c.Kinship is null ? null : $"({c.Kinship})")))
            .ToList();
        var branding = await settings.Query().OrderBy(s => s.CreatedAt).FirstOrDefaultAsync(ct);
        var headerImage = branding?.ReportHeaderPath is { } headerPath ? await fileStorage.ReadAsync(headerPath, ct) : null;
        var logo = headerImage is null && branding?.LogoPath is { } logoPath ? await fileStorage.ReadAsync(logoPath, ct) : null;

        var genders = await catalogs.Get("genders").GetLookupAsync(null, ct);
        var maritalStatuses = await catalogs.Get("marital-statuses").GetLookupAsync(null, ct);
        var nationality = r.IdentityCard?[..1];

        var model = new SocialReportPrintModel
        {
            InstitutionName = InstitutionName(branding),
            HeaderImage = headerImage,
            Logo = logo,

            MedicalRecordNumber = r.MedicalRecordNumber,
            AdmissionDate = FormatDate(r.AdmissionDate),
            Religion = row.Religion,

            PatientName = $"{r.LastNames}, {r.FirstNames}",
            IdentityNumber = r.IdentityCard?[2..],
            Nationality = [new PrintOption("V", nationality == "V"), new PrintOption("E", nationality == "E")],
            PassportNumber = r.PassportNumber,
            BirthPlace = r.BirthPlace,
            BirthCountry = row.BirthCountry,
            BirthState = row.BirthState,
            BirthDate = r.BirthDate is { } birth ? FormatDate(birth) : null,
            Age = r.BirthDate is { } b ? PatientAge.Describe(b, r.AdmissionDate) : null,
            Gender = Options(genders, r.GenderId, row.GenderCode ?? row.GenderName, g => g.Code ?? g.Name),
            MaritalStatus = Options(maritalStatuses, r.MaritalStatusId, row.MaritalStatus, m => m.Name),
            EducationLevel = row.EducationLevel,
            ProfessionOrOccupation = row.Profession ?? row.Occupation,
            HomeAddress = r.HomeAddress,
            Phones = PhoneList(ReportPhoneKind.Patient),

            Ivss = [new PrintOption("Sí", r.HasIvss == true), new PrintOption("No", r.HasIvss == false)],
            OtherSocialSecurity = r.OtherSocialSecurity,

            Workplace = r.Workplace,
            WorkAddress = r.WorkAddress,
            WorkPhones = PhoneList(ReportPhoneKind.Work),
            WorkSchedule = r.WorkSchedule,

            ContactAddress = r.ContactAddress,
            Contacts = contactLines,

            SocioeconomicArea = r.SocioeconomicArea,
            PhysicalEnvironmentArea = r.PhysicalEnvironmentArea,
            PsychosocialArea = r.PsychosocialArea,
            MedicalSocialArea = r.MedicalSocialArea,
            ReferralServices = r.ReferralServices,
            Observations = r.Observations,

            SocialWorkerName = signer?.FullName,
            SocialWorkerIdentityCard = signer?.IdentityCard,
            SocialWorkerAntsNumber = signer?.AntsRegistrationNumber,
            SocialWorkerAssociation = signer?.SocialWorkersAssociation
        };

        return new SocialReportFile(pdfRenderer.Render(model), FileName(r));
    }

    // ---------------------------------------------------------------------------------------

    private async Task<Actor> GetActorAsync(CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Sesión no válida.");
        var user = await users.Query()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Username,
                u.FullName,
                IsAdministrator = u.Role.Name == RoleNames.Administrator,
                WorkerId = u.SocialWorker != null && u.SocialWorker.StatusId == StatusIds.Active
                    ? u.SocialWorker.Id
                    : (Guid?)null
            })
            .FirstOrDefaultAsync(ct) ?? throw new AuthenticationFailedException("Sesión no válida.");

        var worker = user.WorkerId is { } workerId
            ? await socialWorkers.Query()
                .Where(w => w.Id == workerId)
                .Select(w => new SocialWorkerSummaryDto(
                    w.Id, w.FirstNames + " " + w.LastNames, w.IdentityCard, w.AntsRegistrationNumber, w.SocialWorkersAssociation))
                .FirstOrDefaultAsync(ct)
            : null;
        return new Actor(user.Username, user.FullName, user.IsAdministrator, worker);
    }

    /// <summary>
    /// Informes no eliminados que el usuario puede ver. Se ignoran los filtros globales para que
    /// un catálogo o una trabajadora eliminados después no oculten el informe ni sus datos.
    /// </summary>
    private IQueryable<SocialReport> Visible(Actor actor)
    {
        var q = reports.Query().IgnoreQueryFilters().Where(r => !r.IsDeleted);
        if (actor.IsAdministrator)
        {
            return q;
        }

        var username = actor.Username;
        var workerId = actor.SocialWorker?.Id;
        return q.Where(r => r.CreatedBy == username || r.SocialWorkerId == workerId);
    }

    private Task<SocialReportDto?> GetAsync(Guid id, Actor actor, CancellationToken ct)
        => Visible(actor).Where(r => r.Id == id).Select(r => new SocialReportDto
        {
            Id = r.Id,
            MedicalRecordNumber = r.MedicalRecordNumber,
            AdmissionDate = r.AdmissionDate,
            ReligionId = r.ReligionId,
            LastNames = r.LastNames,
            FirstNames = r.FirstNames,
            IdentityCard = r.IdentityCard,
            PassportNumber = r.PassportNumber,
            BirthPlace = r.BirthPlace,
            BirthCountryId = r.BirthCountryId,
            BirthStateId = r.BirthStateId,
            BirthDate = r.BirthDate,
            GenderId = r.GenderId,
            MaritalStatusId = r.MaritalStatusId,
            EducationLevelId = r.EducationLevelId,
            ProfessionId = r.ProfessionId,
            OccupationId = r.OccupationId,
            HomeAddress = r.HomeAddress,
            Locality = r.Locality,
            Phones = r.Phones
                .Where(p => !p.IsDeleted && p.Kind == ReportPhoneKind.Patient)
                .OrderBy(p => p.SortOrder)
                .Select(p => new SocialReportPhoneDto(p.AreaCodeId, p.AreaCode.Code ?? p.AreaCode.Name, p.Number))
                .ToList(),
            HasIvss = r.HasIvss,
            OtherSocialSecurity = r.OtherSocialSecurity,
            Workplace = r.Workplace,
            WorkAddress = r.WorkAddress,
            WorkPhones = r.Phones
                .Where(p => !p.IsDeleted && p.Kind == ReportPhoneKind.Work)
                .OrderBy(p => p.SortOrder)
                .Select(p => new SocialReportPhoneDto(p.AreaCodeId, p.AreaCode.Code ?? p.AreaCode.Name, p.Number))
                .ToList(),
            WorkSchedule = r.WorkSchedule,
            ContactAddress = r.ContactAddress,
            Contacts = r.Contacts
                .Where(c => !c.IsDeleted)
                .OrderBy(c => c.SortOrder)
                .Select(c => new SocialReportContactDto(
                    c.FullName,
                    c.KinshipId,
                    c.Kinship != null ? c.Kinship.Name : null,
                    c.Phones
                        .Where(p => !p.IsDeleted)
                        .OrderBy(p => p.SortOrder)
                        .Select(p => new SocialReportPhoneDto(p.AreaCodeId, p.AreaCode.Code ?? p.AreaCode.Name, p.Number))
                        .ToList()))
                .ToList(),
            SocioeconomicArea = r.SocioeconomicArea,
            PhysicalEnvironmentArea = r.PhysicalEnvironmentArea,
            PsychosocialArea = r.PsychosocialArea,
            MedicalSocialArea = r.MedicalSocialArea,
            ReferralServices = r.ReferralServices,
            Observations = r.Observations,
            ConditionType = ConditionTypes.Code(r.ConditionType),
            SocialWorkerId = r.SocialWorkerId,
            SocialWorkerName = r.SocialWorker != null ? r.SocialWorker.FirstNames + " " + r.SocialWorker.LastNames : null,
            CreatedAt = r.CreatedAt,
            CreatedBy = r.CreatedBy,
            UpdatedAt = r.UpdatedAt,
            UpdatedBy = r.UpdatedBy
        }).FirstOrDefaultAsync(ct);

    private async Task ApplyAsync(SocialReport entity, SocialReportUpsertDto dto, Actor actor, bool isNew, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var socialWorkerId = await ResolveSocialWorkerAsync(entity, dto.SocialWorkerId, actor, isNew, errors, ct);

        var medicalRecordNumber = Clean(dto.MedicalRecordNumber);
        // Nombres y apellidos con mayúscula al inicio de cada palabra; los demás textos, en la primera letra.
        var lastNames = TextCase.Name(Clean(dto.LastNames));
        var firstNames = TextCase.Name(Clean(dto.FirstNames));
        if (medicalRecordNumber is null)
        {
            errors["medicalRecordNumber"] = ["El N° de historia clínica es obligatorio."];
        }

        if (lastNames is null)
        {
            errors["lastNames"] = ["Los apellidos son obligatorios."];
        }

        if (firstNames is null)
        {
            errors["firstNames"] = ["Los nombres son obligatorios."];
        }

        // La fecha local de Venezuela nunca es posterior a la fecha UTC; el día extra cubre relojes desfasados.
        var latestAdmission = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(1);
        var admission = dto.AdmissionDate ?? default;
        if (dto.AdmissionDate is null)
        {
            errors["admissionDate"] = ["La fecha de ingreso es obligatoria."];
        }
        else if (admission > latestAdmission || admission < MinAdmissionDate)
        {
            errors["admissionDate"] = ["La fecha de ingreso no puede ser futura."];
        }

        // Sexo, fecha de nacimiento y tipo de condición son obligatorios: con ellos se arma el
        // reporte de admisiones por género y edad.
        if (dto.BirthDate is not { } birthDate)
        {
            errors["birthDate"] = ["La fecha de nacimiento es obligatoria."];
        }
        else if (birthDate < MinBirthDate || (dto.AdmissionDate is not null && birthDate > admission))
        {
            errors["birthDate"] = ["La fecha de nacimiento debe ser anterior a la fecha de ingreso."];
        }

        if (dto.GenderId is null)
        {
            errors["genderId"] = ["Seleccione el sexo."];
        }

        var conditionType = ConditionTypes.FromCode(dto.ConditionType);
        if (conditionType is null)
        {
            errors["conditionType"] = ["Seleccione el tipo de condición: pobreza (P), pobreza extrema (PE) o no aplica (NA)."];
        }

        var identityCard = NormalizeOptional(dto.IdentityCard, IdentityCards.Normalize, "identityCard", IdentityCards.FormatError, errors);

        // Listas: un registro de la tabla maestra o un valor nuevo escrito en "Otro".
        var religion = await CheckChoiceAsync("religions", dto.ReligionId, dto.ReligionOther, entity.ReligionId, "religion", errors, ct);
        var maritalStatus = await CheckChoiceAsync(
            "marital-statuses", dto.MaritalStatusId, dto.MaritalStatusOther, entity.MaritalStatusId, "maritalStatus", errors, ct);
        var educationLevel = await CheckChoiceAsync(
            "education-levels", dto.EducationLevelId, dto.EducationLevelOther, entity.EducationLevelId, "educationLevel", errors, ct);
        var profession = await CheckChoiceAsync(
            "professions", dto.ProfessionId, dto.ProfessionOther, entity.ProfessionId, "profession", errors, ct);
        var occupation = await CheckChoiceAsync(
            "occupations", dto.OccupationId, dto.OccupationOther, entity.OccupationId, "occupation", errors, ct);
        if (profession.IsSet && occupation.IsSet)
        {
            errors["professionId"] = ["Indique la profesión o el oficio, no ambos."];
        }

        await CheckCatalogAsync("genders", dto.GenderId, entity.GenderId, "genderId", errors, ct);
        await CheckCatalogAsync("countries", dto.BirthCountryId, entity.BirthCountryId, "birthCountryId", errors, ct);
        await CheckCatalogAsync("states", dto.BirthStateId, entity.BirthStateId, "birthStateId", errors, ct,
            dto.BirthCountryId, "El estado no pertenece al país seleccionado.");

        var patientPhones = await CheckPhonesAsync(
            CurrentPhones(entity, ReportPhoneKind.Patient), dto.Phones, "phones", SocialReportLimits.PatientPhones, errors, ct);
        var workPhones = await CheckPhonesAsync(
            CurrentPhones(entity, ReportPhoneKind.Work), dto.WorkPhones, "workPhones", SocialReportLimits.WorkPhones, errors, ct);
        var contactDrafts = await CheckContactsAsync(entity, dto.Contacts, errors, ct);

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        // Los valores nuevos se agregan a las tablas maestras antes de tocar el informe: agregarlos
        // guarda en la base, y al editar no debe quedar guardado el informe a medias.
        var religionId = await ResolveAsync("religions", religion, ct);
        var maritalStatusId = await ResolveAsync("marital-statuses", maritalStatus, ct);
        var educationLevelId = await ResolveAsync("education-levels", educationLevel, ct);
        var professionId = await ResolveAsync("professions", profession, ct);
        var occupationId = await ResolveAsync("occupations", occupation, ct);

        var patientRows = await ResolvePhonesAsync(patientPhones, ct);
        var workRows = await ResolvePhonesAsync(workPhones, ct);
        var contactRows = new List<ContactRow>();
        foreach (var draft in contactDrafts)
        {
            contactRows.Add(new ContactRow(
                draft.FullName, await ResolveAsync("kinships", draft.Kinship, ct), await ResolvePhonesAsync(draft.Phones, ct)));
        }

        entity.MedicalRecordNumber = medicalRecordNumber!;
        entity.AdmissionDate = admission;
        entity.ReligionId = religionId;
        entity.LastNames = lastNames!;
        entity.FirstNames = firstNames!;
        entity.IdentityCard = identityCard;
        entity.PassportNumber = Clean(dto.PassportNumber);
        entity.BirthPlace = TextCase.Sentence(Clean(dto.BirthPlace));
        entity.BirthCountryId = dto.BirthCountryId;
        entity.BirthStateId = dto.BirthStateId;
        entity.BirthDate = dto.BirthDate;
        entity.GenderId = dto.GenderId;
        entity.MaritalStatusId = maritalStatusId;
        entity.EducationLevelId = educationLevelId;
        entity.ProfessionId = professionId;
        entity.OccupationId = occupationId;
        entity.HomeAddress = TextCase.Sentence(Clean(dto.HomeAddress));
        entity.Locality = TextCase.Sentence(Clean(dto.Locality));

        entity.HasIvss = dto.HasIvss;
        entity.OtherSocialSecurity = TextCase.Sentence(Clean(dto.OtherSocialSecurity));

        entity.Workplace = TextCase.Sentence(Clean(dto.Workplace));
        entity.WorkAddress = TextCase.Sentence(Clean(dto.WorkAddress));
        entity.WorkSchedule = TextCase.Sentence(Clean(dto.WorkSchedule));

        entity.ContactAddress = TextCase.Sentence(Clean(dto.ContactAddress));

        entity.SocioeconomicArea = TextCase.Sentence(CleanText(dto.SocioeconomicArea));
        entity.PhysicalEnvironmentArea = TextCase.Sentence(CleanText(dto.PhysicalEnvironmentArea));
        entity.PsychosocialArea = TextCase.Sentence(CleanText(dto.PsychosocialArea));
        entity.MedicalSocialArea = TextCase.Sentence(CleanText(dto.MedicalSocialArea));
        entity.ReferralServices = TextCase.Sentence(CleanText(dto.ReferralServices));
        entity.Observations = TextCase.Sentence(CleanText(dto.Observations));
        entity.ConditionType = conditionType;

        entity.SocialWorkerId = socialWorkerId;

        SyncPhones(entity, ReportPhoneKind.Patient, CurrentPhones(entity, ReportPhoneKind.Patient), patientRows);
        SyncPhones(entity, ReportPhoneKind.Work, CurrentPhones(entity, ReportPhoneKind.Work), workRows);
        SyncContacts(entity, contactRows);
    }

    /// <summary>
    /// Trabajadora tratante.
    /// <list type="bullet">
    /// <item>Usuario con trabajadora vinculada: al crear, la suya (lo que mande el formulario se
    /// ignora); al editar, no cambia.</item>
    /// <item>Usuario sin trabajadora vinculada: la elige en el formulario entre las activas
    /// (<paramref name="chosen"/>), al crear y al editar. Es obligatoria, salvo para un
    /// administrador, que puede dejarla sin asignar y elegir quién firma al ver el informe.</item>
    /// </list>
    /// </summary>
    private async Task<Guid?> ResolveSocialWorkerAsync(
        SocialReport entity, Guid? chosen, Actor actor, bool isNew, Dictionary<string, string[]> errors, CancellationToken ct)
    {
        if (actor.SocialWorker is { } own)
        {
            return isNew ? own.Id : entity.SocialWorkerId;
        }

        if (chosen is not { } workerId)
        {
            if (!actor.IsAdministrator)
            {
                errors["socialWorkerId"] = ["Elija la trabajadora social tratante."];
            }

            return null;
        }

        // Se acepta la que ya tenía el informe aunque luego se haya inactivado.
        var valid = workerId == entity.SocialWorkerId
                    || await socialWorkers.Query().AnyAsync(w => w.Id == workerId && w.StatusId == StatusIds.Active, ct);
        if (!valid)
        {
            errors["socialWorkerId"] = ["La trabajadora social seleccionada no existe o está inactiva."];
        }

        return workerId;
    }

    /// <summary>
    /// Valida una lista con opción "Otro"; los errores van a "{field}Id" o "{field}Other".
    /// Si se escribió algo en "Otro", manda el texto (se agrega a la tabla maestra al guardar).
    /// </summary>
    private async Task<Choice> CheckChoiceAsync(
        string key, Guid? id, string? other, Guid? current, string field, Dictionary<string, string[]> errors,
        CancellationToken ct, int maxLength = SocialReportLimits.OtherValue)
    {
        if (Clean(other) is { } text)
        {
            if (text.Length > maxLength)
            {
                errors[$"{field}Other"] = [$"Máximo {maxLength} caracteres."];
            }

            return new Choice(null, text);
        }

        await CheckCatalogAsync(key, id, current, $"{field}Id", errors, ct);
        return new Choice(id, null);
    }

    /// <summary>
    /// Valida los familiares o conocidos. Los que llegan vacíos se ignoran; los errores llevan el
    /// índice tal como llegó (p. ej. "contacts[1].kinshipOther" o "contacts[0].phones[2].number").
    /// </summary>
    private async Task<List<ContactDraft>> CheckContactsAsync(
        SocialReport entity, IReadOnlyList<SocialReportContactInput> input, Dictionary<string, string[]> errors, CancellationToken ct)
    {
        var current = entity.Contacts.Where(c => !c.IsDeleted).ToList();
        var currentPhones = CurrentPhones(entity, ReportPhoneKind.Contact);
        var drafts = new List<ContactDraft>();

        for (var i = 0; i < input.Count; i++)
        {
            var row = input[i];
            var field = $"contacts[{i}]";
            var fullName = TextCase.Name(Clean(row.FullName));
            var knownKinship = current.Any(c => c.KinshipId == row.KinshipId) ? row.KinshipId : null;
            var kinship = await CheckChoiceAsync(
                "kinships", row.KinshipId, row.KinshipOther, knownKinship, $"{field}.kinship", errors, ct, SocialReportLimits.OtherKinship);
            var contactPhones = await CheckPhonesAsync(
                currentPhones, row.Phones, $"{field}.phones", SocialReportLimits.ContactPhones, errors, ct);

            if (fullName is null && !kinship.IsSet && contactPhones.Count == 0)
            {
                continue; // familiar vacío
            }

            drafts.Add(new ContactDraft(fullName, kinship, contactPhones));
        }

        if (drafts.Count > SocialReportLimits.Contacts)
        {
            errors["contacts"] = [$"Máximo {SocialReportLimits.Contacts} familiares o conocidos."];
        }

        return drafts;
    }

    /// <summary>
    /// Valida un grupo de teléfonos. Las filas vacías se ignoran; los errores llevan el índice de
    /// la fila tal como llegó (p. ej. "workPhones[1].number"). <paramref name="current"/>: los que ya
    /// tenía el informe (se acepta su código de área aunque luego se haya inactivado).
    /// </summary>
    private async Task<List<PhoneDraft>> CheckPhonesAsync(
        IReadOnlyList<SocialReportPhone> current, IReadOnlyList<SocialReportPhoneInput> input, string field, int max,
        Dictionary<string, string[]> errors, CancellationToken ct)
    {
        var drafts = new List<PhoneDraft>();

        for (var i = 0; i < input.Count; i++)
        {
            var row = input[i];
            var prefix = $"{field}[{i}].";
            var digits = DigitsRegex().Replace(row.Number ?? string.Empty, "");
            var areaOther = Clean(row.AreaCodeOther);

            if (row.AreaCodeId is null && areaOther is null && digits.Length == 0)
            {
                continue; // fila vacía
            }

            if (areaOther is not null)
            {
                if (!AreaCodeRegex().IsMatch(areaOther))
                {
                    errors[prefix + "areaCodeOther"] = ["El código de área tiene 4 dígitos y empieza por 0 (p. ej. 0261)."];
                }
            }
            else if (row.AreaCodeId is null)
            {
                errors[prefix + "areaCodeId"] = ["Seleccione el código de área."];
            }
            else
            {
                var known = current.Any(p => p.AreaCodeId == row.AreaCodeId) ? row.AreaCodeId : null;
                await CheckCatalogAsync("area-codes", row.AreaCodeId, known, prefix + "areaCodeId", errors, ct);
            }

            if (digits.Length != SocialReportLimits.PhoneNumber)
            {
                errors[prefix + "number"] = [$"El número debe tener {SocialReportLimits.PhoneNumber} dígitos."];
            }

            drafts.Add(new PhoneDraft(new Choice(areaOther is null ? row.AreaCodeId : null, areaOther), digits));
        }

        if (drafts.Count > max)
        {
            errors[field] = [$"Máximo {max} teléfonos."];
        }

        return drafts;
    }

    /// <summary>Id del valor elegido; si se escribió en "Otro", lo busca o lo agrega a la tabla maestra.</summary>
    private async Task<Guid?> ResolveAsync(string key, Choice choice, CancellationToken ct)
    {
        if (choice.Other is not { } text)
        {
            return choice.Id;
        }

        // Un código de área nuevo se guarda con el código también como nombre ("0261").
        return await catalogs.Get(key).FindOrCreateAsync(text, key == "area-codes" ? text : null, ct);
    }

    /// <summary>Códigos de área ya resueltos (los "Otro código" se agregan a la tabla maestra).</summary>
    private async Task<List<PhoneRow>> ResolvePhonesAsync(IEnumerable<PhoneDraft> drafts, CancellationToken ct)
    {
        var rows = new List<PhoneRow>();
        foreach (var draft in drafts)
        {
            rows.Add(new PhoneRow((await ResolveAsync("area-codes", draft.AreaCode, ct))!.Value, draft.Number));
        }

        return rows;
    }

    /// <summary>Teléfonos vigentes de un grupo, en orden.</summary>
    private static List<SocialReportPhone> CurrentPhones(SocialReport entity, ReportPhoneKind kind)
        => [.. entity.Phones.Where(p => p.Kind == kind && !p.IsDeleted).OrderBy(p => p.SortOrder)];

    /// <summary>
    /// Deja los teléfonos de un grupo como en el formulario: actualiza en orden las filas que ya
    /// había (<paramref name="existing"/>), agrega las nuevas y quita (borrado lógico) las que sobran.
    /// Los de un familiar quedan ligados a él y llevan su parentesco.
    /// </summary>
    private void SyncPhones(
        SocialReport entity, ReportPhoneKind kind, IReadOnlyList<SocialReportPhone> existing, IReadOnlyList<PhoneRow> rows,
        SocialReportContact? contact = null)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var phone = i < existing.Count ? existing[i] : null;
            if (phone is null)
            {
                phone = new SocialReportPhone { Kind = kind, Contact = contact };
                entity.Phones.Add(phone);
            }

            phone.AreaCodeId = rows[i].AreaCodeId;
            phone.Number = rows[i].Number;
            phone.KinshipId = contact?.KinshipId;
            phone.SortOrder = i + 1;
        }

        foreach (var extra in existing.Skip(rows.Count))
        {
            phones.Remove(extra);
        }
    }

    /// <summary>
    /// Deja los familiares como en el formulario, igual que los teléfonos: actualiza en orden los que
    /// ya había, agrega los nuevos y quita (borrado lógico) los que sobran, con sus teléfonos.
    /// </summary>
    private void SyncContacts(SocialReport entity, IReadOnlyList<ContactRow> rows)
    {
        var existing = entity.Contacts.Where(c => !c.IsDeleted).OrderBy(c => c.SortOrder).ToList();
        var contactPhones = CurrentPhones(entity, ReportPhoneKind.Contact);

        for (var i = 0; i < rows.Count; i++)
        {
            var contact = i < existing.Count ? existing[i] : null;
            List<SocialReportPhone> current = [];
            if (contact is null)
            {
                contact = new SocialReportContact();
                entity.Contacts.Add(contact);
            }
            else
            {
                current = [.. contactPhones.Where(p => p.ContactId == contact.Id)];
            }

            contact.FullName = rows[i].FullName;
            contact.KinshipId = rows[i].KinshipId;
            contact.SortOrder = i + 1;
            SyncPhones(entity, ReportPhoneKind.Contact, current, rows[i].Phones, contact);
        }

        foreach (var extra in existing.Skip(rows.Count))
        {
            foreach (var phone in contactPhones.Where(p => p.ContactId == extra.Id))
            {
                phones.Remove(phone);
            }

            contacts.Remove(extra);
        }
    }

    /// <summary>
    /// El registro elegido debe existir y estar activo (se acepta el valor que ya tenía el informe,
    /// aunque luego se haya inactivado). Si se indica <paramref name="parentId"/>, debe ser su padre.
    /// </summary>
    private async Task CheckCatalogAsync(
        string key, Guid? id, Guid? current, string field, Dictionary<string, string[]> errors, CancellationToken ct,
        Guid? parentId = null, string? parentError = null)
    {
        if (id is not { } value)
        {
            return;
        }

        var item = await catalogs.Get(key).GetByIdAsync(value, ct);
        if (item is null)
        {
            // Un valor que el informe ya tenía se conserva aunque luego se haya eliminado del catálogo.
            if (value != current)
            {
                errors[field] = ["El valor seleccionado no es válido."];
            }
        }
        else if (item.StatusId != StatusIds.Active && value != current)
        {
            errors[field] = ["El valor seleccionado no es válido."];
        }
        else if (parentError is not null && item.ParentId != parentId)
        {
            errors[field] = [parentError];
        }
    }

    private static string? NormalizeOptional(
        string? value, Func<string, string?> normalize, string field, string error, Dictionary<string, string[]> errors)
    {
        if (Clean(value) is not { } text)
        {
            return null;
        }

        var normalized = normalize(text);
        if (normalized is null)
        {
            errors[field] = [error];
        }

        return normalized;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Textos largos: conserva los saltos de línea, sin espacios sobrantes al final de cada línea.</summary>
    private static string? CleanText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var lines = value.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd());
        return string.Join('\n', lines).Trim();
    }

    /// <summary>Opciones marcables de un catálogo; si el valor del informe ya no está activo, se agrega.</summary>
    private static IReadOnlyList<PrintOption> Options(
        IReadOnlyList<LookupItemDto> items, Guid? selectedId, string? selectedLabel, Func<LookupItemDto, string> label)
    {
        var options = items.Select(i => new PrintOption(label(i), i.Id == selectedId)).ToList();
        if (selectedId is not null && items.All(i => i.Id != selectedId) && selectedLabel is not null)
        {
            options.Add(new PrintOption(selectedLabel, true));
        }

        return options;
    }

    private static string? Join(string separator, params string?[] values)
    {
        var parts = values.Where(v => !string.IsNullOrWhiteSpace(v)).ToArray();
        return parts.Length == 0 ? null : string.Join(separator, parts);
    }

    private static string FormatDate(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>"Entrevista-HC12345-Perez-Gonzalez.pdf": sin acentos ni caracteres especiales.</summary>
    private static string FileName(SocialReport r)
        => $"Entrevista-HC{Slug(r.MedicalRecordNumber)}-{Slug(r.LastNames)}.pdf";

    private static string Slug(string value)
    {
        var builder = new StringBuilder();
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if ((char.IsWhiteSpace(c) || c is '-' or '_' or '/') && builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        return builder.ToString().Trim('-');
    }

    private static NotFoundException NotFound() => new("El informe solicitado no existe.");

    [GeneratedRegex(@"\D")]
    private static partial Regex DigitsRegex();

    [GeneratedRegex(@"^0\d{3}$")]
    private static partial Regex AreaCodeRegex();
}
