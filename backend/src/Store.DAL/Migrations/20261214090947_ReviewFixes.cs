using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Store.DAL.Migrations
{
    /// <inheritdoc />
    public partial class ReviewFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Coupons_Categories_CategoryId",
                table: "Coupons");

            migrationBuilder.DropIndex(
                name: "IX_ProductAttributeValues_ProductId",
                table: "ProductAttributeValues");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductVariants_Price",
                table: "ProductVariants",
                sql: "Price >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductVariants_Stock",
                table: "ProductVariants",
                sql: "Stock IS NULL OR Stock >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProductAttributeValues_ProductId_AttributeId_OptionId",
                table: "ProductAttributeValues",
                columns: new[] { "ProductId", "AttributeId", "OptionId" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_Installments",
                table: "Orders",
                sql: "Installments BETWEEN 1 AND 12");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderItems_Quantity",
                table: "OrderItems",
                sql: "Quantity > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CartItems_Quantity",
                table: "CartItems",
                sql: "Quantity > 0");

            migrationBuilder.AddForeignKey(
                name: "FK_Coupons_Categories_CategoryId",
                table: "Coupons",
                column: "CategoryId",
                principalTable: "Categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Coupons_Categories_CategoryId",
                table: "Coupons");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductVariants_Price",
                table: "ProductVariants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductVariants_Stock",
                table: "ProductVariants");

            migrationBuilder.DropIndex(
                name: "IX_ProductAttributeValues_ProductId_AttributeId_OptionId",
                table: "ProductAttributeValues");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_Installments",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderItems_Quantity",
                table: "OrderItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CartItems_Quantity",
                table: "CartItems");

            migrationBuilder.CreateIndex(
                name: "IX_ProductAttributeValues_ProductId",
                table: "ProductAttributeValues",
                column: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_Coupons_Categories_CategoryId",
                table: "Coupons",
                column: "CategoryId",
                principalTable: "Categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
