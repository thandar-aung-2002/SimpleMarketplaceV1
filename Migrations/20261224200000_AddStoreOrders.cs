using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimpleMarketplace.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StoreOrderId",
                table: "OrderItems",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StoreOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    StoreId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoreOrders_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StoreOrders_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                INSERT INTO [StoreOrders] ([OrderId], [StoreId], [CreatedAt], [Status])
                SELECT
                    items.[OrderId],
                    items.[StoreId],
                    MIN(orders.[CreatedAt]),
                    CASE
                        WHEN SUM(CASE WHEN items.[Status] = N'Shipped' THEN 1 ELSE 0 END) > 0 THEN N'Shipped'
                        WHEN SUM(CASE WHEN items.[Status] = N'Delivered' THEN 1 ELSE 0 END) = COUNT(*) THEN N'Delivered'
                        WHEN SUM(CASE WHEN items.[Status] = N'Cancelled' THEN 1 ELSE 0 END) = COUNT(*) THEN N'Cancelled'
                        WHEN SUM(CASE WHEN items.[Status] = N'Processing' THEN 1 ELSE 0 END) > 0 THEN N'Processing'
                        ELSE N'Pending'
                    END
                FROM [OrderItems] AS items
                INNER JOIN [Orders] AS orders ON orders.[Id] = items.[OrderId]
                WHERE items.[StoreId] IS NOT NULL
                GROUP BY items.[OrderId], items.[StoreId];

                UPDATE items
                SET items.[StoreOrderId] = storeOrders.[Id]
                FROM [OrderItems] AS items
                INNER JOIN [StoreOrders] AS storeOrders
                    ON storeOrders.[OrderId] = items.[OrderId]
                    AND storeOrders.[StoreId] = items.[StoreId];
                """);

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_StoreOrderId",
                table: "OrderItems",
                column: "StoreOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_StoreOrders_OrderId_StoreId",
                table: "StoreOrders",
                columns: new[] { "OrderId", "StoreId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StoreOrders_StoreId",
                table: "StoreOrders",
                column: "StoreId");

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_StoreOrders_StoreOrderId",
                table: "OrderItems",
                column: "StoreOrderId",
                principalTable: "StoreOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_StoreOrders_StoreOrderId",
                table: "OrderItems");

            migrationBuilder.DropTable(
                name: "StoreOrders");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_StoreOrderId",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "StoreOrderId",
                table: "OrderItems");
        }
    }
}
