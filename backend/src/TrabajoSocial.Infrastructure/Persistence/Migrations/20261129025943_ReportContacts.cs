using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrabajoSocial.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportContacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ContactId",
                schema: "dbo",
                table: "SocialReportPhones",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SocialReportContacts",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SocialReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    KinshipId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SocialReportContacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SocialReportContacts_Kinships_KinshipId",
                        column: x => x.KinshipId,
                        principalSchema: "catalog",
                        principalTable: "Kinships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SocialReportContacts_SocialReports_SocialReportId",
                        column: x => x.SocialReportId,
                        principalSchema: "dbo",
                        principalTable: "SocialReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SocialReportPhones_ContactId",
                schema: "dbo",
                table: "SocialReportPhones",
                column: "ContactId");

            migrationBuilder.CreateIndex(
                name: "IX_SocialReportContacts_KinshipId",
                schema: "dbo",
                table: "SocialReportContacts",
                column: "KinshipId");

            migrationBuilder.CreateIndex(
                name: "IX_SocialReportContacts_SocialReportId_SortOrder",
                schema: "dbo",
                table: "SocialReportContacts",
                columns: new[] { "SocialReportId", "SortOrder" });

            migrationBuilder.AddForeignKey(
                name: "FK_SocialReportPhones_SocialReportContacts_ContactId",
                schema: "dbo",
                table: "SocialReportPhones",
                column: "ContactId",
                principalSchema: "dbo",
                principalTable: "SocialReportContacts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Copia el familiar de la versión anterior (un nombre en SocialReports.ContactFullName y
            // el parentesco en cada teléfono) a la tabla nueva, sin borrar nada: la columna
            // ContactFullName y el parentesco de cada teléfono se conservan.
            // 1) Un familiar por cada parentesco distinto de los teléfonos de familiares, en el orden
            //    en que se escribieron; el primero lleva el nombre.
            migrationBuilder.Sql(@"
INSERT INTO dbo.SocialReportContacts (Id, SocialReportId, FullName, KinshipId, SortOrder, CreatedAt, CreatedBy, IsDeleted)
SELECT NEWID(), g.SocialReportId, CASE WHEN g.N = 1 THEN r.ContactFullName END, g.KinshipId, g.N, SYSUTCDATETIME(), r.CreatedBy, 0
FROM (
    SELECT p.SocialReportId, p.KinshipId,
           ROW_NUMBER() OVER (PARTITION BY p.SocialReportId ORDER BY MIN(p.SortOrder)) AS N
    FROM dbo.SocialReportPhones p
    WHERE p.Kind = 3 AND p.IsDeleted = 0
    GROUP BY p.SocialReportId, p.KinshipId
) AS g
JOIN dbo.SocialReports r ON r.Id = g.SocialReportId
WHERE r.IsDeleted = 0;");

            // 2) Informes con el nombre del familiar pero sin teléfonos de familiares.
            migrationBuilder.Sql(@"
INSERT INTO dbo.SocialReportContacts (Id, SocialReportId, FullName, KinshipId, SortOrder, CreatedAt, CreatedBy, IsDeleted)
SELECT NEWID(), r.Id, r.ContactFullName, NULL, 1, SYSUTCDATETIME(), r.CreatedBy, 0
FROM dbo.SocialReports r
WHERE r.IsDeleted = 0 AND r.ContactFullName IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM dbo.SocialReportContacts c WHERE c.SocialReportId = r.Id);");

            // 3) Cada teléfono de familiar queda ligado al familiar de su parentesco.
            migrationBuilder.Sql(@"
UPDATE p SET p.ContactId = c.Id
FROM dbo.SocialReportPhones p
JOIN dbo.SocialReportContacts c
  ON c.SocialReportId = p.SocialReportId
 AND (c.KinshipId = p.KinshipId OR (c.KinshipId IS NULL AND p.KinshipId IS NULL))
WHERE p.Kind = 3 AND p.IsDeleted = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SocialReportPhones_SocialReportContacts_ContactId",
                schema: "dbo",
                table: "SocialReportPhones");

            migrationBuilder.DropTable(
                name: "SocialReportContacts",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_SocialReportPhones_ContactId",
                schema: "dbo",
                table: "SocialReportPhones");

            migrationBuilder.DropColumn(
                name: "ContactId",
                schema: "dbo",
                table: "SocialReportPhones");
        }
    }
}
