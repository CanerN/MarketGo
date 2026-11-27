using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketGo.API.Migrations
{
    /// <inheritdoc />
    public partial class PerMarketCatalog : Migration
    {
        /// <inheritdoc />
        // ELLE DÜZENLENDİ: EF "ProductId → CategoryId" yeniden adlandırması önermişti (veriyi bozardı).
        // Sıra: 1) yeni kolonları ekle  2) ortak katalogdaki bilgiyi market ürünlerine kopyala
        //       3) ProductId ve eski tabloları kaldır  4) indeks/kısıt/FK ekle.
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CategoryId",
                table: "MarketProducts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "Barcode",
                table: "MarketProducts",
                type: "varchar(14)",
                maxLength: 14,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "BrandName",
                table: "MarketProducts",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "MarketProducts",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ImageUrl",
                table: "MarketProducts",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "MarketProducts",
                type: "varchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "NormalizedName",
                table: "MarketProducts",
                type: "varchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "Unit",
                table: "MarketProducts",
                type: "varchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            // Mevcut market ürünlerine ortak katalogdaki bilgileri kopyala (veri kaybı olmasın)
            migrationBuilder.Sql(@"
UPDATE MarketProducts mp
  JOIN Products p ON p.Id = mp.ProductId
   SET mp.Barcode = p.Barcode, mp.Name = p.Name, mp.NormalizedName = p.NormalizedName, mp.BrandName = p.BrandName,
       mp.Description = p.Description, mp.CategoryId = p.CategoryId, mp.Unit = p.Unit, mp.ImageUrl = p.ImageUrl,
       mp.IsActive = mp.IsActive AND p.IsActive;");

            migrationBuilder.DropForeignKey(
                name: "FK_MarketProducts_Products_ProductId",
                table: "MarketProducts");

            migrationBuilder.DropIndex(
                name: "IX_MarketProducts_MarketId_ProductId",
                table: "MarketProducts");

            migrationBuilder.DropIndex(
                name: "IX_MarketProducts_ProductId",
                table: "MarketProducts");

            migrationBuilder.DropColumn(
                name: "ProductId",
                table: "MarketProducts");

            migrationBuilder.DropTable(
                name: "ProductRequests");

            migrationBuilder.DropTable(
                name: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_MarketProducts_CategoryId",
                table: "MarketProducts",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketProducts_MarketId_Barcode",
                table: "MarketProducts",
                columns: new[] { "MarketId", "Barcode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MarketProducts_MarketId_CategoryId",
                table: "MarketProducts",
                columns: new[] { "MarketId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_MarketProducts_MarketId_NormalizedName",
                table: "MarketProducts",
                columns: new[] { "MarketId", "NormalizedName" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MarketProducts_Barcode",
                table: "MarketProducts",
                sql: "Barcode IS NULL OR Barcode REGEXP '^[0-9]{8,14}$'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MarketProducts_Critical",
                table: "MarketProducts",
                sql: "CriticalStockLevel >= 0");

            migrationBuilder.AddForeignKey(
                name: "FK_MarketProducts_Categories_CategoryId",
                table: "MarketProducts",
                column: "CategoryId",
                principalTable: "Categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Ortak katalog bu migration ile kaldırıldı; market ürünleri artık bağımsız.
            // Eski yapıya otomatik dönüş, ürünleri birleştirmeyi gerektirdiği için desteklenmiyor.
            throw new NotSupportedException("PerMarketCatalog migration'ı geri alınamaz. Gerekirse veritabanı yedeğinden dönün.");
        }
    }
}
