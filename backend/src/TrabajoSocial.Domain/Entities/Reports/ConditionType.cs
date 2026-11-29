namespace TrabajoSocial.Domain.Entities.Reports;

/// <summary>
/// Tipo de condición socioeconómica del paciente. Son las columnas P, PE y NA del reporte de
/// admisiones por género y edad.
/// </summary>
public enum ConditionType
{
    /// <summary>P: pobreza.</summary>
    Poverty = 1,

    /// <summary>PE: pobreza extrema.</summary>
    ExtremePoverty = 2,

    /// <summary>NA: no aplica.</summary>
    NotApplicable = 3
}

/// <summary>Códigos con los que viaja el tipo de condición en la API y se imprime en los reportes.</summary>
public static class ConditionTypes
{
    public const string PovertyCode = "P";
    public const string ExtremePovertyCode = "PE";
    public const string NotApplicableCode = "NA";

    public static string Code(ConditionType type) => type switch
    {
        ConditionType.Poverty => PovertyCode,
        ConditionType.ExtremePoverty => ExtremePovertyCode,
        _ => NotApplicableCode
    };

    public static string? Code(ConditionType? type) => type is { } value ? Code(value) : null;

    /// <summary>"P", "PE" o "NA" (sin importar mayúsculas); null si no es ninguno.</summary>
    public static ConditionType? FromCode(string? code) => code?.Trim().ToUpperInvariant() switch
    {
        PovertyCode => ConditionType.Poverty,
        ExtremePovertyCode => ConditionType.ExtremePoverty,
        NotApplicableCode => ConditionType.NotApplicable,
        _ => null
    };

    public static string Name(ConditionType type) => type switch
    {
        ConditionType.Poverty => "Pobreza",
        ConditionType.ExtremePoverty => "Pobreza extrema",
        _ => "No aplica"
    };
}
