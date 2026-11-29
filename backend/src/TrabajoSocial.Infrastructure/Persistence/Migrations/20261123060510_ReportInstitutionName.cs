using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrabajoSocial.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportInstitutionName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReportInstitutionName",
                schema: "dbo",
                table: "CompanySettings",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            // La configuración que ya existe toma el nombre del instituto para el encabezado de los informes.
            migrationBuilder.Sql(
                "UPDATE [dbo].[CompanySettings] SET [ReportInstitutionName] = N'Instituto de Oncología Dr. Luis Razetti' " +
                "WHERE [ReportInstitutionName] IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReportInstitutionName",
                schema: "dbo",
                table: "CompanySettings");
        }
    }
}
