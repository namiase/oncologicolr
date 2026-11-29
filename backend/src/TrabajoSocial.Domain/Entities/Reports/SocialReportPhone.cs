using TrabajoSocial.Domain.Common;
using TrabajoSocial.Domain.Entities.Catalogs;

namespace TrabajoSocial.Domain.Entities.Reports;

/// <summary>A quién pertenece un teléfono del informe.</summary>
public enum ReportPhoneKind
{
    /// <summary>Teléfonos del paciente.</summary>
    Patient = 1,

    /// <summary>Teléfonos del lugar de trabajo.</summary>
    Work = 2,

    /// <summary>Teléfonos de un familiar o conocido (<see cref="SocialReportPhone.Contact"/>).</summary>
    Contact = 3
}

/// <summary>Teléfono del informe: código de área (tabla maestra) + número de 7 dígitos.</summary>
public class SocialReportPhone : BaseEntity
{
    public Guid SocialReportId { get; set; }
    public SocialReport SocialReport { get; set; } = null!;

    public ReportPhoneKind Kind { get; set; }

    public Guid AreaCodeId { get; set; }
    public AreaCode AreaCode { get; set; } = null!;

    /// <summary>Número sin el código de área (7 dígitos).</summary>
    public string Number { get; set; } = string.Empty;

    /// <summary>Familiar o conocido al que pertenece (solo en los teléfonos de familiares).</summary>
    public Guid? ContactId { get; set; }
    public SocialReportContact? Contact { get; set; }

    /// <summary>
    /// En los teléfonos de familiares, copia del parentesco de su familiar (<see cref="SocialReportContact.KinshipId"/>,
    /// que es el que se usa). En la versión anterior el parentesco iba por teléfono; se mantiene igual al del familiar.
    /// </summary>
    public Guid? KinshipId { get; set; }
    public Kinship? Kinship { get; set; }

    /// <summary>Orden dentro de su grupo (como se escribieron).</summary>
    public int SortOrder { get; set; }
}
