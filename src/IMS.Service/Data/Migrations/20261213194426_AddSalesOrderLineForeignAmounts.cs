using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IMS.Service.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesOrderLineForeignAmounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SubTotalFc",
                table: "SalesOrders",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxTotalFc",
                table: "SalesOrders",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "LineTotalFc",
                table: "SalesOrderLines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitPriceFc",
                table: "SalesOrderLines",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "LineTotalFc",
                table: "InvoiceLines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitPriceFc",
                table: "InvoiceLines",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "LineTotalFc",
                table: "DeliveryLines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitPriceFc",
                table: "DeliveryLines",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SubTotalFc",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "TaxTotalFc",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "LineTotalFc",
                table: "SalesOrderLines");

            migrationBuilder.DropColumn(
                name: "UnitPriceFc",
                table: "SalesOrderLines");

            migrationBuilder.DropColumn(
                name: "LineTotalFc",
                table: "InvoiceLines");

            migrationBuilder.DropColumn(
                name: "UnitPriceFc",
                table: "InvoiceLines");

            migrationBuilder.DropColumn(
                name: "LineTotalFc",
                table: "DeliveryLines");

            migrationBuilder.DropColumn(
                name: "UnitPriceFc",
                table: "DeliveryLines");
        }
    }
}
