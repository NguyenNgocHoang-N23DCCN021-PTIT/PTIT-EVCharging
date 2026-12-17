using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DeviceManagement.API.Migrations
{
    /// <inheritdoc />
    public partial class AddLocationAndSpecsToCharger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "Chargers",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "Chargers",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ConnectorType",
                table: "Chargers",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastUpdatedAt",
                table: "Chargers",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "Chargers",
                type: "double precision",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "Chargers",
                type: "double precision",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "PowerKw",
                table: "Chargers",
                type: "double precision",
                nullable: false,
                defaultValue: 0.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Address",
                table: "Chargers");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "Chargers");

            migrationBuilder.DropColumn(
                name: "ConnectorType",
                table: "Chargers");

            migrationBuilder.DropColumn(
                name: "LastUpdatedAt",
                table: "Chargers");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "Chargers");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "Chargers");

            migrationBuilder.DropColumn(
                name: "PowerKw",
                table: "Chargers");
        }
    }
}
