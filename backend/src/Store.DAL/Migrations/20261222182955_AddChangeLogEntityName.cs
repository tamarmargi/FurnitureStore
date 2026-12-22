using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Store.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddChangeLogEntityName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EntityName",
                table: "AdminChangeLogs",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            // Product entries written before this column: the product's current name (standard SQL, no T-SQL UPDATE FROM).
            migrationBuilder.Sql(
                "UPDATE AdminChangeLogs SET EntityName = (SELECT Name FROM Products WHERE Products.Id = AdminChangeLogs.EntityId) " +
                "WHERE EntityType = 'Product' AND EntityName IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AdminChangeLogs_EntityType_ChangedAt",
                table: "AdminChangeLogs",
                columns: new[] { "EntityType", "ChangedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AdminChangeLogs_EntityType_ChangedAt",
                table: "AdminChangeLogs");

            migrationBuilder.DropColumn(
                name: "EntityName",
                table: "AdminChangeLogs");
        }
    }
}
