using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polarity.infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class AddAttendanceTimeInOut : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "TimeIn",
                table: "AttendanceRecords",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TimeOut",
                table: "AttendanceRecords",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TimeIn",
                table: "AttendanceRecords");

            migrationBuilder.DropColumn(
                name: "TimeOut",
                table: "AttendanceRecords");
        }
    }
}
