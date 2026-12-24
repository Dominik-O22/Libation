using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataLayer.Migrations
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
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            // Existing join rows are stored in insertion order (rowid), which is the order the old
            // implicit many-to-many returned them in. Record that order as each category's position.
            migrationBuilder.Sql(
                """
                UPDATE "CategoryCategoryLadder"
                SET "Position" = ranked."Position"
                FROM (
                    SELECT rowid AS "__rowid",
                           ROW_NUMBER() OVER (
                               PARTITION BY "_categoryLaddersCategoryLadderId"
                               ORDER BY rowid) - 1 AS "Position"
                    FROM "CategoryCategoryLadder"
                ) AS ranked
                WHERE "CategoryCategoryLadder".rowid = ranked."__rowid";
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
