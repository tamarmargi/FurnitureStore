using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Store.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AllowEmptyDraftSku : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProductVariants_NormalizedSku",
                table: "ProductVariants");

            migrationBuilder.DropIndex(
                name: "IX_Products_NormalizedSku",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariants_NormalizedSku",
                table: "ProductVariants",
                column: "NormalizedSku",
                unique: true,
                filter: "[NormalizedSku] <> N''");

            migrationBuilder.CreateIndex(
                name: "IX_Products_NormalizedSku",
                table: "Products",
                column: "NormalizedSku",
                unique: true,
                filter: "[NormalizedSku] <> N''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProductVariants_NormalizedSku",
                table: "ProductVariants");

            migrationBuilder.DropIndex(
                name: "IX_Products_NormalizedSku",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariants_NormalizedSku",
                table: "ProductVariants",
                column: "NormalizedSku",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_NormalizedSku",
                table: "Products",
                column: "NormalizedSku",
                unique: true);
        }
    }
}
