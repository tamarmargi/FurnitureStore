using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Store.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddProductSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Added by hand (T-13): stop with a clear message before changing anything when Full-Text is missing,
            // instead of failing halfway (the full-text steps below cannot run inside the migration transaction).
            migrationBuilder.Sql(
                "IF FULLTEXTSERVICEPROPERTY('IsFullTextInstalled') = 0 " +
                "THROW 50000, 'Full-Text Search is not installed on this SQL Server instance. Product search (T-13) requires it.', 1;");

            migrationBuilder.AddColumn<string>(
                name: "SearchText",
                table: "Products",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            // Added by hand (T-13): EF Core cannot create full-text objects, and full-text DDL cannot run in a transaction.
            // Rough fill for existing rows; the application rewrites SearchText with the full normalizer on every save.
            migrationBuilder.Sql(
                "UPDATE Products SET SearchText = LOWER(LTRIM(RTRIM(CONCAT(Name, ' ', Sku, ' ', ShortLine))));");

            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.fulltext_catalogs WHERE name = 'ProductSearchCatalog')
                    CREATE FULLTEXT CATALOG ProductSearchCatalog;
                """,
                suppressTransaction: true);

            // Hebrew word breaker (1037) when the server has it; otherwise the neutral breaker (0), e.g. in the Linux test image.
            migrationBuilder.Sql(
                """
                DECLARE @language int = CASE WHEN EXISTS (SELECT 1 FROM sys.fulltext_languages WHERE lcid = 1037) THEN 1037 ELSE 0 END;
                DECLARE @sql nvarchar(max) =
                    N'CREATE FULLTEXT INDEX ON dbo.Products (SearchText LANGUAGE ' + CAST(@language AS nvarchar(10)) +
                    N') KEY INDEX PK_Products ON ProductSearchCatalog WITH CHANGE_TRACKING AUTO, STOPLIST = OFF;';
                IF NOT EXISTS (SELECT 1 FROM sys.fulltext_indexes WHERE object_id = OBJECT_ID('dbo.Products'))
                    EXEC (@sql);
                """,
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FULLTEXT INDEX ON dbo.Products;", suppressTransaction: true);
            migrationBuilder.Sql("DROP FULLTEXT CATALOG ProductSearchCatalog;", suppressTransaction: true);

            migrationBuilder.DropColumn(
                name: "SearchText",
                table: "Products");
        }
    }
}
