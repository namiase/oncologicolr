using TrabajoSocial.Domain.Common;
using TrabajoSocial.Domain.Entities.Catalogs;

namespace TrabajoSocial.Domain.Entities.Reports;

/// <summary>
/// Familiar o conocido del paciente en el Distrito Capital o en su localidad: apellidos y nombres,
/// parentesco y sus teléfonos. Un informe tiene hasta <see cref="SocialReportLimits.Contacts"/>.
/// </summary>
public class SocialReportContact : BaseEntity
{
    public Guid SocialReportId { get; set; }
    public SocialReport SocialReport { get; set; } = null!;

    /// <summary>Apellidos y nombres.</summary>
    public string? FullName { get; set; }

    public Guid? KinshipId { get; set; }
    public Kinship? Kinship { get; set; }

    /// <summary>Sus teléfonos (<see cref="ReportPhoneKind.Contact"/>).</summary>
    public ICollection<SocialReportPhone> Phones { get; set; } = [];

    /// <summary>Orden en el formulario (familiar 1, 2, 3).</summary>
    public int SortOrder { get; set; }
}
