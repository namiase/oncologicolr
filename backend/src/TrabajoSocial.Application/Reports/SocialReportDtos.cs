using System.ComponentModel.DataAnnotations;
using TrabajoSocial.Application.Common.Models;
using L = TrabajoSocial.Domain.Entities.Reports.SocialReportLimits;

namespace TrabajoSocial.Application.Reports;

/// <summary>
/// Filtros de "Informes registrados": búsqueda y paginación, más un rango de fecha de ingreso
/// (ambos extremos incluidos) y uno de fecha de creación. Vacío = todos los informes.
/// </summary>
public sealed class SocialReportListQuery : PagedQuery
{
    public DateOnly? AdmissionFrom { get; set; }
    public DateOnly? AdmissionTo { get; set; }

    /// <summary>
    /// Creados desde este instante (incluido) y antes de <see cref="CreatedTo"/> (no incluido). El
    /// navegador manda el inicio de cada día en su hora local, así la fecha es la de Venezuela.
    /// </summary>
    public DateTimeOffset? CreatedFrom { get; set; }
    public DateTimeOffset? CreatedTo { get; set; }
}

/// <summary>Informe completo, para editarlo.</summary>
public sealed record SocialReportDto
{
    public Guid Id { get; init; }

    public string MedicalRecordNumber { get; init; } = string.Empty;
    public DateOnly AdmissionDate { get; init; }
    public Guid? ReligionId { get; init; }

    public string LastNames { get; init; } = string.Empty;
    public string FirstNames { get; init; } = string.Empty;
    public string? IdentityCard { get; init; }
    public string? PassportNumber { get; init; }
    public string? BirthPlace { get; init; }
    public Guid? BirthCountryId { get; init; }
    public Guid? BirthStateId { get; init; }
    public DateOnly? BirthDate { get; init; }
    public Guid? GenderId { get; init; }
    public Guid? MaritalStatusId { get; init; }
    public Guid? EducationLevelId { get; init; }
    public Guid? ProfessionId { get; init; }
    public Guid? OccupationId { get; init; }
    public string? HomeAddress { get; init; }
    public string? Locality { get; init; }
    public IReadOnlyList<SocialReportPhoneDto> Phones { get; init; } = [];

    public bool? HasIvss { get; init; }
    public string? OtherSocialSecurity { get; init; }

    public string? Workplace { get; init; }
    public string? WorkAddress { get; init; }
    public IReadOnlyList<SocialReportPhoneDto> WorkPhones { get; init; } = [];
    public string? WorkSchedule { get; init; }

    public string? ContactAddress { get; init; }
    public IReadOnlyList<SocialReportContactDto> Contacts { get; init; } = [];

    public string? SocioeconomicArea { get; init; }
    public string? PhysicalEnvironmentArea { get; init; }
    public string? PsychosocialArea { get; init; }
    public string? MedicalSocialArea { get; init; }
    public string? ReferralServices { get; init; }
    public string? Observations { get; init; }

    /// <summary>"P" (pobreza), "PE" (pobreza extrema) o "NA" (no aplica); null en informes anteriores.</summary>
    public string? ConditionType { get; init; }

    public Guid? SocialWorkerId { get; init; }
    public string? SocialWorkerName { get; init; }

    public DateTime CreatedAt { get; init; }
    public string CreatedBy { get; init; } = string.Empty;
    public DateTime? UpdatedAt { get; init; }
    public string? UpdatedBy { get; init; }
}

/// <summary>Fila del listado de informes.</summary>
/// <summary>
/// Una vez que se guardó el informe: cuándo (UTC), quién y qué campos cambió. Action: "created" o
/// "updated". ChangedFields: vacío si se guardó sin cambios; null en guardados anteriores al historial.
/// </summary>
public sealed record SocialReportChangeDto(
    Guid Id,
    DateTime At,
    string Action,
    string Username,
    string UserFullName,
    IReadOnlyList<string>? ChangedFields);

