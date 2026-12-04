using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepairConnect.Data.Migrations
{
    /// <inheritdoc />
    public partial class RestrictUserRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Users_Roles",
                table: "Users");

            migrationBuilder.Sql("UPDATE [Users] SET [Roles] = 4 WHERE [Roles] IN (5, 6, 7)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Users_Roles",
                table: "Users",
                sql: "[Roles] IN (0, 1, 2, 3, 4)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Users_Roles",
                table: "Users");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Users_Roles",
                table: "Users",
                sql: "[Roles] BETWEEN 0 AND 7");
        }
    }
}
