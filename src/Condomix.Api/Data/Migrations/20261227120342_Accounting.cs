using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Condomix.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Accounting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Account",
                table: "Expenses",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueDate",
                table: "Expenses",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<string>(
                name: "InvoiceNumber",
                table: "Expenses",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SupplierId",
                table: "Expenses",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "ClosedYears",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BuildingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClosedYears", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClosedYears_Buildings_CompanyId_BuildingId",
                        columns: x => new { x.CompanyId, x.BuildingId },
                        principalTable: "Buildings",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClosedYears_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExpensePayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExpenseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Account = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReversesExpensePaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpensePayments", x => x.Id);
                    table.UniqueConstraint("AK_ExpensePayments_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_ExpensePayments_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpensePayments_ExpensePayments_CompanyId_ReversesExpensePa~",
                        columns: x => new { x.CompanyId, x.ReversesExpensePaymentId },
                        principalTable: "ExpensePayments",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpensePayments_Expenses_CompanyId_ExpenseId",
                        columns: x => new { x.CompanyId, x.ExpenseId },
                        principalTable: "Expenses",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManualEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BuildingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    ReversesManualEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManualEntries", x => x.Id);
                    table.UniqueConstraint("AK_ManualEntries_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_ManualEntries_Buildings_CompanyId_BuildingId",
                        columns: x => new { x.CompanyId, x.BuildingId },
                        principalTable: "Buildings",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ManualEntries_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ManualEntries_ManualEntries_CompanyId_ReversesManualEntryId",
                        columns: x => new { x.CompanyId, x.ReversesManualEntryId },
                        principalTable: "ManualEntries",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Suppliers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Nif = table.Column<string>(type: "text", nullable: true),
                    Iban = table.Column<string>(type: "text", nullable: true),
                    Email = table.Column<string>(type: "text", nullable: true),
                    Phone = table.Column<string>(type: "text", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Suppliers", x => x.Id);
                    table.UniqueConstraint("AK_Suppliers_CompanyId_Id", x => new { x.CompanyId, x.Id });
                    table.ForeignKey(
                        name: "FK_Suppliers_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManualLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ManualEntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Account = table.Column<string>(type: "text", nullable: false),
                    Debit = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Credit = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManualLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ManualLines_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ManualLines_ManualEntries_CompanyId_ManualEntryId",
                        columns: x => new { x.CompanyId, x.ManualEntryId },
                        principalTable: "ManualEntries",
                        principalColumns: new[] { "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_CompanyId_SupplierId",
                table: "Expenses",
                columns: new[] { "CompanyId", "SupplierId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClosedYears_BuildingId_Year",
                table: "ClosedYears",
                columns: new[] { "BuildingId", "Year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClosedYears_CompanyId_BuildingId",
                table: "ClosedYears",
                columns: new[] { "CompanyId", "BuildingId" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpensePayments_CompanyId_ExpenseId",
                table: "ExpensePayments",
                columns: new[] { "CompanyId", "ExpenseId" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpensePayments_CompanyId_ReversesExpensePaymentId",
                table: "ExpensePayments",
                columns: new[] { "CompanyId", "ReversesExpensePaymentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpensePayments_ReversesExpensePaymentId",
                table: "ExpensePayments",
                column: "ReversesExpensePaymentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ManualEntries_CompanyId_BuildingId",
                table: "ManualEntries",
                columns: new[] { "CompanyId", "BuildingId" });

            migrationBuilder.CreateIndex(
                name: "IX_ManualEntries_CompanyId_ReversesManualEntryId",
                table: "ManualEntries",
                columns: new[] { "CompanyId", "ReversesManualEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_ManualEntries_ReversesManualEntryId",
                table: "ManualEntries",
                column: "ReversesManualEntryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ManualLines_CompanyId_ManualEntryId",
                table: "ManualLines",
                columns: new[] { "CompanyId", "ManualEntryId" });

            // Old expenses had the supplier and category as plain text, and counted as paid on the same day.
            // The row rules also apply to the owner of the tables, so they are lifted while the rows are changed.
            migrationBuilder.Sql("""
                ALTER TABLE "Expenses" NO FORCE ROW LEVEL SECURITY;
                INSERT INTO "Suppliers" ("Id", "CompanyId", "Name")
                    SELECT gen_random_uuid(), "CompanyId", COALESCE(NULLIF("Supplier", ''), 'Sem nome') FROM "Expenses" GROUP BY 2, 3;
                UPDATE "Expenses" x SET "DueDate" = x."Date",
                    "SupplierId" = (SELECT s."Id" FROM "Suppliers" s WHERE s."CompanyId" = x."CompanyId" AND s."Name" = COALESCE(NULLIF(x."Supplier", ''), 'Sem nome')),
                    "Account" = CASE x."Category" WHEN 'Limpeza' THEN '6267' WHEN 'Eletricidade' THEN '6241' WHEN 'Água' THEN '6243' WHEN 'Seguro' THEN '6263'
                        WHEN 'Elevador' THEN '6226' WHEN 'Manutenção' THEN '6226' WHEN 'Obras' THEN '6226' WHEN 'Administração' THEN '6224' ELSE '6268' END;
                INSERT INTO "ExpensePayments" ("Id", "CompanyId", "ExpenseId", "Date", "Amount", "Account")
                    SELECT gen_random_uuid(), "CompanyId", "Id", "Date", "Amount", CASE WHEN "PaidFromReserve" THEN 'Reserve' ELSE 'Bank' END FROM "Expenses" WHERE "ReversesExpenseId" IS NULL;
                INSERT INTO "ExpensePayments" ("Id", "CompanyId", "ExpenseId", "Date", "Amount", "Account", "ReversesExpensePaymentId")
                    SELECT gen_random_uuid(), x."CompanyId", x."ReversesExpenseId", x."Date", x."Amount", p."Account", p."Id"
                    FROM "Expenses" x JOIN "ExpensePayments" p ON p."ExpenseId" = x."ReversesExpenseId";
                ALTER TABLE "Expenses" FORCE ROW LEVEL SECURITY;
                """);
            migrationBuilder.DropColumn(name: "Supplier", table: "Expenses");
            migrationBuilder.DropColumn(name: "Category", table: "Expenses");

            migrationBuilder.AddForeignKey(
                name: "FK_Expenses_Suppliers_CompanyId_SupplierId",
                table: "Expenses",
                columns: new[] { "CompanyId", "SupplierId" },
                principalTable: "Suppliers",
                principalColumns: new[] { "CompanyId", "Id" },
                onDelete: ReferentialAction.Restrict);

            foreach (var (table, rights) in new[] { ("Suppliers", "SELECT, INSERT, UPDATE"), ("ExpensePayments", "SELECT, INSERT"), ("ManualEntries", "SELECT, INSERT"), ("ManualLines", "SELECT, INSERT"), ("ClosedYears", "SELECT, INSERT, DELETE") })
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
                name: "FK_Expenses_Suppliers_CompanyId_SupplierId",
                table: "Expenses");

            migrationBuilder.DropTable(
                name: "ClosedYears");

            migrationBuilder.DropTable(
                name: "ExpensePayments");

            migrationBuilder.DropTable(
                name: "ManualLines");

            migrationBuilder.DropTable(
                name: "Suppliers");

            migrationBuilder.DropTable(
                name: "ManualEntries");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_CompanyId_SupplierId",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "DueDate",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "InvoiceNumber",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "SupplierId",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "Account",
                table: "Expenses");

            migrationBuilder.AddColumn<string>(
                name: "Supplier",
                table: "Expenses",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Expenses",
                type: "text",
                nullable: false,
                defaultValue: "");
        }
    }
}
