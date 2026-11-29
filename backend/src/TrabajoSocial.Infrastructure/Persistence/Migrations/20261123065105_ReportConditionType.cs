using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrabajoSocial.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportConditionType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ConditionType",
                schema: "dbo",
                table: "SocialReports",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SocialReports_AdmissionDate",
                schema: "dbo",
                table: "SocialReports",
                column: "AdmissionDate");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SocialReports_AdmissionDate",
                schema: "dbo",
                table: "SocialReports");

            migrationBuilder.DropColumn(
                name: "ConditionType",
                schema: "dbo",
                table: "SocialReports");
        }
    }
}
