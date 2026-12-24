using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SimpleMarketplace.Data;

#nullable disable

namespace SimpleMarketplace.Migrations
{
    [DbContext(typeof(MarketplaceDbContext))]
    [Migration("20261224140000_AddSellerCatalogFoundation")]
    public partial class AddSellerCatalogFoundation : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Categories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_Categories", category => category.Id));

            migrationBuilder.InsertData(
                table: "Categories",
                columns: new[] { "Id", "IsActive", "Name" },
                columnTypes: new[] { "int", "bit", "nvarchar(80)" },
                values: new object[,]
                {
                    { 1, true, "Electronics" },
                    { 2, true, "Home & Living" },
                    { 3, true, "Clothing" },
                    { 4, true, "Books" },
                    { 5, true, "Other" }
                });

            migrationBuilder.AddColumn<int>(
                name: "CategoryId",
                table: "Products",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellerId",
                table: "Products",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StockQuantity",
                table: "Products",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_Categories_Name",
                table: "Categories",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_CategoryId",
                table: "Products",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Products_SellerId",
                table: "Products",
                column: "SellerId");

            migrationBuilder.AddForeignKey(
                name: "FK_Products_AspNetUsers_SellerId",
                table: "Products",
                column: "SellerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Products_Categories_CategoryId",
                table: "Products",
                column: "CategoryId",
                principalTable: "Categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey("FK_Products_AspNetUsers_SellerId", "Products");
            migrationBuilder.DropForeignKey("FK_Products_Categories_CategoryId", "Products");
            migrationBuilder.DropIndex("IX_Products_CategoryId", "Products");
            migrationBuilder.DropIndex("IX_Products_SellerId", "Products");
            migrationBuilder.DropColumn("CategoryId", "Products");
            migrationBuilder.DropColumn("SellerId", "Products");
            migrationBuilder.DropColumn("StockQuantity", "Products");
            migrationBuilder.DropTable("Categories");
        }
    }
}
