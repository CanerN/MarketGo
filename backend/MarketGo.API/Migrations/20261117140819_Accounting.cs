using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketGo.API.Migrations
{
    /// <inheritdoc />
    public partial class Accounting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PurchaseId",
                table: "StockMovements",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "Sales",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "Sales",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CariAccounts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    MarketId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Type = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Phone = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Email = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TaxNumber = table.Column<string>(type: "varchar(11)", maxLength: 11, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TaxOffice = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Address = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsDeleted = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CariAccounts", x => x.Id);
                    table.UniqueConstraint("AK_CariAccounts_Id_MarketId", x => new { x.Id, x.MarketId });
                    table.ForeignKey(
                        name: "FK_CariAccounts_Markets_MarketId",
                        column: x => x.MarketId,
                        principalTable: "Markets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Purchases",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    MarketId = table.Column<long>(type: "bigint", nullable: false),
                    CariAccountId = table.Column<long>(type: "bigint", nullable: false),
                    DocumentNo = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    InvoiceDate = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    PaymentMethod = table.Column<string>(type: "varchar(15)", maxLength: 15, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedByUserId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Purchases", x => x.Id);
                    table.UniqueConstraint("AK_Purchases_Id_MarketId", x => new { x.Id, x.MarketId });
                    table.CheckConstraint("CK_Purchases_Total", "TotalAmount >= 0");
                    table.ForeignKey(
                        name: "FK_Purchases_CariAccounts_CariAccountId_MarketId",
                        columns: x => new { x.CariAccountId, x.MarketId },
                        principalTable: "CariAccounts",
                        principalColumns: new[] { "Id", "MarketId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Purchases_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "CariMovements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    MarketId = table.Column<long>(type: "bigint", nullable: false),
                    CariAccountId = table.Column<long>(type: "bigint", nullable: false),
                    Type = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Debit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Credit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaymentMethod = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Description = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    MovementDate = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    PurchaseId = table.Column<long>(type: "bigint", nullable: true),
                    CreatedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CariMovements", x => x.Id);
                    table.CheckConstraint("CK_CariMovements_Amounts", "Debit >= 0 AND Credit >= 0 AND (Debit > 0) <> (Credit > 0)");
                    table.ForeignKey(
                        name: "FK_CariMovements_CariAccounts_CariAccountId_MarketId",
                        columns: x => new { x.CariAccountId, x.MarketId },
                        principalTable: "CariAccounts",
                        principalColumns: new[] { "Id", "MarketId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CariMovements_Purchases_PurchaseId",
                        column: x => x.PurchaseId,
                        principalTable: "Purchases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PurchaseItems",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    PurchaseId = table.Column<long>(type: "bigint", nullable: false),
                    MarketId = table.Column<long>(type: "bigint", nullable: false),
                    MarketProductId = table.Column<long>(type: "bigint", nullable: false),
                    ProductNameSnapshot = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Unit = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Quantity = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LineTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseItems", x => x.Id);
                    table.CheckConstraint("CK_PurchaseItems_Price", "UnitPrice >= 0");
                    table.CheckConstraint("CK_PurchaseItems_Qty", "Quantity > 0");
                    table.ForeignKey(
                        name: "FK_PurchaseItems_MarketProducts_MarketProductId_MarketId",
                        columns: x => new { x.MarketProductId, x.MarketId },
                        principalTable: "MarketProducts",
                        principalColumns: new[] { "Id", "MarketId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseItems_Purchases_PurchaseId_MarketId",
                        columns: x => new { x.PurchaseId, x.MarketId },
                        principalTable: "Purchases",
                        principalColumns: new[] { "Id", "MarketId" },
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_PurchaseId",
                table: "StockMovements",
                column: "PurchaseId");

            migrationBuilder.CreateIndex(
                name: "IX_Sales_MarketId_DeletedAt_SaleDate",
                table: "Sales",
                columns: new[] { "MarketId", "DeletedAt", "SaleDate" });

            migrationBuilder.CreateIndex(
                name: "IX_CariAccounts_MarketId_IsDeleted_Name",
                table: "CariAccounts",
                columns: new[] { "MarketId", "IsDeleted", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_CariMovements_CariAccountId_MarketId",
                table: "CariMovements",
                columns: new[] { "CariAccountId", "MarketId" });

            migrationBuilder.CreateIndex(
                name: "IX_CariMovements_MarketId_CariAccountId_MovementDate",
                table: "CariMovements",
                columns: new[] { "MarketId", "CariAccountId", "MovementDate" });

            migrationBuilder.CreateIndex(
                name: "IX_CariMovements_PurchaseId",
                table: "CariMovements",
                column: "PurchaseId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseItems_MarketId_MarketProductId",
                table: "PurchaseItems",
                columns: new[] { "MarketId", "MarketProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseItems_MarketProductId_MarketId",
                table: "PurchaseItems",
                columns: new[] { "MarketProductId", "MarketId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseItems_PurchaseId",
                table: "PurchaseItems",
                column: "PurchaseId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseItems_PurchaseId_MarketId",
                table: "PurchaseItems",
                columns: new[] { "PurchaseId", "MarketId" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchases_CariAccountId_MarketId",
                table: "Purchases",
                columns: new[] { "CariAccountId", "MarketId" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchases_CreatedByUserId",
                table: "Purchases",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Purchases_MarketId_CariAccountId",
                table: "Purchases",
                columns: new[] { "MarketId", "CariAccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchases_MarketId_DeletedAt_InvoiceDate",
                table: "Purchases",
                columns: new[] { "MarketId", "DeletedAt", "InvoiceDate" });

            migrationBuilder.AddForeignKey(
                name: "FK_StockMovements_Purchases_PurchaseId",
                table: "StockMovements",
                column: "PurchaseId",
                principalTable: "Purchases",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StockMovements_Purchases_PurchaseId",
                table: "StockMovements");

            migrationBuilder.DropTable(
                name: "CariMovements");

            migrationBuilder.DropTable(
                name: "PurchaseItems");

            migrationBuilder.DropTable(
                name: "Purchases");

            migrationBuilder.DropTable(
                name: "CariAccounts");

            migrationBuilder.DropIndex(
                name: "IX_StockMovements_PurchaseId",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_Sales_MarketId_DeletedAt_SaleDate",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "PurchaseId",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Sales");
        }
    }
}
