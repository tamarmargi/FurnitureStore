using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Store.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddContentPagesAndSettingRowVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "SiteSettings",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.InsertData(
                table: "ContentPages",
                columns: new[] { "Id", "CreatedAt", "Html", "SeoDescription", "SeoTitle", "Slug", "Title", "UpdatedAt", "UpdatedBy" },
                values: new object[,]
                {
                    { 1, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "", null, null, "about", "אודות", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { 2, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "", null, null, "terms", "תקנון", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { 3, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "", null, null, "privacy", "מדיניות פרטיות", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { 4, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "", null, null, "shipping-returns", "משלוחים והחזרות", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { 5, new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), "", null, null, "accessibility", "הצהרת נגישות", new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Utc), null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ContentPages",
                keyColumn: "Id",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "ContentPages",
                keyColumn: "Id",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "ContentPages",
                keyColumn: "Id",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "ContentPages",
                keyColumn: "Id",
                keyValue: 4);

            migrationBuilder.DeleteData(
                table: "ContentPages",
                keyColumn: "Id",
                keyValue: 5);

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "SiteSettings");
        }
    }
}
