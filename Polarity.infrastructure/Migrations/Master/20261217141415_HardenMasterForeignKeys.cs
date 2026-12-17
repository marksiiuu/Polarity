using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polarity.infrastructure.Migrations.Master
{
    /// <inheritdoc />
    public partial class HardenMasterForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "FK_TenantModules_Companies_CompanyId",
                table: "TenantModules",
                column: "CompanyId",
                principalTable: "Companies",
                principalColumn: "CompanyId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TenantSubscriptions_Companies_CompanyId",
                table: "TenantSubscriptions",
                column: "CompanyId",
                principalTable: "Companies",
                principalColumn: "CompanyId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TenantModules_Companies_CompanyId",
                table: "TenantModules");

            migrationBuilder.DropForeignKey(
                name: "FK_TenantSubscriptions_Companies_CompanyId",
                table: "TenantSubscriptions");
        }
    }
}
