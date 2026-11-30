using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepairConnect.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenameClientAndTechnicianColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_TechnicianProfiles_TechnicianUserId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_RepairRequests_Users_ClientUserId",
                table: "RepairRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_TechnicianCategories_TechnicianProfiles_TechnicianUserId",
                table: "TechnicianCategories");

            migrationBuilder.DropForeignKey(
                name: "FK_TechnicianDocuments_TechnicianProfiles_TechnicianUserId",
                table: "TechnicianDocuments");

            migrationBuilder.RenameColumn(
                name: "TechnicianUserId",
                table: "TechnicianDocuments",
                newName: "TechnicianId");

            migrationBuilder.RenameIndex(
                name: "IX_TechnicianDocuments_TechnicianUserId",
                table: "TechnicianDocuments",
                newName: "IX_TechnicianDocuments_TechnicianId");

            migrationBuilder.RenameColumn(
                name: "TechnicianUserId",
                table: "TechnicianCategories",
                newName: "TechnicianId");

            migrationBuilder.RenameColumn(
                name: "ClientUserId",
                table: "RepairRequests",
                newName: "ClientId");

            migrationBuilder.RenameIndex(
                name: "IX_RepairRequests_ClientUserId",
                table: "RepairRequests",
                newName: "IX_RepairRequests_ClientId");

            migrationBuilder.RenameColumn(
                name: "TechnicianUserId",
                table: "Bookings",
                newName: "TechnicianId");

            migrationBuilder.RenameIndex(
                name: "IX_Bookings_TechnicianUserId",
                table: "Bookings",
                newName: "IX_Bookings_TechnicianId");

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_TechnicianProfiles_TechnicianId",
                table: "Bookings",
                column: "TechnicianId",
                principalTable: "TechnicianProfiles",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_RepairRequests_Users_ClientId",
                table: "RepairRequests",
                column: "ClientId",
                principalTable: "Users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TechnicianCategories_TechnicianProfiles_TechnicianId",
                table: "TechnicianCategories",
                column: "TechnicianId",
                principalTable: "TechnicianProfiles",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_TechnicianDocuments_TechnicianProfiles_TechnicianId",
                table: "TechnicianDocuments",
                column: "TechnicianId",
                principalTable: "TechnicianProfiles",
                principalColumn: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_TechnicianProfiles_TechnicianId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_RepairRequests_Users_ClientId",
                table: "RepairRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_TechnicianCategories_TechnicianProfiles_TechnicianId",
                table: "TechnicianCategories");

            migrationBuilder.DropForeignKey(
                name: "FK_TechnicianDocuments_TechnicianProfiles_TechnicianId",
                table: "TechnicianDocuments");

            migrationBuilder.RenameColumn(
                name: "TechnicianId",
                table: "TechnicianDocuments",
                newName: "TechnicianUserId");

            migrationBuilder.RenameIndex(
                name: "IX_TechnicianDocuments_TechnicianId",
                table: "TechnicianDocuments",
                newName: "IX_TechnicianDocuments_TechnicianUserId");

            migrationBuilder.RenameColumn(
                name: "TechnicianId",
                table: "TechnicianCategories",
                newName: "TechnicianUserId");

            migrationBuilder.RenameColumn(
                name: "ClientId",
                table: "RepairRequests",
                newName: "ClientUserId");

            migrationBuilder.RenameIndex(
                name: "IX_RepairRequests_ClientId",
                table: "RepairRequests",
                newName: "IX_RepairRequests_ClientUserId");

            migrationBuilder.RenameColumn(
                name: "TechnicianId",
                table: "Bookings",
                newName: "TechnicianUserId");

            migrationBuilder.RenameIndex(
                name: "IX_Bookings_TechnicianId",
                table: "Bookings",
                newName: "IX_Bookings_TechnicianUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_TechnicianProfiles_TechnicianUserId",
                table: "Bookings",
                column: "TechnicianUserId",
                principalTable: "TechnicianProfiles",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_RepairRequests_Users_ClientUserId",
                table: "RepairRequests",
                column: "ClientUserId",
                principalTable: "Users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TechnicianCategories_TechnicianProfiles_TechnicianUserId",
                table: "TechnicianCategories",
                column: "TechnicianUserId",
                principalTable: "TechnicianProfiles",
                principalColumn: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_TechnicianDocuments_TechnicianProfiles_TechnicianUserId",
                table: "TechnicianDocuments",
                column: "TechnicianUserId",
                principalTable: "TechnicianProfiles",
                principalColumn: "UserId");
        }
    }
}
