using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IMS.Service.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierPaymentCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAtUtc",
                table: "SupplierPayments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCancelled",
                table: "SupplierPayments",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancelledAtUtc",
                table: "SupplierPayments");

            migrationBuilder.DropColumn(
                name: "IsCancelled",
                table: "SupplierPayments");
        }
    }
}
