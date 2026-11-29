using TrabajoSocial.Domain.Common;
using TrabajoSocial.Domain.Entities.Catalogs;
using TrabajoSocial.Domain.Entities.SocialWorkers;

namespace TrabajoSocial.Domain.Entities.Reports;

/// <summary>
/// Informe social: la "Entrevista preliminar" del paciente oncológico. Reproduce el
/// formulario en papel (2 hojas): la identificación del paciente y la evaluación social.
/// </summary>
/// <remarks>
/// Municipio, raza, IPASME, póliza, referido por, paciente de pediatría (con su representante) y
/// diagnóstico clínico salieron del formulario. Sus columnas se conservan en la tabla, con los datos
/// que ya tenían, como propiedades "sombra" sin uso (ver SocialReportConfiguration).
/// </remarks>
public class SocialReport : BaseEntity
{
    // ---- Encabezado ----

    /// <summary>N° de historia clínica.</summary>
    public string MedicalRecordNumber { get; set; } = string.Empty;

    /// <summary>Fecha de ingreso.</summary>
    public DateOnly AdmissionDate { get; set; }

    public Guid? ReligionId { get; set; }
    public Religion? Religion { get; set; }

    // ---- Identificación del paciente ----

    public string LastNames { get; set; } = string.Empty;
    public string FirstNames { get; set; } = string.Empty;

    /// <summary>Cédula, formato V-12345678 / E-12345678.</summary>
    public string? IdentityCard { get; set; }
    public string? PassportNumber { get; set; }

    /// <summary>Lugar de nacimiento (ciudad, localidad).</summary>
    public string? BirthPlace { get; set; }
    public Guid? BirthCountryId { get; set; }
    public Country? BirthCountry { get; set; }
    public Guid? BirthStateId { get; set; }
    public State? BirthState { get; set; }

    /// <summary>Fecha de nacimiento. La edad se calcula contra la fecha de ingreso.</summary>
    public DateOnly? BirthDate { get; set; }

    public Guid? GenderId { get; set; }
    public Gender? Gender { get; set; }
    public Guid? MaritalStatusId { get; set; }
    public MaritalStatus? MaritalStatus { get; set; }
    public Guid? EducationLevelId { get; set; }
    public EducationLevel? EducationLevel { get; set; }

    /// <summary>Profesión u oficio: se llena uno de los dos.</summary>
    public Guid? ProfessionId { get; set; }
    public Profession? Profession { get; set; }
    public Guid? OccupationId { get; set; }
    public Occupation? Occupation { get; set; }

    /// <summary>Dirección de habitación.</summary>
    public string? HomeAddress { get; set; }

    /// <summary>
    /// Localidad donde vive (ciudad o sector). No está en la entrevista en papel ni se imprime en
    /// ella: es la columna "Localidad" de la relación diaria de casos atendidos.
    /// </summary>
    public string? Locality { get; set; }

    /// <summary>
    /// Teléfonos del paciente, del trabajo y de familiares (código de área + número).
    /// Reemplazan a las columnas Phone1, Phone2, WorkPhone, ContactPhone y ContactKinshipId,
    /// que se conservan en la tabla sin uso (ver SocialReportConfiguration).
    /// </summary>
    public ICollection<SocialReportPhone> Phones { get; set; } = [];

    // ---- Seguridad social ----

    public bool? HasIvss { get; set; }
    public string? OtherSocialSecurity { get; set; }

    // ---- Trabajo ----

    public string? Workplace { get; set; }
    public string? WorkAddress { get; set; }
    public string? WorkSchedule { get; set; }

    // ---- Familiares o conocidos en el Distrito Capital o en su localidad ----

    public string? ContactAddress { get; set; }

    /// <summary>
    /// Familiares o conocidos, cada uno con su parentesco y sus teléfonos. Reemplazan a la columna
    /// ContactFullName (un solo familiar), que se conserva sin uso (ver SocialReportConfiguration).
    /// </summary>
    public ICollection<SocialReportContact> Contacts { get; set; } = [];

    // ---- Evaluación social (hoja 2) ----

    public string? SocioeconomicArea { get; set; }
    public string? PhysicalEnvironmentArea { get; set; }
    public string? PsychosocialArea { get; set; }
    public string? MedicalSocialArea { get; set; }
    public string? ReferralServices { get; set; }
    public string? Observations { get; set; }

    /// <summary>
    /// Tipo de condición (P, PE, NA). No está en el formulario en papel: se usa en el reporte de
    /// admisiones por género y edad. Obligatorio al guardar; los informes anteriores pueden no tenerlo.
    /// </summary>
    public ConditionType? ConditionType { get; set; }

    // ---- Trabajador(a) social tratante ----

    /// <summary>
    /// La vinculada al usuario que creó el informe. Puede faltar si lo creó un administrador sin
    /// trabajadora vinculada: al descargar el PDF, el administrador elige quién firma.
    /// </summary>
    public Guid? SocialWorkerId { get; set; }
    public SocialWorker? SocialWorker { get; set; }
}
