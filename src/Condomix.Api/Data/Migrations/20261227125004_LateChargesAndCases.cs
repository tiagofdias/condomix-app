using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Condomix.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LateChargesAndCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ReversesChargeId",
                table: "Charges",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LegalCases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BuildingId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Number = table.Column<string>(type: "text", nullable: true),
                    Court = table.Column<string>(type: "text", nullable: true),
                    StartedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ClosedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Confidential = table.Column<bool>(type: "boolean", nullable: false),
                    InformedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalCases", x => x.Id);
                    table.UniqueConstraint("AK_LegalCases_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_LegalCases_Buildings_CompanyId_BuildingId",
                        columns: x => new { x.CompanyId, x.BuildingId },
                        principalTable: "Buildings",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LegalCases_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LegalCases_People_CompanyId_PersonId",
                        columns: x => new { x.CompanyId, x.PersonId },
                        principalTable: "People",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LegalCases_Units_CompanyId_UnitId",
                        columns: x => new { x.CompanyId, x.UnitId },
                        principalTable: "Units",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CaseEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalCaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaseEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CaseEvents_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CaseEvents_LegalCases_CompanyId_LegalCaseId",
                        columns: x => new { x.CompanyId, x.LegalCaseId },
                        principalTable: "LegalCases",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Charges_CompanyId_ReversesChargeId",
                table: "Charges",
                columns: new[] { "CompanyId", "ReversesChargeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Charges_ReversesChargeId",
                table: "Charges",
                column: "ReversesChargeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CaseEvents_CompanyId_LegalCaseId",
                table: "CaseEvents",
                columns: new[] { "CompanyId", "LegalCaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_LegalCases_CompanyId_BuildingId",
                table: "LegalCases",
                columns: new[] { "CompanyId", "BuildingId" });

            migrationBuilder.CreateIndex(
                name: "IX_LegalCases_CompanyId_PersonId",
                table: "LegalCases",
                columns: new[] { "CompanyId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_LegalCases_CompanyId_UnitId",
                table: "LegalCases",
                columns: new[] { "CompanyId", "UnitId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Charges_Charges_CompanyId_ReversesChargeId",
                table: "Charges",
                columns: new[] { "CompanyId", "ReversesChargeId" },
                principalTable: "Charges",
                principalColumns: new[] { "CompanyId", "Id" },
                onDelete: ReferentialAction.Restrict);

            foreach (var (table, rights) in new[] { ("LegalCases", "SELECT, INSERT, UPDATE"), ("CaseEvents", "SELECT, INSERT") })
                migrationBuilder.Sql($"""
                    GRANT {rights} ON "{table}" TO condomix_app;
                    ALTER TABLE "{table}" ENABLE ROW LEVEL SECURITY;
                    ALTER TABLE "{table}" FORCE ROW LEVEL SECURITY;
                    CREATE POLICY company ON "{table}"
                        USING ("CompanyId" = NULLIF(current_setting('app.company_id', true), '')::uuid)
                        WITH CHECK ("CompanyId" = NULLIF(current_setting('app.company_id', true), '')::uuid);
                    """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Charges_Charges_CompanyId_ReversesChargeId",
                table: "Charges");

            migrationBuilder.DropTable(
                name: "CaseEvents");

            migrationBuilder.DropTable(
                name: "LegalCases");

            migrationBuilder.DropIndex(
                name: "IX_Charges_CompanyId_ReversesChargeId",
                table: "Charges");

            migrationBuilder.DropIndex(
                name: "IX_Charges_ReversesChargeId",
                table: "Charges");

            migrationBuilder.DropColumn(
                name: "ReversesChargeId",
                table: "Charges");
        }
    }
}
