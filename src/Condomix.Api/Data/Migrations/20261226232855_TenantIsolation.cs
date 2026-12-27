using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Condomix.Api.Data.Migrations
{
    /// <summary>
    /// The database itself separates the companies and protects financial records, even if the app has a bug.
    /// A migration that adds a table has to add its rules too; a test checks this.
    /// </summary>
    public partial class TenantIsolation : Migration
    {
        private static readonly string[] Editable = ["Buildings", "Units", "People", "Ownerships", "BankTransactions"];
        private static readonly string[] AppendOnly = ["Budgets", "BudgetShares", "Charges", "Payments", "Allocations", "Expenses", "AuditEntries"];
        // Sign-in happens before the company is known, so these have no row rules.
        private static readonly string[] Identity = ["AspNetUsers", "AspNetUserClaims", "AspNetUserLogins", "AspNetUserTokens", "AspNetUserPasskeys", "DataProtectionKeys"];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'condomix_app') THEN CREATE ROLE condomix_app NOLOGIN; END IF;
                END $$;
                GRANT condomix_app TO CURRENT_USER;
                GRANT USAGE ON SCHEMA public TO condomix_app;
                GRANT SELECT, INSERT, UPDATE ON "Companies" TO condomix_app;
                GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO condomix_app;
                """);
            foreach (var table in Editable) migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE ON \"{table}\" TO condomix_app;");
            foreach (var table in AppendOnly) migrationBuilder.Sql($"GRANT SELECT, INSERT ON \"{table}\" TO condomix_app;");
            foreach (var table in Identity) migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE, DELETE ON \"{table}\" TO condomix_app;");
            Isolate("Companies", "Id");
            foreach (var table in Editable.Concat(AppendOnly)) Isolate(table, "CompanyId");

            void Isolate(string table, string column) => migrationBuilder.Sql($"""
                ALTER TABLE "{table}" ENABLE ROW LEVEL SECURITY;
                ALTER TABLE "{table}" FORCE ROW LEVEL SECURITY;
                CREATE POLICY company ON "{table}"
                    USING ("{column}" = NULLIF(current_setting('app.company_id', true), '')::uuid)
                    WITH CHECK ("{column}" = NULLIF(current_setting('app.company_id', true), '')::uuid);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in Editable.Concat(AppendOnly).Append("Companies"))
                migrationBuilder.Sql($"""DROP POLICY company ON "{table}"; ALTER TABLE "{table}" NO FORCE ROW LEVEL SECURITY; ALTER TABLE "{table}" DISABLE ROW LEVEL SECURITY; REVOKE ALL ON "{table}" FROM condomix_app;""");
            foreach (var table in Identity) migrationBuilder.Sql($"REVOKE ALL ON \"{table}\" FROM condomix_app;");
        }
    }
}
