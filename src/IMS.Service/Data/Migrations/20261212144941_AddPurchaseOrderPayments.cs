using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace IMS.Service.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseOrderPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PoPaymentId",
                table: "SupplierPayments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AddToSupplierPayment",
                table: "GoodsReceiptExpenses",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "PurchaseOrderPayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PoId = table.Column<int>(type: "integer", nullable: false),
                    SupplierId = table.Column<int>(type: "integer", nullable: false),
                    OrderAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    SupplierExpenseAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrderPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderPayments_PurchaseOrders_PoId",
                        column: x => x.PoId,
                        principalTable: "PurchaseOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderPayments_Suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "Suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_PoPaymentId",
                table: "SupplierPayments",
                column: "PoPaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderPayments_PoId",
                table: "PurchaseOrderPayments",
                column: "PoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderPayments_Status",
                table: "PurchaseOrderPayments",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderPayments_SupplierId",
                table: "PurchaseOrderPayments",
                column: "SupplierId");

            migrationBuilder.AddForeignKey(
                name: "FK_SupplierPayments_PurchaseOrderPayments_PoPaymentId",
                table: "SupplierPayments",
                column: "PoPaymentId",
                principalTable: "PurchaseOrderPayments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                INSERT INTO "PurchaseOrderPayments" (
                    "PoId", "SupplierId", "OrderAmount", "SupplierExpenseAmount", "TotalAmount", "PaidAmount", "Status",
                    "Remarks", "CreatedAtUtc", "CreatedByUserId", "UpdatedAtUtc", "UpdatedByUserId", "IsDeleted"
                )
                SELECT
                    po."Id",
                    po."SupplierId",
                    po."Total",
                    0,
                    po."Total",
                    COALESCE((
                        SELECT SUM(g."PaidAmount")
                        FROM "GoodsReceipts" g
                        WHERE g."PoId" = po."Id" AND g."Status" = 'Posted' AND g."IsDeleted" = false
                    ), 0),
                    CASE
                        WHEN po."Status" = 'Cancelled' THEN 'Cancelled'
                        WHEN COALESCE((
                            SELECT SUM(g."PaidAmount")
                            FROM "GoodsReceipts" g
                            WHERE g."PoId" = po."Id" AND g."Status" = 'Posted' AND g."IsDeleted" = false
                        ), 0) >= po."Total" AND po."Total" > 0 THEN 'Paid'
                        WHEN COALESCE((
                            SELECT SUM(g."PaidAmount")
                            FROM "GoodsReceipts" g
                            WHERE g."PoId" = po."Id" AND g."Status" = 'Posted' AND g."IsDeleted" = false
                        ), 0) > 0 THEN 'PartiallyPaid'
                        ELSE 'Pending'
                    END,
                    NULL,
                    po."CreatedAtUtc",
                    po."CreatedByUserId",
                    po."UpdatedAtUtc",
                    po."UpdatedByUserId",
                    false
                FROM "PurchaseOrders" po
                WHERE po."IsDeleted" = false
                  AND NOT EXISTS (
                      SELECT 1 FROM "PurchaseOrderPayments" pop WHERE pop."PoId" = po."Id"
                  );

                UPDATE "SupplierPayments" sp
                SET "PoPaymentId" = sub."PoPaymentId"
                FROM (
                    SELECT a."PaymentId", MIN(pop."Id") AS "PoPaymentId"
                    FROM "SupplierPaymentAllocations" a
                    JOIN "GoodsReceipts" g ON g."Id" = a."GrnId"
                    JOIN "PurchaseOrderPayments" pop ON pop."PoId" = g."PoId"
                    GROUP BY a."PaymentId"
                    HAVING COUNT(DISTINCT pop."Id") = 1
                ) sub
                WHERE sp."Id" = sub."PaymentId" AND sp."PoPaymentId" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SupplierPayments_PurchaseOrderPayments_PoPaymentId",
                table: "SupplierPayments");

            migrationBuilder.DropTable(
                name: "PurchaseOrderPayments");

            migrationBuilder.DropIndex(
                name: "IX_SupplierPayments_PoPaymentId",
                table: "SupplierPayments");

            migrationBuilder.DropColumn(
                name: "PoPaymentId",
                table: "SupplierPayments");

            migrationBuilder.DropColumn(
                name: "AddToSupplierPayment",
                table: "GoodsReceiptExpenses");
        }
    }
}
