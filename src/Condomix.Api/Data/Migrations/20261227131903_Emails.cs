using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Condomix.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Emails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "EmailsOn",
                table: "Companies",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EmailsSent",
                table: "Companies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "NoticeDeliveries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssemblyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    SentOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ConfirmedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoticeDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NoticeDeliveries_Assemblies_CompanyId_AssemblyId",
                        columns: x => new { x.CompanyId, x.AssemblyId },
                        principalTable: "Assemblies",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NoticeDeliveries_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NoticeDeliveries_People_CompanyId_PersonId",
                        columns: x => new { x.CompanyId, x.PersonId },
                        principalTable: "People",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NoticeDeliveries_AssemblyId_PersonId",
                table: "NoticeDeliveries",
                columns: new[] { "AssemblyId", "PersonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NoticeDeliveries_CompanyId_AssemblyId",
                table: "NoticeDeliveries",
                columns: new[] { "CompanyId", "AssemblyId" });

            migrationBuilder.CreateIndex(
                name: "IX_NoticeDeliveries_CompanyId_PersonId",
                table: "NoticeDeliveries",
                columns: new[] { "CompanyId", "PersonId" });

            migrationBuilder.Sql("""
                GRANT SELECT, INSERT, UPDATE, DELETE ON "NoticeDeliveries" TO condomix_app;
                ALTER TABLE "NoticeDeliveries" ENABLE ROW LEVEL SECURITY;
                ALTER TABLE "NoticeDeliveries" FORCE ROW LEVEL SECURITY;
                CREATE POLICY company ON "NoticeDeliveries"
                    USING ("CompanyId" = NULLIF(current_setting('app.company_id', true), '')::uuid)
                    WITH CHECK ("CompanyId" = NULLIF(current_setting('app.company_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NoticeDeliveries");

            migrationBuilder.DropColumn(
                name: "EmailsOn",
                table: "Companies");

            migrationBuilder.DropColumn(
                name: "EmailsSent",
                table: "Companies");
        }
    }
}
