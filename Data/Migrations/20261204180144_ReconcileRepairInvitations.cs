using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepairConnect.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReconcileRepairInvitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "ProposedTime",
                table: "RepairApplications",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsClientSelected",
                table: "Bookings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Previous versions recorded who invited the technician in the notification, not the booking.
            // Restore direct confirmation only where that invitation is still identifiable.
            migrationBuilder.Sql("""
                UPDATE b
                SET IsClientSelected = 1
                FROM Bookings AS b
                CROSS APPLY (
                    SELECT TOP (1) n.Title, n.CreatedAt
                    FROM Notifications AS n
                    WHERE n.UserId = b.TechnicianId
                      AND n.Link = CONCAT('/Dashboard?panel=board#request-', b.RepairRequestId)
                      AND n.Title IN ('Client Selected You for a Repair', 'Repair Assignment Request')
                    ORDER BY n.Id DESC
                ) AS invitation
                WHERE b.Status = 'Pending' AND invitation.Title = 'Client Selected You for a Repair'
                  AND invitation.CreatedAt >= b.AssignedAt;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProposedTime",
                table: "RepairApplications");

            migrationBuilder.DropColumn(
                name: "IsClientSelected",
                table: "Bookings");
        }
    }
}
