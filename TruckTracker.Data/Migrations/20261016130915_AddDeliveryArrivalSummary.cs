using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckTracker.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryArrivalSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "ArrivalLatitude",
                table: "Deliveries",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ArrivalLongitude",
                table: "Deliveries",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DistanceKm",
                table: "Deliveries",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArrivalLatitude",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "ArrivalLongitude",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "DistanceKm",
                table: "Deliveries");
        }
    }
}
