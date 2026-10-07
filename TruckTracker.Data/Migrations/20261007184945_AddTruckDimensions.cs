using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckTracker.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTruckDimensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CustomFields",
                table: "Trucks",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<int>(
                name: "HeightCm",
                table: "Trucks",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LengthCm",
                table: "Trucks",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WidthCm",
                table: "Trucks",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomFields",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "HeightCm",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "LengthCm",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "WidthCm",
                table: "Trucks");
        }
    }
}
