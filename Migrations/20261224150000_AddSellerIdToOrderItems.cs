using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SimpleMarketplace.Data;

#nullable disable

namespace SimpleMarketplace.Migrations
{
    [DbContext(typeof(MarketplaceDbContext))]
    [Migration("20261224150000_AddSellerIdToOrderItems")]
    public partial class AddSellerIdToOrderItems : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SellerId",
                table: "OrderItems",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_SellerId",
                table: "OrderItems",
                column: "SellerId");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex("IX_OrderItems_SellerId", "OrderItems");
            migrationBuilder.DropColumn("SellerId", "OrderItems");
        }
    }
}
