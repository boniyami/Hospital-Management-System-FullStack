using System;
using HMS.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hospital_Management_API.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261229000000_AddPharmacyItemSettlementTracking")]
    public partial class AddPharmacyItemSettlementTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPaid",
                table: "PharmacyOrders",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAt",
                table: "PharmacyOrders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BillItemId",
                table: "PharmacyOrderItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "PharmacyOrderItems",
                type: "decimal(10,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "IsPaid",
                table: "PharmacyOrderItems",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "PaidAmount",
                table: "PharmacyOrderItems",
                type: "decimal(10,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAt",
                table: "PharmacyOrderItems",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PharmacyOrderItems_BillItemId",
                table: "PharmacyOrderItems",
                column: "BillItemId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PharmacyOrderItems_BillItemId",
                table: "PharmacyOrderItems");

            migrationBuilder.DropColumn(
                name: "IsPaid",
                table: "PharmacyOrders");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "PharmacyOrders");

            migrationBuilder.DropColumn(
                name: "BillItemId",
                table: "PharmacyOrderItems");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "PharmacyOrderItems");

            migrationBuilder.DropColumn(
                name: "IsPaid",
                table: "PharmacyOrderItems");

            migrationBuilder.DropColumn(
                name: "PaidAmount",
                table: "PharmacyOrderItems");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "PharmacyOrderItems");
        }
    }
}
