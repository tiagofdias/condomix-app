using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Condomix.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Assemblies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Assemblies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BuildingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Place = table.Column<string>(type: "text", nullable: false),
                    OnlineLink = table.Column<string>(type: "text", nullable: true),
                    SecondCall = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NoticeSentOn = table.Column<DateOnly>(type: "date", nullable: true),
                    HeldOnSecondCall = table.Column<bool>(type: "boolean", nullable: false),
                    Chair = table.Column<string>(type: "text", nullable: true),
                    ClosedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Assemblies", x => x.Id);
                    table.UniqueConstraint("AK_Assemblies_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_Assemblies_Buildings_CompanyId_BuildingId",
                        columns: x => new { x.CompanyId, x.BuildingId },
                        principalTable: "Buildings",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Assemblies_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AgendaItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssemblyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Majority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Notes = table.Column<string>(type: "text", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgendaItems", x => x.Id);
                    table.UniqueConstraint("AK_AgendaItems_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_AgendaItems_Assemblies_CompanyId_AssemblyId",
                        columns: x => new { x.CompanyId, x.AssemblyId },
                        principalTable: "Assemblies",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AgendaItems_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Attendances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssemblyId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    Permilage = table.Column<decimal>(type: "numeric(7,3)", precision: 7, scale: 3, nullable: false),
                    Presence = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Representative = table.Column<string>(type: "text", nullable: true),
                    InformedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attendances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Attendances_Assemblies_CompanyId_AssemblyId",
                        columns: x => new { x.CompanyId, x.AssemblyId },
                        principalTable: "Assemblies",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Attendances_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Attendances_People_CompanyId_PersonId",
                        columns: x => new { x.CompanyId, x.PersonId },
                        principalTable: "People",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Attendances_Units_CompanyId_UnitId",
                        columns: x => new { x.CompanyId, x.UnitId },
                        principalTable: "Units",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Votes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendaItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Choice = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Votes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Votes_AgendaItems_CompanyId_AgendaItemId",
                        columns: x => new { x.CompanyId, x.AgendaItemId },
                        principalTable: "AgendaItems",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Votes_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Votes_Units_CompanyId_UnitId",
                        columns: x => new { x.CompanyId, x.UnitId },
                        principalTable: "Units",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AgendaItems_CompanyId_AssemblyId",
                table: "AgendaItems",
                columns: new[] { "CompanyId", "AssemblyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Assemblies_CompanyId_BuildingId",
                table: "Assemblies",
                columns: new[] { "CompanyId", "BuildingId" });

            migrationBuilder.CreateIndex(
                name: "IX_Attendances_AssemblyId_UnitId",
                table: "Attendances",
                columns: new[] { "AssemblyId", "UnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Attendances_CompanyId_AssemblyId",
                table: "Attendances",
                columns: new[] { "CompanyId", "AssemblyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Attendances_CompanyId_PersonId",
                table: "Attendances",
                columns: new[] { "CompanyId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_Attendances_CompanyId_UnitId",
                table: "Attendances",
                columns: new[] { "CompanyId", "UnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_Votes_AgendaItemId_UnitId",
                table: "Votes",
                columns: new[] { "AgendaItemId", "UnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Votes_CompanyId_AgendaItemId",
                table: "Votes",
                columns: new[] { "CompanyId", "AgendaItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_Votes_CompanyId_UnitId",
                table: "Votes",
                columns: new[] { "CompanyId", "UnitId" });

            foreach (var table in new[] { "Assemblies", "AgendaItems", "Attendances", "Votes" })
                migrationBuilder.Sql($"""
                    GRANT SELECT, INSERT, UPDATE, DELETE ON "{table}" TO condomix_app;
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
            migrationBuilder.DropTable(
                name: "Attendances");

            migrationBuilder.DropTable(
                name: "Votes");

            migrationBuilder.DropTable(
                name: "AgendaItems");

            migrationBuilder.DropTable(
                name: "Assemblies");
        }
    }
}
