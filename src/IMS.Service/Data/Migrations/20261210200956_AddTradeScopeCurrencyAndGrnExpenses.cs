using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace IMS.Service.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTradeScopeCurrencyAndGrnExpenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "Suppliers",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "Pakistan");

            migrationBuilder.AddColumn<string>(
                name: "CurrencyCode",
                table: "Suppliers",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "PKR");

            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "SalesOrders",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "Pakistan");

            migrationBuilder.AddColumn<string>(
                name: "CurrencyCode",
                table: "SalesOrders",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "PKR");

            migrationBuilder.AddColumn<string>(
                name: "OrderScope",
                table: "SalesOrders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "National");

            migrationBuilder.AddColumn<decimal>(
                name: "TotalFc",
                table: "SalesOrders",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "PurchaseOrders",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "Pakistan");

            migrationBuilder.AddColumn<string>(
                name: "CurrencyCode",
                table: "PurchaseOrders",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "PKR");

            migrationBuilder.AddColumn<string>(
                name: "OrderScope",
                table: "PurchaseOrders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "National");

            migrationBuilder.AddColumn<decimal>(
                name: "TotalFc",
                table: "PurchaseOrders",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "Invoices",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "Pakistan");

            migrationBuilder.AddColumn<string>(
                name: "CurrencyCode",
                table: "Invoices",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "PKR");

            migrationBuilder.AddColumn<string>(
                name: "OrderScope",
                table: "Invoices",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "National");

            migrationBuilder.AddColumn<decimal>(
                name: "TotalFc",
                table: "Invoices",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "GoodsReceipts",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "Pakistan");

            migrationBuilder.AddColumn<string>(
                name: "CurrencyCode",
                table: "GoodsReceipts",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "PKR");

            migrationBuilder.AddColumn<string>(
                name: "OrderScope",
                table: "GoodsReceipts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "National");

            migrationBuilder.AddColumn<decimal>(
                name: "TotalFc",
                table: "GoodsReceipts",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Country",
                table: "Customers",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "Pakistan");

            migrationBuilder.AddColumn<string>(
                name: "CurrencyCode",
                table: "Customers",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "PKR");

            migrationBuilder.CreateTable(
                name: "ExpenseTypes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseTypes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "GoodsReceiptExpenses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GrnId = table.Column<int>(type: "integer", nullable: false),
                    ExpenseTypeId = table.Column<int>(type: "integer", nullable: false),
                    PartyName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    BillNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Remarks = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoodsReceiptExpenses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GoodsReceiptExpenses_ExpenseTypes_ExpenseTypeId",
                        column: x => x.ExpenseTypeId,
                        principalTable: "ExpenseTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GoodsReceiptExpenses_GoodsReceipts_GrnId",
                        column: x => x.GrnId,
                        principalTable: "GoodsReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseTypes_IsActive",
                table: "ExpenseTypes",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseTypes_Name",
                table: "ExpenseTypes",
                column: "Name",
                unique: true,
                filter: "\"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceiptExpenses_ExpenseTypeId",
                table: "GoodsReceiptExpenses",
                column: "ExpenseTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceiptExpenses_GrnId",
                table: "GoodsReceiptExpenses",
                column: "GrnId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GoodsReceiptExpenses");

            migrationBuilder.DropTable(
                name: "ExpenseTypes");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "Suppliers");

            migrationBuilder.DropColumn(
                name: "CurrencyCode",
                table: "Suppliers");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "CurrencyCode",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "OrderScope",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "TotalFc",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "CurrencyCode",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "OrderScope",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "TotalFc",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CurrencyCode",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "OrderScope",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "TotalFc",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "CurrencyCode",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "OrderScope",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "TotalFc",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "Country",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "CurrencyCode",
                table: "Customers");
        }
    }
}
