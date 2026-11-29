using TrabajoSocial.Domain.Common;

namespace TrabajoSocial.Domain.Entities.Reports;

public enum ReportChangeAction
{
    Created = 1,
    Updated = 2
}

/// <summary>
/// Registro de cada vez que se guarda un informe: quién (CreatedBy y su nombre), cuándo
/// (CreatedAt, UTC) y qué campos cambió. No se edita ni se borra.
/// </summary>
public class SocialReportChange : BaseEntity
{
    public Guid SocialReportId { get; set; }
    public SocialReport SocialReport { get; set; } = null!;

    public ReportChangeAction Action { get; set; }

    /// <summary>Nombre del usuario al momento de guardar (el username queda en CreatedBy).</summary>
    public string UserFullName { get; set; } = string.Empty;

    /// <summary>Campos que cambiaron, separados por coma; vacío si se guardó sin cambios; null si no se sabe (registros anteriores).</summary>
    public string? ChangedFields { get; set; }
}

public static class SocialReportChangeLimits
{
    public const int UserFullName = 150;
    public const int ChangedFields = 1000;
}
