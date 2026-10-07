using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckTracker.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUserInvites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "InviteExpiresAt",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InviteTokenHash",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_InviteTokenHash",
                table: "Users",
                column: "InviteTokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_InviteTokenHash",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "InviteExpiresAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "InviteTokenHash",
                table: "Users");
        }
    }
}
