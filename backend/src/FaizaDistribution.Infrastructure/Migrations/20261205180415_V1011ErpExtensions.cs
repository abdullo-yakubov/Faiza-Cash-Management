using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V1011ErpExtensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "DistWarehouses",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "stationary");

            migrationBuilder.AddColumn<long>(
                name: "VehicleId",
                table: "DistWarehouses",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SalesMode",
                table: "DistSalesOrders",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "pre_selling");

            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "DistPartnerProfiles",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Channel",
                table: "DistPartnerProfiles",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Region",
                table: "DistPartnerProfiles",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Segment",
                table: "DistPartnerProfiles",
                type: "character varying(1)",
                maxLength: 1,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DistTradeEquipment",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    SerialNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    BranchId = table.Column<long>(type: "bigint", nullable: false),
                    CustomerId = table.Column<long>(type: "bigint", nullable: true),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    InstalledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistTradeEquipment", x => x.Id);
                    table.CheckConstraint("CK_DistTradeEquipment_Kind", "\"Kind\" IN ('fridge','showcase','rack','display','other')");
                    table.CheckConstraint("CK_DistTradeEquipment_Placement", "(\"Status\" = 'installed' AND \"CustomerId\" IS NOT NULL AND \"InstalledOn\" IS NOT NULL) OR (\"Status\" <> 'installed' AND \"CustomerId\" IS NULL)");
                    table.CheckConstraint("CK_DistTradeEquipment_Status", "\"Status\" IN ('in_stock','installed','repair','written_off')");
                    table.ForeignKey(
                        name: "FK_DistTradeEquipment_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistTradeEquipment_Counterparties_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DistWarehouses_VehicleId",
                table: "DistWarehouses",
                column: "VehicleId",
                unique: true,
                filter: "\"VehicleId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DistWarehouses_Kind",
                table: "DistWarehouses",
                sql: "(\"Kind\" = 'stationary' AND \"VehicleId\" IS NULL) OR (\"Kind\" = 'vehicle' AND \"VehicleId\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DistSalesOrders_SalesMode",
                table: "DistSalesOrders",
                sql: "\"SalesMode\" IN ('pre_selling','van_selling')");

            migrationBuilder.CreateIndex(
                name: "IX_DistPartnerProfiles_Segment_Channel",
                table: "DistPartnerProfiles",
                columns: new[] { "Segment", "Channel" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_DistPartnerProfiles_Channel",
                table: "DistPartnerProfiles",
                sql: "\"Channel\" IS NULL OR \"Channel\" IN ('traditional','modern','horeca','wholesale')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DistPartnerProfiles_Segment",
                table: "DistPartnerProfiles",
                sql: "\"Segment\" IS NULL OR \"Segment\" IN ('A','B','C')");

            migrationBuilder.CreateIndex(
                name: "IX_DistTradeEquipment_BranchId_Status",
                table: "DistTradeEquipment",
                columns: new[] { "BranchId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DistTradeEquipment_Code",
                table: "DistTradeEquipment",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistTradeEquipment_CustomerId",
                table: "DistTradeEquipment",
                column: "CustomerId");

            migrationBuilder.AddForeignKey(
                name: "FK_DistWarehouses_DistVehicles_VehicleId",
                table: "DistWarehouses",
                column: "VehicleId",
                principalTable: "DistVehicles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DistWarehouses_DistVehicles_VehicleId",
                table: "DistWarehouses");

            migrationBuilder.DropTable(
                name: "DistTradeEquipment");

            migrationBuilder.DropIndex(
                name: "IX_DistWarehouses_VehicleId",
                table: "DistWarehouses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DistWarehouses_Kind",
                table: "DistWarehouses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DistSalesOrders_SalesMode",
                table: "DistSalesOrders");

            migrationBuilder.DropIndex(
                name: "IX_DistPartnerProfiles_Segment_Channel",
                table: "DistPartnerProfiles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DistPartnerProfiles_Channel",
                table: "DistPartnerProfiles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DistPartnerProfiles_Segment",
                table: "DistPartnerProfiles");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "DistWarehouses");

            migrationBuilder.DropColumn(
                name: "VehicleId",
                table: "DistWarehouses");

            migrationBuilder.DropColumn(
                name: "SalesMode",
                table: "DistSalesOrders");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "DistPartnerProfiles");

            migrationBuilder.DropColumn(
                name: "Channel",
                table: "DistPartnerProfiles");

            migrationBuilder.DropColumn(
                name: "Region",
                table: "DistPartnerProfiles");

            migrationBuilder.DropColumn(
                name: "Segment",
                table: "DistPartnerProfiles");
        }
    }
}