public sealed record SocialReportListItemDto(
    Guid Id,
    string MedicalRecordNumber,
    string PatientName,
    string? IdentityCard,
    DateOnly AdmissionDate,
    Guid? SocialWorkerId,
    string? SocialWorkerName,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

/// <summary>Teléfono guardado: código de área + número.</summary>
public sealed record SocialReportPhoneDto(Guid AreaCodeId, string AreaCode, string Number);

/// <summary>Familiar o conocido: apellidos y nombres, parentesco y sus teléfonos.</summary>
public sealed record SocialReportContactDto(
    string? FullName,
    Guid? KinshipId,
    string? Kinship,
    IReadOnlyList<SocialReportPhoneDto> Phones);

/// <summary>Datos de la trabajadora social que firma el informe.</summary>
public sealed record SocialWorkerSummaryDto(
    Guid Id,
    string FullName,
    string IdentityCard,
    string AntsRegistrationNumber,
    string SocialWorkersAssociation);

/// <summary>Contexto del formulario para el usuario actual.</summary>
/// <param name="SocialWorker">Trabajadora social vinculada al usuario (se asigna sola como tratante).</param>
/// <param name="CanChooseSocialWorker">Administrador: elige quién firma al descargar el PDF y ve todos los informes.</param>
public sealed record SocialReportContextDto(SocialWorkerSummaryDto? SocialWorker, bool CanChooseSocialWorker);

/// <summary>PDF generado, listo para descargar.</summary>
public sealed record SocialReportFile(byte[] Content, string FileName);

/// <summary>Datos para crear o editar un informe.</summary>
public sealed class SocialReportUpsertDto
{
    [Required(ErrorMessage = "El N° de historia clínica es obligatorio.")]
    [MaxLength(L.MedicalRecordNumber, ErrorMessage = "El N° de historia clínica admite máximo {1} caracteres.")]
    public string MedicalRecordNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "La fecha de ingreso es obligatoria.")]
    public DateOnly? AdmissionDate { get; set; }

    public Guid? ReligionId { get; set; }

    [MaxLength(L.OtherValue, ErrorMessage = "La religión admite máximo {1} caracteres.")]
    public string? ReligionOther { get; set; }

    [Required(ErrorMessage = "Los apellidos son obligatorios.")]
    [MaxLength(L.Names, ErrorMessage = "Los apellidos admiten máximo {1} caracteres.")]
    public string LastNames { get; set; } = string.Empty;

    [Required(ErrorMessage = "Los nombres son obligatorios.")]
    [MaxLength(L.Names, ErrorMessage = "Los nombres admiten máximo {1} caracteres.")]
    public string FirstNames { get; set; } = string.Empty;

    [MaxLength(L.IdentityCard, ErrorMessage = "La cédula admite máximo {1} caracteres.")]
    public string? IdentityCard { get; set; }

    [MaxLength(L.PassportNumber, ErrorMessage = "El N° de pasaporte admite máximo {1} caracteres.")]
    public string? PassportNumber { get; set; }

    [MaxLength(L.BirthPlace, ErrorMessage = "El lugar de nacimiento admite máximo {1} caracteres.")]
    public string? BirthPlace { get; set; }

    public Guid? BirthCountryId { get; set; }
    public Guid? BirthStateId { get; set; }
    public DateOnly? BirthDate { get; set; }
    public Guid? GenderId { get; set; }
    public Guid? MaritalStatusId { get; set; }

    [MaxLength(L.OtherValue, ErrorMessage = "El estado civil admite máximo {1} caracteres.")]
    public string? MaritalStatusOther { get; set; }

    public Guid? EducationLevelId { get; set; }

    [MaxLength(L.OtherValue, ErrorMessage = "El grado de instrucción admite máximo {1} caracteres.")]
    public string? EducationLevelOther { get; set; }

    public Guid? ProfessionId { get; set; }

    [MaxLength(L.OtherValue, ErrorMessage = "La profesión admite máximo {1} caracteres.")]
    public string? ProfessionOther { get; set; }

    public Guid? OccupationId { get; set; }

    [MaxLength(L.OtherValue, ErrorMessage = "El oficio admite máximo {1} caracteres.")]
    public string? OccupationOther { get; set; }

    [MaxLength(L.Address, ErrorMessage = "La dirección admite máximo {1} caracteres.")]
    public string? HomeAddress { get; set; }

    /// <summary>Localidad donde vive (ciudad o sector): va en la relación diaria de casos.</summary>
    [MaxLength(L.Locality, ErrorMessage = "La localidad admite máximo {1} caracteres.")]
    public string? Locality { get; set; }

    public List<SocialReportPhoneInput> Phones { get; set; } = [];

    public bool? HasIvss { get; set; }

    [MaxLength(L.SocialSecurity, ErrorMessage = "Otros admite máximo {1} caracteres.")]
    public string? OtherSocialSecurity { get; set; }

    [MaxLength(L.FullLine, ErrorMessage = "El lugar de trabajo admite máximo {1} caracteres.")]
    public string? Workplace { get; set; }

    [MaxLength(L.Address, ErrorMessage = "La dirección del trabajo admite máximo {1} caracteres.")]
    public string? WorkAddress { get; set; }

    public List<SocialReportPhoneInput> WorkPhones { get; set; } = [];

    [MaxLength(L.WorkSchedule, ErrorMessage = "El horario admite máximo {1} caracteres.")]
    public string? WorkSchedule { get; set; }

    [MaxLength(L.Address, ErrorMessage = "La dirección admite máximo {1} caracteres.")]
    public string? ContactAddress { get; set; }

    /// <summary>Familiares o conocidos (hasta <see cref="L.Contacts"/>); los que llegan vacíos se ignoran.</summary>
    public List<SocialReportContactInput> Contacts { get; set; } = [];

    [MaxLength(L.SocioeconomicArea, ErrorMessage = "El área socioeconómica admite máximo {1} caracteres.")]
    public string? SocioeconomicArea { get; set; }

    [MaxLength(L.PhysicalEnvironmentArea, ErrorMessage = "El área físico ambiental admite máximo {1} caracteres.")]
    public string? PhysicalEnvironmentArea { get; set; }

    [MaxLength(L.PsychosocialArea, ErrorMessage = "El área psicosocial admite máximo {1} caracteres.")]
    public string? PsychosocialArea { get; set; }

    [MaxLength(L.MedicalSocialArea, ErrorMessage = "El área médico social admite máximo {1} caracteres.")]
    public string? MedicalSocialArea { get; set; }

    [MaxLength(L.ReferralServices, ErrorMessage = "Servicios a que refieren admite máximo {1} caracteres.")]
    public string? ReferralServices { get; set; }

    [MaxLength(L.Observations, ErrorMessage = "Las observaciones admiten máximo {1} caracteres.")]
    public string? Observations { get; set; }

    /// <summary>Tipo de condición: "P" (pobreza), "PE" (pobreza extrema) o "NA" (no aplica). Obligatorio.</summary>
    public string? ConditionType { get; set; }

    /// <summary>
    /// Trabajadora social tratante, para el usuario que no tiene una vinculada (si la tiene, el informe
    /// es de ella y este valor se ignora). Obligatoria salvo para un administrador.
    /// </summary>
    public Guid? SocialWorkerId { get; set; }
}

