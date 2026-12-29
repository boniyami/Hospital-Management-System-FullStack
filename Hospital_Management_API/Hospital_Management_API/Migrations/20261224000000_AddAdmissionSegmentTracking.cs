using System;
using HMS.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hospital_Management_API.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261224000000_AddAdmissionSegmentTracking")]
    public partial class AddAdmissionSegmentTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DailyRate",
                table: "BedAllocations",
                type: "decimal(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPaid",
                table: "BedAllocations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAt",
                table: "BedAllocations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ParentAllocationId",
                table: "BedAllocations",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BedAllocations_ParentAllocationId",
                table: "BedAllocations",
                column: "ParentAllocationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BedAllocations_ParentAllocationId",
                table: "BedAllocations");

            migrationBuilder.DropColumn(
                name: "DailyRate",
                table: "BedAllocations");

            migrationBuilder.DropColumn(
                name: "IsPaid",
                table: "BedAllocations");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "BedAllocations");

            migrationBuilder.DropColumn(
                name: "ParentAllocationId",
                table: "BedAllocations");
        }
    }
}
