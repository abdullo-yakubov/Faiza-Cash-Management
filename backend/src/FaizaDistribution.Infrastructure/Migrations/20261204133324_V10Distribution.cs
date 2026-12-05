using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V10Distribution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DistManufacturers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    CounterpartyId = table.Column<long>(type: "bigint", nullable: true),
                    Country = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistManufacturers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DistManufacturers_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistPartnerProfiles",
                columns: table => new
                {
                    CounterpartyId = table.Column<long>(type: "bigint", nullable: false),
                    IsCustomer = table.Column<bool>(type: "boolean", nullable: false),
                    IsSupplier = table.Column<bool>(type: "boolean", nullable: false),
                    IsManufacturer = table.Column<bool>(type: "boolean", nullable: false),
                    PaymentTermsDays = table.Column<int>(type: "integer", nullable: false),
                    CreditLimit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistPartnerProfiles", x => x.CounterpartyId);
                    table.CheckConstraint("CK_DistPartnerProfiles_Status", "\"Status\" IN ('active','suspended','closed')");
                    table.CheckConstraint("CK_DistPartnerProfiles_Terms", "\"PaymentTermsDays\" BETWEEN 0 AND 365 AND (\"CreditLimit\" IS NULL OR \"CreditLimit\" >= 0)");
                    table.ForeignKey(
                        name: "FK_DistPartnerProfiles_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistPriceLists",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistPriceLists", x => x.Id);
                    table.CheckConstraint("CK_DistPriceLists_Kind", "\"Kind\" IN ('purchase','sale')");
                });

            migrationBuilder.CreateTable(
                name: "DistProductCategories",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ParentId = table.Column<long>(type: "bigint", nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistProductCategories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DistProductCategories_DistProductCategories_ParentId",
                        column: x => x.ParentId,
                        principalTable: "DistProductCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistWarehouses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BranchId = table.Column<long>(type: "bigint", nullable: false),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistWarehouses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DistWarehouses_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistBrands",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ManufacturerId = table.Column<long>(type: "bigint", nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistBrands", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DistBrands_DistManufacturers_ManufacturerId",
                        column: x => x.ManufacturerId,
                        principalTable: "DistManufacturers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistStockDocuments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    WarehouseId = table.Column<long>(type: "bigint", nullable: false),
                    TargetWarehouseId = table.Column<long>(type: "bigint", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CorrectsDocumentId = table.Column<long>(type: "bigint", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PostedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PostedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReceivedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistStockDocuments", x => x.Id);
                    table.CheckConstraint("CK_DistStockDocuments_Kind", "\"Kind\" IN ('receipt','transfer','writeoff','count','state_change')");
                    table.CheckConstraint("CK_DistStockDocuments_Status", "\"Status\" IN ('draft','posted','in_transit','received','reversed','cancelled')");
                    table.CheckConstraint("CK_DistStockDocuments_Target", "(\"Kind\" = 'transfer') = (\"TargetWarehouseId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_DistStockDocuments_DistStockDocuments_CorrectsDocumentId",
                        column: x => x.CorrectsDocumentId,
                        principalTable: "DistStockDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockDocuments_DistWarehouses_TargetWarehouseId",
                        column: x => x.TargetWarehouseId,
                        principalTable: "DistWarehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockDocuments_DistWarehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "DistWarehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockDocuments_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockDocuments_Users_PostedBy",
                        column: x => x.PostedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistWarehouseZones",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WarehouseId = table.Column<long>(type: "bigint", nullable: false),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    StorageCondition = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistWarehouseZones", x => x.Id);
                    table.CheckConstraint("CK_DistWarehouseZones_Kind", "\"Kind\" IN ('receiving','storage','shipping','quarantine')");
                    table.CheckConstraint("CK_DistWarehouseZones_Storage", "\"StorageCondition\" IN ('dry','chilled','frozen')");
                    table.ForeignKey(
                        name: "FK_DistWarehouseZones_DistWarehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "DistWarehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistProducts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Sku = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    BrandId = table.Column<long>(type: "bigint", nullable: true),
                    ManufacturerId = table.Column<long>(type: "bigint", nullable: true),
                    CategoryId = table.Column<long>(type: "bigint", nullable: true),
                    BaseUnit = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    StorageCondition = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    ShelfLifeDays = table.Column<int>(type: "integer", nullable: true),
                    MinStock = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    WeightKg = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    TrackLots = table.Column<bool>(type: "boolean", nullable: false),
                    ImageUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ImageSource = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistProducts", x => x.Id);
                    table.CheckConstraint("CK_DistProducts_Numbers", "\"MinStock\" >= 0 AND \"WeightKg\" >= 0 AND (\"ShelfLifeDays\" IS NULL OR \"ShelfLifeDays\" > 0)");
                    table.CheckConstraint("CK_DistProducts_Storage", "\"StorageCondition\" IN ('dry','chilled','frozen')");
                    table.ForeignKey(
                        name: "FK_DistProducts_DistBrands_BrandId",
                        column: x => x.BrandId,
                        principalTable: "DistBrands",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistProducts_DistManufacturers_ManufacturerId",
                        column: x => x.ManufacturerId,
                        principalTable: "DistManufacturers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistProducts_DistProductCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "DistProductCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistStorageLocations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WarehouseId = table.Column<long>(type: "bigint", nullable: false),
                    ZoneId = table.Column<long>(type: "bigint", nullable: false),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistStorageLocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DistStorageLocations_DistWarehouseZones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "DistWarehouseZones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStorageLocations_DistWarehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "DistWarehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistProductPackages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    Unit = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Factor = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Barcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistProductPackages", x => x.Id);
                    table.CheckConstraint("CK_DistProductPackages_Factor", "\"Factor\" > 0");
                    table.ForeignKey(
                        name: "FK_DistProductPackages_DistProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "DistProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistProductPrices",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PriceListId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistProductPrices", x => x.Id);
                    table.CheckConstraint("CK_DistProductPrices_Price", "\"Price\" > 0");
                    table.ForeignKey(
                        name: "FK_DistProductPrices_DistPriceLists_PriceListId",
                        column: x => x.PriceListId,
                        principalTable: "DistPriceLists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistProductPrices_DistProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "DistProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistProductPrices_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistStockLots",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    LotNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ProductionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    SupplierId = table.Column<long>(type: "bigint", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistStockLots", x => x.Id);
                    table.CheckConstraint("CK_DistStockLots_Dates", "\"ExpiryDate\" IS NULL OR \"ProductionDate\" IS NULL OR \"ExpiryDate\" >= \"ProductionDate\"");
                    table.ForeignKey(
                        name: "FK_DistStockLots_Counterparties_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockLots_DistProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "DistProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistStockBalances",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WarehouseId = table.Column<long>(type: "bigint", nullable: false),
                    LocationId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    OnHand = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Reserved = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistStockBalances", x => x.Id);
                    table.CheckConstraint("CK_DistStockBalances_Quantities", "\"OnHand\" >= 0 AND \"Reserved\" >= 0 AND \"Reserved\" <= \"OnHand\" AND (\"State\" = 'available' OR \"Reserved\" = 0)");
                    table.CheckConstraint("CK_DistStockBalances_State", "\"State\" IN ('available','quarantine','blocked')");
                    table.ForeignKey(
                        name: "FK_DistStockBalances_DistProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "DistProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockBalances_DistStockLots_LotId",
                        column: x => x.LotId,
                        principalTable: "DistStockLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockBalances_DistStorageLocations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "DistStorageLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockBalances_DistWarehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "DistWarehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistStockDocumentLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: true),
                    LocationId = table.Column<long>(type: "bigint", nullable: true),
                    TargetLocationId = table.Column<long>(type: "bigint", nullable: true),
                    State = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    TargetState = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    Unit = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    UnitQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ExpectedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    CountedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistStockDocumentLines", x => x.Id);
                    table.CheckConstraint("CK_DistStockDocumentLines_Quantity", "\"Quantity\" >= 0 AND \"UnitQuantity\" >= 0 AND (\"CountedQuantity\" IS NULL OR \"CountedQuantity\" >= 0)");
                    table.ForeignKey(
                        name: "FK_DistStockDocumentLines_DistProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "DistProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockDocumentLines_DistStockDocuments_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "DistStockDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockDocumentLines_DistStockLots_LotId",
                        column: x => x.LotId,
                        principalTable: "DistStockLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockDocumentLines_DistStorageLocations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "DistStorageLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockDocumentLines_DistStorageLocations_TargetLocationId",
                        column: x => x.TargetLocationId,
                        principalTable: "DistStorageLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DistStockMovements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WarehouseId = table.Column<long>(type: "bigint", nullable: false),
                    LocationId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<long>(type: "bigint", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    DocumentType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    DocumentId = table.Column<long>(type: "bigint", nullable: false),
                    DocumentNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistStockMovements", x => x.Id);
                    table.CheckConstraint("CK_DistStockMovements_Quantity", "\"Quantity\" <> 0");
                    table.ForeignKey(
                        name: "FK_DistStockMovements_DistProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "DistProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockMovements_DistStockLots_LotId",
                        column: x => x.LotId,
                        principalTable: "DistStockLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockMovements_DistStorageLocations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "DistStorageLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockMovements_DistWarehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "DistWarehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistStockMovements_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DistBrands_ManufacturerId",
                table: "DistBrands",
                column: "ManufacturerId");

            migrationBuilder.CreateIndex(
                name: "IX_DistBrands_Name",
                table: "DistBrands",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistManufacturers_CounterpartyId",
                table: "DistManufacturers",
                column: "CounterpartyId");

            migrationBuilder.CreateIndex(
                name: "IX_DistManufacturers_Name",
                table: "DistManufacturers",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistPriceLists_Code",
                table: "DistPriceLists",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistProductCategories_ParentId_Name",
                table: "DistProductCategories",
                columns: new[] { "ParentId", "Name" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_DistProductPackages_Barcode",
                table: "DistProductPackages",
                column: "Barcode",
                unique: true,
                filter: "\"Barcode\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DistProductPackages_ProductId_Unit",
                table: "DistProductPackages",
                columns: new[] { "ProductId", "Unit" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistProductPrices_CreatedBy",
                table: "DistProductPrices",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_DistProductPrices_PriceListId_ProductId_ValidFrom",
                table: "DistProductPrices",
                columns: new[] { "PriceListId", "ProductId", "ValidFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_DistProductPrices_ProductId",
                table: "DistProductPrices",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_DistProducts_Barcode",
                table: "DistProducts",
                column: "Barcode",
                unique: true,
                filter: "\"Barcode\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DistProducts_BrandId",
                table: "DistProducts",
                column: "BrandId");

            migrationBuilder.CreateIndex(
                name: "IX_DistProducts_CategoryId",
                table: "DistProducts",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_DistProducts_ManufacturerId",
                table: "DistProducts",
                column: "ManufacturerId");

            migrationBuilder.CreateIndex(
                name: "IX_DistProducts_Sku",
                table: "DistProducts",
                column: "Sku",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistStockBalances_LocationId_LotId_State",
                table: "DistStockBalances",
                columns: new[] { "LocationId", "LotId", "State" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistStockBalances_LotId",
                table: "DistStockBalances",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockBalances_ProductId",
                table: "DistStockBalances",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockBalances_WarehouseId_ProductId",
                table: "DistStockBalances",
                columns: new[] { "WarehouseId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocumentLines_DocumentId",
                table: "DistStockDocumentLines",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocumentLines_LocationId",
                table: "DistStockDocumentLines",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocumentLines_LotId",
                table: "DistStockDocumentLines",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocumentLines_ProductId",
                table: "DistStockDocumentLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocumentLines_TargetLocationId",
                table: "DistStockDocumentLines",
                column: "TargetLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocuments_CorrectsDocumentId",
                table: "DistStockDocuments",
                column: "CorrectsDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocuments_CreatedBy_RequestKey",
                table: "DistStockDocuments",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocuments_Number",
                table: "DistStockDocuments",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocuments_PostedBy",
                table: "DistStockDocuments",
                column: "PostedBy");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocuments_Status_Date",
                table: "DistStockDocuments",
                columns: new[] { "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocuments_TargetWarehouseId",
                table: "DistStockDocuments",
                column: "TargetWarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockDocuments_WarehouseId",
                table: "DistStockDocuments",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockLots_ExpiryDate",
                table: "DistStockLots",
                column: "ExpiryDate");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockLots_ProductId_LotNumber_ExpiryDate",
                table: "DistStockLots",
                columns: new[] { "ProductId", "LotNumber", "ExpiryDate" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_DistStockLots_SupplierId",
                table: "DistStockLots",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockMovements_CreatedBy",
                table: "DistStockMovements",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockMovements_DocumentType_DocumentId",
                table: "DistStockMovements",
                columns: new[] { "DocumentType", "DocumentId" });

            migrationBuilder.CreateIndex(
                name: "IX_DistStockMovements_LocationId",
                table: "DistStockMovements",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockMovements_LotId",
                table: "DistStockMovements",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockMovements_ProductId",
                table: "DistStockMovements",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_DistStockMovements_WarehouseId_ProductId_CreatedAt",
                table: "DistStockMovements",
                columns: new[] { "WarehouseId", "ProductId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DistStorageLocations_WarehouseId_Code",
                table: "DistStorageLocations",
                columns: new[] { "WarehouseId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistStorageLocations_ZoneId",
                table: "DistStorageLocations",
                column: "ZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_DistWarehouses_BranchId",
                table: "DistWarehouses",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_DistWarehouses_Code",
                table: "DistWarehouses",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistWarehouseZones_WarehouseId_Code",
                table: "DistWarehouseZones",
                columns: new[] { "WarehouseId", "Code" },
                unique: true);
            // Неизменяемость: журнал движений и история цен только дополняются; проведённые складские документы
            // меняют лишь допустимый статус (сторно, приёмка перемещения), строки проведённых документов не меняются.
            migrationBuilder.Sql("""
                CREATE FUNCTION faiza_dist_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Table % is append-only', TG_TABLE_NAME; END $$;
                CREATE TRIGGER dist_movements_append_only BEFORE UPDATE OR DELETE ON "DistStockMovements" FOR EACH ROW EXECUTE FUNCTION faiza_dist_append_only();
                CREATE TRIGGER dist_prices_append_only BEFORE UPDATE OR DELETE ON "DistProductPrices" FOR EACH ROW EXECUTE FUNCTION faiza_dist_append_only();

                CREATE FUNCTION faiza_dist_stock_document_guard() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP = 'DELETE' THEN
                    IF OLD."Status" <> 'draft' THEN RAISE EXCEPTION 'Posted stock documents cannot be deleted'; END IF;
                    RETURN OLD;
                  END IF;
                  IF OLD."Status" = 'draft' THEN RETURN NEW; END IF;
                  IF (to_jsonb(NEW) - 'Status' - 'ReceivedAt' - 'ReceivedBy') IS DISTINCT FROM (to_jsonb(OLD) - 'Status' - 'ReceivedAt' - 'ReceivedBy') THEN
                    RAISE EXCEPTION 'Posted stock documents cannot be changed';
                  END IF;
                  IF NOT (
                       (OLD."Status" = 'in_transit' AND NEW."Status" = 'received' AND NEW."ReceivedAt" IS NOT NULL AND NEW."ReceivedBy" IS NOT NULL)
                    OR (OLD."Status" IN ('posted','in_transit','received') AND NEW."Status" = 'reversed' AND NEW."ReceivedAt" IS NOT DISTINCT FROM OLD."ReceivedAt" AND NEW."ReceivedBy" IS NOT DISTINCT FROM OLD."ReceivedBy")
                    OR (to_jsonb(NEW) = to_jsonb(OLD))
                  ) THEN
                    RAISE EXCEPTION 'Stock document status % cannot change to %', OLD."Status", NEW."Status";
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER dist_stock_document_guard BEFORE UPDATE OR DELETE ON "DistStockDocuments" FOR EACH ROW EXECUTE FUNCTION faiza_dist_stock_document_guard();

                CREATE FUNCTION faiza_dist_stock_line_guard() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE parent_status text;
                BEGIN
                  SELECT "Status" INTO parent_status FROM "DistStockDocuments" WHERE "Id" = CASE WHEN TG_OP = 'DELETE' THEN OLD."DocumentId" ELSE NEW."DocumentId" END;
                  IF parent_status IS DISTINCT FROM 'draft' THEN RAISE EXCEPTION 'Lines of a posted stock document cannot be changed'; END IF;
                  IF TG_OP = 'UPDATE' AND NEW."DocumentId" <> OLD."DocumentId" THEN RAISE EXCEPTION 'Lines cannot move between documents'; END IF;
                  IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER dist_stock_line_guard BEFORE INSERT OR UPDATE OR DELETE ON "DistStockDocumentLines" FOR EACH ROW EXECUTE FUNCTION faiza_dist_stock_line_guard();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER dist_stock_line_guard ON "DistStockDocumentLines"; DROP FUNCTION faiza_dist_stock_line_guard();
                DROP TRIGGER dist_stock_document_guard ON "DistStockDocuments"; DROP FUNCTION faiza_dist_stock_document_guard();
                DROP TRIGGER dist_prices_append_only ON "DistProductPrices"; DROP TRIGGER dist_movements_append_only ON "DistStockMovements"; DROP FUNCTION faiza_dist_append_only();
                """);
            migrationBuilder.DropTable(
                name: "DistPartnerProfiles");

            migrationBuilder.DropTable(
                name: "DistProductPackages");

            migrationBuilder.DropTable(
                name: "DistProductPrices");

            migrationBuilder.DropTable(
                name: "DistStockBalances");

            migrationBuilder.DropTable(
                name: "DistStockDocumentLines");

            migrationBuilder.DropTable(
                name: "DistStockMovements");

            migrationBuilder.DropTable(
                name: "DistPriceLists");

            migrationBuilder.DropTable(
                name: "DistStockDocuments");

            migrationBuilder.DropTable(
                name: "DistStockLots");

            migrationBuilder.DropTable(
                name: "DistStorageLocations");

            migrationBuilder.DropTable(
                name: "DistProducts");

            migrationBuilder.DropTable(
                name: "DistWarehouseZones");

            migrationBuilder.DropTable(
                name: "DistBrands");

            migrationBuilder.DropTable(
                name: "DistProductCategories");

            migrationBuilder.DropTable(
                name: "DistWarehouses");

            migrationBuilder.DropTable(
                name: "DistManufacturers");
        }
    }
}
