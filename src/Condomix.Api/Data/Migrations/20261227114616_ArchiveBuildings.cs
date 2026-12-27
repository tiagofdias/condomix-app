using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Condomix.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ArchiveBuildings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Archived",
                table: "Buildings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Only a building that was never used can be deleted; the links to money records stop the rest.
            migrationBuilder.Sql("""GRANT DELETE ON "Buildings", "Units", "Ownerships" TO condomix_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""REVOKE DELETE ON "Buildings", "Units", "Ownerships" FROM condomix_app;""");
            migrationBuilder.DropColumn(
                name: "Archived",
                table: "Buildings");
        }
    }
}
