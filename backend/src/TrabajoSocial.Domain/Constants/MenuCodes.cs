namespace TrabajoSocial.Domain.Constants;

/// <summary>Códigos estables de las opciones de menú, usados por los permisos.</summary>
public static class MenuCodes
{
    public const string Home = "HOME";

    /// <summary>Grupo "Entrevista preliminar" (sin ruta): agrupa Consultar y Crear.</summary>
    public const string PreliminaryInterview = "PRELIMINARY_INTERVIEW";

    /// <summary>"Consultar": informes registrados, su detalle y su PDF.</summary>
    public const string ConsultReports = "CONSULT_REPORTS";

    /// <summary>"Crear": nueva entrevista preliminar; también rige editarla.</summary>
    public const string CreateReport = "CREATE_REPORT";
    public const string Configuration = "CONFIGURATION";
    public const string MasterTables = "MASTER_TABLES";
    public const string SocialWorkers = "SOCIAL_WORKERS";
    public const string Users = "USERS";
    public const string CompanySettings = "COMPANY_SETTINGS";

    /// <summary>Grupo "Reportes" (sin ruta): agrupa los reportes.</summary>
    public const string ReportsGroup = "REPORTS_GROUP";

    /// <summary>
    /// "Relación por vulnerabilidad": admisiones por género, edad y tipo de condición (conserva el código
    /// del antiguo menú "Reportes").
    /// </summary>
    public const string Reports = "REPORTS";

    /// <summary>"Relación diaria Admisión" (la hoja "Relación diaria de casos atendidos en servicio de admisión").</summary>
    public const string DailyCases = "DAILY_CASES";
}
