using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Condomix.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ErasePerson : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Only a person that nothing points to can be deleted; the links from the records stop the rest.
            migrationBuilder.Sql("""GRANT DELETE ON "People" TO condomix_app;""");
            // The app still cannot change the log. This is the one exception: it empties what the log says about one person
            // and keeps who changed the record and when. The row rules apply, so it only reaches the current company.
            migrationBuilder.Sql("""
                CREATE FUNCTION erase_person_log(person uuid) RETURNS void LANGUAGE sql SECURITY DEFINER SET search_path = public, pg_temp AS $$
                    UPDATE "AuditEntries" SET "Changes" = '{}' WHERE "Entity" = 'Person' AND "EntityId" = person
                        AND "CompanyId" = NULLIF(current_setting('app.company_id', true), '')::uuid
                $$;
                REVOKE ALL ON FUNCTION erase_person_log(uuid) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION erase_person_log(uuid) TO condomix_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP FUNCTION erase_person_log(uuid); REVOKE DELETE ON "People" FROM condomix_app;""");
        }
    }
}
