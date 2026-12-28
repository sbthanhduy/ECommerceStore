using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProductHasVideo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasVideo",
                table: "Products",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Products that already had one before this update
            migrationBuilder.Sql("""
                UPDATE Products SET HasVideo = 1
                WHERE EXISTS (SELECT 1 FROM ProductMedia m WHERE m.ProductId = Products.Id AND m.Kind <> 'Picture')
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HasVideo",
                table: "Products");
        }
    }
}
