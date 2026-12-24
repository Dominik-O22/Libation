using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataLayer.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class PersistCategoryLadderOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Position",
                table: "CategoryCategoryLadder",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Existing rows have no recorded order. Record the physical row order, which is the
            // order PostgreSQL returned before this migration, so no current result changes.
            migrationBuilder.Sql(
                """
                UPDATE "CategoryCategoryLadder" AS target
                SET "Position" = ranked."Position"
                FROM (
                    SELECT ctid AS "__ctid",
                           ROW_NUMBER() OVER (
                               PARTITION BY "_categoryLaddersCategoryLadderId"
                               ORDER BY ctid) - 1 AS "Position"
                    FROM "CategoryCategoryLadder"
                ) AS ranked
                WHERE target.ctid = ranked."__ctid";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Position",
                table: "CategoryCategoryLadder");
        }
    }
}