/// <summary>
/// Teléfono a guardar. El código de área es uno de la tabla maestra (<see cref="AreaCodeId"/>)
/// o uno nuevo escrito en "Otro" (<see cref="AreaCodeOther"/>, p. ej. 0261), que se agrega a ella.
/// </summary>
public sealed class SocialReportPhoneInput
{
    public Guid? AreaCodeId { get; set; }

    [MaxLength(4, ErrorMessage = "El código de área tiene 4 dígitos.")]
    public string? AreaCodeOther { get; set; }

    [MaxLength(20, ErrorMessage = "El número admite máximo {1} caracteres.")]
    public string? Number { get; set; }
}

/// <summary>
/// Familiar o conocido a guardar. El parentesco es uno de la tabla maestra (<see cref="KinshipId"/>)
/// o uno nuevo escrito en "Otros" (<see cref="KinshipOther"/>), que se agrega a ella.
/// </summary>
public sealed class SocialReportContactInput
{
    [MaxLength(L.FullLine, ErrorMessage = "El nombre admite máximo {1} caracteres.")]
    public string? FullName { get; set; }

    public Guid? KinshipId { get; set; }

    [MaxLength(L.OtherKinship, ErrorMessage = "El parentesco admite máximo {1} caracteres.")]
    public string? KinshipOther { get; set; }

    public List<SocialReportPhoneInput> Phones { get; set; } = [];
}
