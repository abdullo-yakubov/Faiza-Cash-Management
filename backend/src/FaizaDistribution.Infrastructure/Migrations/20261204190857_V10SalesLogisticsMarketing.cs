using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V10SalesLogisticsMarketing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<long>(
                name: "OperationId",
                table: "PaymentAllocations",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddColumn<long>(
                name: "BankTransactionId",
                table: "PaymentAllocations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SourceId",
                table: "DistStockDocuments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceType",
                table: "DistStockDocuments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DistDrivers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BranchId = table.Column<long>(type: "bigint", nullable: false),
                    FullName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    LicenseNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistDrivers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DistDrivers_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistDrivers_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistMarketingCampaigns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BrandId = table.Column<long>(type: "bigint", nullable: true),
                    BranchId = table.Column<long>(type: "bigint", nullable: true),
                    CounterpartyId = table.Column<long>(type: "bigint", nullable: true),
                    ContractReference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Budget = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistMarketingCampaigns", x => x.Id);
                    table.CheckConstraint("CK_DistMarketingCampaigns_Kind", "\"Kind\" IN ('promotion','tasting','merchandising','brand_promotion','advertising')");
                    table.CheckConstraint("CK_DistMarketingCampaigns_Period", "\"EndDate\" >= \"StartDate\" AND \"Budget\" >= 0");
                    table.CheckConstraint("CK_DistMarketingCampaigns_Status", "\"Status\" IN ('planned','active','completed','cancelled')");
                    table.ForeignKey(
                        name: "FK_DistMarketingCampaigns_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistMarketingCampaigns_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistMarketingCampaigns_DistBrands_BrandId",
                        column: x => x.BrandId,
                        principalTable: "DistBrands",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistMarketingCampaigns_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistSalesOrders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CustomerId = table.Column<long>(type: "bigint", nullable: false),
                    WarehouseId = table.Column<long>(type: "bigint", nullable: false),
                    PriceListId = table.Column<long>(type: "bigint", nullable: true),
                    RepresentativeId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DeliveryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ConfirmedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConfirmedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistSalesOrders", x => x.Id);
                    table.CheckConstraint("CK_DistSalesOrders_Status", "\"Status\" IN ('draft','confirmed','reserved','partially_shipped','shipped','delivered','closed','cancelled')");
                    table.CheckConstraint("CK_DistSalesOrders_Total", "\"TotalAmount\" >= 0");
                    table.ForeignKey(
                        name: "FK_DistSalesOrders_Counterparties_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistSalesOrders_DistPriceLists_PriceListId",
                        column: x => x.PriceListId,
                        principalTable: "DistPriceLists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistSalesOrders_DistWarehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "DistWarehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistSalesOrders_Users_ConfirmedBy",
                        column: x => x.ConfirmedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistSalesOrders_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistSalesOrders_Users_RepresentativeId",
                        column: x => x.RepresentativeId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistVehicles",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BranchId = table.Column<long>(type: "bigint", nullable: false),
                    PlateNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    CapacityKg = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Refrigerated = table.Column<bool>(type: "boolean", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistVehicles", x => x.Id);
                    table.CheckConstraint("CK_DistVehicles_Capacity", "\"CapacityKg\" > 0");
                    table.ForeignKey(
                        name: "FK_DistVehicles_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistMarketingExpenses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CampaignId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    OperationId = table.Column<long>(type: "bigint", nullable: true),
                    BankTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    SettlementId = table.Column<long>(type: "bigint", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistMarketingExpenses", x => x.Id);
                    table.CheckConstraint("CK_DistMarketingExpenses_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_DistMarketingExpenses_Source", "(\"OperationId\" IS NOT NULL)::int + (\"BankTransactionId\" IS NOT NULL)::int + (\"SettlementId\" IS NOT NULL)::int = 1");
                    table.ForeignKey(
                        name: "FK_DistMarketingExpenses_BankTransactions_BankTransactionId",
                        column: x => x.BankTransactionId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistMarketingExpenses_DistMarketingCampaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "DistMarketingCampaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistMarketingExpenses_Operations_OperationId",
                        column: x => x.OperationId,
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistMarketingExpenses_Settlements_SettlementId",
                        column: x => x.SettlementId,
                        principalTable: "Settlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistMarketingExpenses_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistSalesOrderLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SalesOrderId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountPercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ReservedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ShippedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ReturnedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistSalesOrderLines", x => x.Id);
                    table.CheckConstraint("CK_DistSalesOrderLines_Price", "\"UnitPrice\" >= 0 AND \"DiscountPercent\" >= 0 AND \"DiscountPercent\" <= 100 AND \"Amount\" >= 0");
                    table.CheckConstraint("CK_DistSalesOrderLines_Quantity", "\"Quantity\" > 0 AND \"ShippedQuantity\" >= 0 AND \"ShippedQuantity\" <= \"Quantity\" AND \"ReservedQuantity\" >= 0 AND \"ReservedQuantity\" <= \"Quantity\" - \"ShippedQuantity\" AND \"ReturnedQuantity\" >= 0 AND \"ReturnedQuantity\" <= \"ShippedQuantity\"");
                    table.ForeignKey(
                        name: "FK_DistSalesOrderLines_DistProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "DistProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistSalesOrderLines_DistSalesOrders_SalesOrderId",
                        column: x => x.SalesOrderId,
                        principalTable: "DistSalesOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistDeliveryTrips",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BranchId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    VehicleId = table.Column<long>(type: "bigint", nullable: false),
                    DriverId = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Route = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    StartOdometer = table.Column<int>(type: "integer", nullable: true),
                    EndOdometer = table.Column<int>(type: "integer", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistDeliveryTrips", x => x.Id);
                    table.CheckConstraint("CK_DistDeliveryTrips_Odometer", "\"EndOdometer\" IS NULL OR \"StartOdometer\" IS NULL OR \"EndOdometer\" >= \"StartOdometer\"");
                    table.CheckConstraint("CK_DistDeliveryTrips_Status", "\"Status\" IN ('planned','loading','in_progress','completed','cancelled')");
                    table.ForeignKey(
                        name: "FK_DistDeliveryTrips_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistDeliveryTrips_DistDrivers_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DistDrivers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistDeliveryTrips_DistVehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalTable: "DistVehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistDeliveryTrips_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistStockReservations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SalesOrderLineId = table.Column<long>(type: "bigint", nullable: false),
                    StockBalanceId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ConsumedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistStockReservations", x => x.Id);
                    table.CheckConstraint("CK_DistStockReservations_Quantity", "\"Quantity\" > 0 AND \"ConsumedQuantity\" >= 0 AND \"ConsumedQuantity\" <= \"Quantity\"");
                    table.CheckConstraint("CK_DistStockReservations_Status", "\"Status\" IN ('active','consumed','released')");
                    table.ForeignKey(
                        name: "FK_DistStockReservations_DistSalesOrderLines_SalesOrderLineId",
                        column: x => x.SalesOrderLineId,
                        principalTable: "DistSalesOrderLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockReservations_DistStockBalances_StockBalanceId",
                        column: x => x.StockBalanceId,
                        principalTable: "DistStockBalances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistShipments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SalesOrderId = table.Column<long>(type: "bigint", nullable: false),
                    WarehouseId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    WeightKg = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    SettlementId = table.Column<long>(type: "bigint", nullable: true),
                    TripId = table.Column<long>(type: "bigint", nullable: true),
                    ReceivedByName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    DeliveryNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeliveredBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistShipments", x => x.Id);
                    table.CheckConstraint("CK_DistShipments_Amount", "\"Amount\" >= 0 AND \"WeightKg\" >= 0");
                    table.CheckConstraint("CK_DistShipments_Delivery", "(\"Status\" = 'delivered') <= (\"DeliveredAt\" IS NOT NULL AND \"DeliveredBy\" IS NOT NULL)");
                    table.CheckConstraint("CK_DistShipments_Status", "\"Status\" IN ('posted','delivered','returned')");
                    table.ForeignKey(
                        name: "FK_DistShipments_DistDeliveryTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DistDeliveryTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistShipments_DistSalesOrders_SalesOrderId",
                        column: x => x.SalesOrderId,
                        principalTable: "DistSalesOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistShipments_DistWarehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "DistWarehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistShipments_Settlements_SettlementId",
                        column: x => x.SettlementId,
                        principalTable: "Settlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistShipments_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistShipments_Users_DeliveredBy",
                        column: x => x.DeliveredBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistVehicleExpenses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    VehicleId = table.Column<long>(type: "bigint", nullable: false),
                    TripId = table.Column<long>(type: "bigint", nullable: true),
                    Kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Liters = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    Odometer = table.Column<int>(type: "integer", nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    OperationId = table.Column<long>(type: "bigint", nullable: true),
                    BankTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistVehicleExpenses", x => x.Id);
                    table.CheckConstraint("CK_DistVehicleExpenses_Amount", "\"Amount\" >= 0 AND (\"Liters\" IS NULL OR \"Liters\" > 0)");
                    table.CheckConstraint("CK_DistVehicleExpenses_Kind", "\"Kind\" IN ('fuel','maintenance','repair','other')");
                    table.CheckConstraint("CK_DistVehicleExpenses_Payment", "\"OperationId\" IS NULL OR \"BankTransactionId\" IS NULL");
                    table.CheckConstraint("CK_DistVehicleExpenses_Status", "\"Status\" IN ('planned','done','cancelled')");
                    table.ForeignKey(
                        name: "FK_DistVehicleExpenses_BankTransactions_BankTransactionId",
                        column: x => x.BankTransactionId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistVehicleExpenses_DistDeliveryTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DistDeliveryTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistVehicleExpenses_DistVehicles_VehicleId",
                        column: x => x.VehicleId,
                        principalTable: "DistVehicles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistVehicleExpenses_Operations_OperationId",
                        column: x => x.OperationId,
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistVehicleExpenses_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistCustomerReturns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ShipmentId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    FromRoute = table.Column<bool>(type: "boolean", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    SettlementId = table.Column<long>(type: "bigint", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistCustomerReturns", x => x.Id);
                    table.CheckConstraint("CK_DistCustomerReturns_Amount", "\"Amount\" >= 0");
                    table.ForeignKey(
                        name: "FK_DistCustomerReturns_DistShipments_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "DistShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistCustomerReturns_Settlements_SettlementId",
                        column: x => x.SettlementId,
                        principalTable: "Settlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistCustomerReturns_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistShipmentLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ShipmentId = table.Column<long>(type: "bigint", nullable: false),
                    SalesOrderLineId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    LocationId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ReturnedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistShipmentLines", x => x.Id);
                    table.CheckConstraint("CK_DistShipmentLines_Quantity", "\"Quantity\" > 0 AND \"ReturnedQuantity\" >= 0 AND \"ReturnedQuantity\" <= \"Quantity\" AND \"Amount\" >= 0");
                    table.ForeignKey(
                        name: "FK_DistShipmentLines_DistProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "DistProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistShipmentLines_DistSalesOrderLines_SalesOrderLineId",
                        column: x => x.SalesOrderLineId,
                        principalTable: "DistSalesOrderLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistShipmentLines_DistShipments_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "DistShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistShipmentLines_DistStockLots_LotId",
                        column: x => x.LotId,
                        principalTable: "DistStockLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistShipmentLines_DistStorageLocations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "DistStorageLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistCustomerReturnLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CustomerReturnId = table.Column<long>(type: "bigint", nullable: false),
                    ShipmentLineId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LocationId = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistCustomerReturnLines", x => x.Id);
                    table.CheckConstraint("CK_DistCustomerReturnLines_Quantity", "\"Quantity\" > 0 AND \"Amount\" >= 0");
                    table.CheckConstraint("CK_DistCustomerReturnLines_State", "\"State\" IN ('available','quarantine','blocked')");
                    table.ForeignKey(
                        name: "FK_DistCustomerReturnLines_DistCustomerReturns_CustomerReturnId",
                        column: x => x.CustomerReturnId,
                        principalTable: "DistCustomerReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistCustomerReturnLines_DistShipmentLines_ShipmentLineId",
                        column: x => x.ShipmentLineId,
                        principalTable: "DistShipmentLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistCustomerReturnLines_DistStorageLocations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "DistStorageLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_BankTransactionId",
                table: "PaymentAllocations",
                column: "BankTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_SettlementId_BankTransactionId",
                table: "PaymentAllocations",
                columns: new[] { "SettlementId", "BankTransactionId" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentAllocations_Source",
                table: "PaymentAllocations",
                sql: "(\"OperationId\" IS NULL) <> (\"BankTransactionId\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Operations_Posted_CashboxId_Date",
                table: "Operations",
                columns: new[] { "CashboxId", "Date" },
                filter: "\"Status\" = 'posted'")
                .Annotation("Npgsql:IndexInclude", new[] { "Type", "Amount", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocuments_SourceType_SourceId",
                table: "DistStockDocuments",
                columns: new[] { "SourceType", "SourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_DistCustomerReturnLines_CustomerReturnId",
                table: "DistCustomerReturnLines",
                column: "CustomerReturnId");

            migrationBuilder.CreateIndex(
                name: "IX_DistCustomerReturnLines_LocationId",
                table: "DistCustomerReturnLines",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_DistCustomerReturnLines_ShipmentLineId",
                table: "DistCustomerReturnLines",
                column: "ShipmentLineId");

            migrationBuilder.CreateIndex(
                name: "IX_DistCustomerReturns_CreatedBy_RequestKey",
                table: "DistCustomerReturns",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistCustomerReturns_Number",
                table: "DistCustomerReturns",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistCustomerReturns_SettlementId",
                table: "DistCustomerReturns",
                column: "SettlementId");

            migrationBuilder.CreateIndex(
                name: "IX_DistCustomerReturns_ShipmentId",
                table: "DistCustomerReturns",
                column: "ShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_DistDeliveryTrips_BranchId_Date",
                table: "DistDeliveryTrips",
                columns: new[] { "BranchId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_DistDeliveryTrips_CreatedBy_RequestKey",
                table: "DistDeliveryTrips",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistDeliveryTrips_DriverId",
                table: "DistDeliveryTrips",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_DistDeliveryTrips_Number",
                table: "DistDeliveryTrips",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistDeliveryTrips_VehicleId",
                table: "DistDeliveryTrips",
                column: "VehicleId");

            migrationBuilder.CreateIndex(
                name: "IX_DistDrivers_BranchId",
                table: "DistDrivers",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_DistDrivers_LicenseNumber",
                table: "DistDrivers",
                column: "LicenseNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistDrivers_UserId",
                table: "DistDrivers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingCampaigns_BranchId",
                table: "DistMarketingCampaigns",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingCampaigns_BrandId",
                table: "DistMarketingCampaigns",
                column: "BrandId");

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingCampaigns_CounterpartyId",
                table: "DistMarketingCampaigns",
                column: "CounterpartyId");

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingCampaigns_CreatedBy_RequestKey",
                table: "DistMarketingCampaigns",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingCampaigns_Number",
                table: "DistMarketingCampaigns",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingCampaigns_Status_StartDate",
                table: "DistMarketingCampaigns",
                columns: new[] { "Status", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingExpenses_BankTransactionId",
                table: "DistMarketingExpenses",
                column: "BankTransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingExpenses_CampaignId",
                table: "DistMarketingExpenses",
                column: "CampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingExpenses_CreatedBy_RequestKey",
                table: "DistMarketingExpenses",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingExpenses_OperationId",
                table: "DistMarketingExpenses",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistMarketingExpenses_SettlementId",
                table: "DistMarketingExpenses",
                column: "SettlementId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistSalesOrderLines_ProductId",
                table: "DistSalesOrderLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_DistSalesOrderLines_SalesOrderId_ProductId",
                table: "DistSalesOrderLines",
                columns: new[] { "SalesOrderId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistSalesOrders_ConfirmedBy",
                table: "DistSalesOrders",
                column: "ConfirmedBy");

            migrationBuilder.CreateIndex(
                name: "IX_DistSalesOrders_CreatedBy_RequestKey",
                table: "DistSalesOrders",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistSalesOrders_CustomerId_Status",
                table: "DistSalesOrders",
                columns: new[] { "CustomerId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DistSalesOrders_Number",
                table: "DistSalesOrders",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistSalesOrders_PriceListId",
                table: "DistSalesOrders",
                column: "PriceListId");

            migrationBuilder.CreateIndex(
                name: "IX_DistSalesOrders_RepresentativeId",
                table: "DistSalesOrders",
                column: "RepresentativeId");

            migrationBuilder.CreateIndex(
                name: "IX_DistSalesOrders_WarehouseId_Status",
                table: "DistSalesOrders",
                columns: new[] { "WarehouseId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DistShipmentLines_LocationId",
                table: "DistShipmentLines",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_DistShipmentLines_LotId",
                table: "DistShipmentLines",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_DistShipmentLines_ProductId",
                table: "DistShipmentLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_DistShipmentLines_SalesOrderLineId",
                table: "DistShipmentLines",
                column: "SalesOrderLineId");

            migrationBuilder.CreateIndex(
                name: "IX_DistShipmentLines_ShipmentId",
                table: "DistShipmentLines",
                column: "ShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_DistShipments_CreatedBy_RequestKey",
                table: "DistShipments",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistShipments_DeliveredBy",
                table: "DistShipments",
                column: "DeliveredBy");

            migrationBuilder.CreateIndex(
                name: "IX_DistShipments_Number",
                table: "DistShipments",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistShipments_SalesOrderId",
                table: "DistShipments",
                column: "SalesOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_DistShipments_SettlementId",
                table: "DistShipments",
                column: "SettlementId");

            migrationBuilder.CreateIndex(
                name: "IX_DistShipments_Status_Date",
                table: "DistShipments",
                columns: new[] { "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_DistShipments_TripId",
                table: "DistShipments",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_DistShipments_WarehouseId",
                table: "DistShipments",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockReservations_SalesOrderLineId_Status",
                table: "DistStockReservations",
                columns: new[] { "SalesOrderLineId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DistStockReservations_StockBalanceId_Status",
                table: "DistStockReservations",
                columns: new[] { "StockBalanceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DistVehicleExpenses_BankTransactionId",
                table: "DistVehicleExpenses",
                column: "BankTransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistVehicleExpenses_CreatedBy_RequestKey",
                table: "DistVehicleExpenses",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistVehicleExpenses_OperationId",
                table: "DistVehicleExpenses",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistVehicleExpenses_TripId",
                table: "DistVehicleExpenses",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_DistVehicleExpenses_VehicleId_Date",
                table: "DistVehicleExpenses",
                columns: new[] { "VehicleId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_DistVehicles_BranchId",
                table: "DistVehicles",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_DistVehicles_PlateNumber",
                table: "DistVehicles",
                column: "PlateNumber",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_PaymentAllocations_BankTransactions_BankTransactionId",
                table: "PaymentAllocations",
                column: "BankTransactionId",
                principalTable: "BankTransactions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            // Неизменяемость проведённых документов продаж и маркетинга (как у складских документов V10Distribution):
            // отгрузка меняет только статус доставки, рейс и ссылку на долг; строки отгрузки — только количество возврата
            // (и только в большую сторону); возвраты и маркетинговые расходы не удаляются и не переписываются.
            migrationBuilder.Sql("""
                CREATE FUNCTION faiza_dist_shipment_guard() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Shipments cannot be deleted'; END IF;
                  IF (to_jsonb(NEW) - 'Status' - 'TripId' - 'ReceivedByName' - 'DeliveryNote' - 'DeliveredAt' - 'DeliveredBy' - 'SettlementId')
                     IS DISTINCT FROM (to_jsonb(OLD) - 'Status' - 'TripId' - 'ReceivedByName' - 'DeliveryNote' - 'DeliveredAt' - 'DeliveredBy' - 'SettlementId') THEN
                    RAISE EXCEPTION 'Posted shipment cannot be changed';
                  END IF;
                  IF OLD."SettlementId" IS NOT NULL AND NEW."SettlementId" IS DISTINCT FROM OLD."SettlementId" THEN RAISE EXCEPTION 'Shipment settlement cannot be replaced'; END IF;
                  IF OLD."Status" <> NEW."Status" AND NOT ((OLD."Status" = 'posted' AND NEW."Status" IN ('delivered','returned')) OR (OLD."Status" = 'delivered' AND NEW."Status" = 'returned')) THEN
                    RAISE EXCEPTION 'Shipment status % cannot change to %', OLD."Status", NEW."Status";
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER dist_shipment_guard BEFORE UPDATE OR DELETE ON "DistShipments" FOR EACH ROW EXECUTE FUNCTION faiza_dist_shipment_guard();

                CREATE FUNCTION faiza_dist_shipment_line_guard() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Shipment lines cannot be deleted'; END IF;
                  IF (to_jsonb(NEW) - 'ReturnedQuantity') IS DISTINCT FROM (to_jsonb(OLD) - 'ReturnedQuantity') OR NEW."ReturnedQuantity" < OLD."ReturnedQuantity" THEN
                    RAISE EXCEPTION 'Shipment lines cannot be changed';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER dist_shipment_line_guard BEFORE UPDATE OR DELETE ON "DistShipmentLines" FOR EACH ROW EXECUTE FUNCTION faiza_dist_shipment_line_guard();

                CREATE FUNCTION faiza_dist_settlement_link_guard() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Table % rows cannot be deleted', TG_TABLE_NAME; END IF;
                  IF (to_jsonb(NEW) - 'SettlementId') IS DISTINCT FROM (to_jsonb(OLD) - 'SettlementId') OR (OLD."SettlementId" IS NOT NULL AND NEW."SettlementId" IS DISTINCT FROM OLD."SettlementId") THEN
                    RAISE EXCEPTION 'Table % rows cannot be changed', TG_TABLE_NAME;
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER dist_customer_return_guard BEFORE UPDATE OR DELETE ON "DistCustomerReturns" FOR EACH ROW EXECUTE FUNCTION faiza_dist_settlement_link_guard();
                CREATE TRIGGER dist_customer_return_lines_append_only BEFORE UPDATE OR DELETE ON "DistCustomerReturnLines" FOR EACH ROW EXECUTE FUNCTION faiza_dist_append_only();
                CREATE TRIGGER dist_marketing_expenses_append_only BEFORE UPDATE OR DELETE ON "DistMarketingExpenses" FOR EACH ROW EXECUTE FUNCTION faiza_dist_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER dist_marketing_expenses_append_only ON "DistMarketingExpenses";
                DROP TRIGGER dist_customer_return_lines_append_only ON "DistCustomerReturnLines";
                DROP TRIGGER dist_customer_return_guard ON "DistCustomerReturns"; DROP FUNCTION faiza_dist_settlement_link_guard();
                DROP TRIGGER dist_shipment_line_guard ON "DistShipmentLines"; DROP FUNCTION faiza_dist_shipment_line_guard();
                DROP TRIGGER dist_shipment_guard ON "DistShipments"; DROP FUNCTION faiza_dist_shipment_guard();
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_PaymentAllocations_BankTransactions_BankTransactionId",
                table: "PaymentAllocations");

            migrationBuilder.DropTable(
                name: "DistCustomerReturnLines");

            migrationBuilder.DropTable(
                name: "DistMarketingExpenses");

            migrationBuilder.DropTable(
                name: "DistStockReservations");

            migrationBuilder.DropTable(
                name: "DistVehicleExpenses");

            migrationBuilder.DropTable(
                name: "DistCustomerReturns");

            migrationBuilder.DropTable(
                name: "DistShipmentLines");

            migrationBuilder.DropTable(
                name: "DistMarketingCampaigns");

            migrationBuilder.DropTable(
                name: "DistSalesOrderLines");

            migrationBuilder.DropTable(
                name: "DistShipments");

            migrationBuilder.DropTable(
                name: "DistDeliveryTrips");

            migrationBuilder.DropTable(
                name: "DistSalesOrders");

            migrationBuilder.DropTable(
                name: "DistDrivers");

            migrationBuilder.DropTable(
                name: "DistVehicles");

            migrationBuilder.DropIndex(
                name: "IX_PaymentAllocations_BankTransactionId",
                table: "PaymentAllocations");

            migrationBuilder.DropIndex(
                name: "IX_PaymentAllocations_SettlementId_BankTransactionId",
                table: "PaymentAllocations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentAllocations_Source",
                table: "PaymentAllocations");

            migrationBuilder.DropIndex(
                name: "IX_Operations_Posted_CashboxId_Date",
                table: "Operations");

            migrationBuilder.DropIndex(
                name: "IX_DistStockDocuments_SourceType_SourceId",
                table: "DistStockDocuments");

            migrationBuilder.DropColumn(
                name: "BankTransactionId",
                table: "PaymentAllocations");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "DistStockDocuments");

            migrationBuilder.DropColumn(
                name: "SourceType",
                table: "DistStockDocuments");

            migrationBuilder.AlterColumn<long>(
                name: "OperationId",
                table: "PaymentAllocations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);
        }
    }
}
