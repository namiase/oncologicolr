using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrabajoSocial.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SocialReportChanges",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SocialReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<int>(type: "int", nullable: false),
                    UserFullName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ChangedFields = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SocialReportChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SocialReportChanges_SocialReports_SocialReportId",
                        column: x => x.SocialReportId,
                        principalSchema: "dbo",
                        principalTable: "SocialReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SocialReportChanges_SocialReportId_CreatedAt",
                schema: "dbo",
                table: "SocialReportChanges",
                columns: new[] { "SocialReportId", "CreatedAt" });

            // Informes existentes: el historial empieza con lo que ya se sabe (quién lo creó y la
            // última edición, sin el detalle de qué cambió). Solo agrega filas; no modifica nada.
            migrationBuilder.Sql("""
                INSERT INTO dbo.SocialReportChanges (Id, SocialReportId, Action, UserFullName, ChangedFields, CreatedAt, CreatedBy, IsDeleted)
                SELECT NEWID(), r.Id, 1, LEFT(COALESCE(u.FullName, r.CreatedBy), 150), NULL, r.CreatedAt, r.CreatedBy, 0
                FROM dbo.SocialReports r
                LEFT JOIN security.Users u ON u.Username = r.CreatedBy;

                INSERT INTO dbo.SocialReportChanges (Id, SocialReportId, Action, UserFullName, ChangedFields, CreatedAt, CreatedBy, IsDeleted)
                SELECT NEWID(), r.Id, 2, LEFT(COALESCE(u.FullName, r.UpdatedBy), 150), NULL, r.UpdatedAt, r.UpdatedBy, 0
                FROM dbo.SocialReports r
                LEFT JOIN security.Users u ON u.Username = r.UpdatedBy
                WHERE r.UpdatedAt IS NOT NULL AND r.UpdatedBy IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SocialReportChanges",
                schema: "dbo");
        }
    }
}
