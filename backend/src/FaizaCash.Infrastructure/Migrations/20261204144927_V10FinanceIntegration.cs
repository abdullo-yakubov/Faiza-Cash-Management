using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V10FinanceIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "SourceDocumentId",
                table: "Settlements",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceDocumentType",
                table: "Settlements",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceModule",
                table: "Settlements",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RequiredApprovals",
                table: "Operations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ApprovalLimits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Scope = table.Column<string>(type: "text", nullable: false),
                    Role = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    BranchId = table.Column<long>(type: "bigint", nullable: true),
                    CategoryId = table.Column<long>(type: "bigint", nullable: true),
                    Threshold = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Levels = table.Column<int>(type: "integer", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApprovalLimits", x => x.Id);
                    table.CheckConstraint("CK_ApprovalLimits_Kind", "\"Kind\" IN ('requirement','authority') AND \"Scope\" IN ('role','user','branch','category') AND \"Levels\" BETWEEN 1 AND 3 AND \"Threshold\" >= 0");
                    table.ForeignKey(
                        name: "FK_ApprovalLimits_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ApprovalLimits_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ApprovalLimits_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Banks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Bic = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Banks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Budgets",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BranchId = table.Column<long>(type: "bigint", nullable: true),
                    CategoryId = table.Column<long>(type: "bigint", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Budgets", x => x.Id);
                    table.CheckConstraint("CK_Budgets_Values", "\"Amount\" >= 0 AND extract(day from \"Month\") = 1");
                    table.ForeignKey(
                        name: "FK_Budgets_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Budgets_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IntegrationExchanges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    System = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    EntityType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ExternalId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    EntityId = table.Column<long>(type: "bigint", nullable: true),
                    PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationExchanges", x => x.Id);
                    table.CheckConstraint("CK_IntegrationExchanges_Status", "\"Status\" IN ('applied','conflict','rejected')");
                });

            migrationBuilder.CreateTable(
                name: "PlannedPayments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Direction = table.Column<string>(type: "text", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    BranchId = table.Column<long>(type: "bigint", nullable: true),
                    CategoryId = table.Column<long>(type: "bigint", nullable: true),
                    CounterpartyId = table.Column<long>(type: "bigint", nullable: true),
                    SettlementId = table.Column<long>(type: "bigint", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlannedPayments", x => x.Id);
                    table.CheckConstraint("CK_PlannedPayments_Values", "\"Direction\" IN ('inflow','outflow') AND \"Status\" IN ('planned','done','cancelled') AND \"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_PlannedPayments_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlannedPayments_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlannedPayments_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlannedPayments_Settlements_SettlementId",
                        column: x => x.SettlementId,
                        principalTable: "Settlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BankAccounts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BankId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Number = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    CurrencyId = table.Column<short>(type: "smallint", nullable: false),
                    BranchId = table.Column<long>(type: "bigint", nullable: false),
                    OpeningBalance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    OpeningDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankAccounts", x => x.Id);
                    table.CheckConstraint("CK_BankAccounts_Opening", "\"OpeningBalance\" >= 0 AND \"OpeningBalance\" <= 9999999999999999.99");
                    table.ForeignKey(
                        name: "FK_BankAccounts_Banks_BankId",
                        column: x => x.BankId,
                        principalTable: "Banks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankAccounts_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankAccounts_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankAccounts_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BankStatementImports",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BankAccountId = table.Column<long>(type: "bigint", nullable: false),
                    FileName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    FileHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PeriodFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    PeriodTo = table.Column<DateOnly>(type: "date", nullable: true),
                    ClosingBalance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    LineCount = table.Column<int>(type: "integer", nullable: false),
                    DuplicateCount = table.Column<int>(type: "integer", nullable: false),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankStatementImports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BankStatementImports_BankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "BankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BankTransactions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BankAccountId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CounterpartyId = table.Column<long>(type: "bigint", nullable: true),
                    CategoryId = table.Column<long>(type: "bigint", nullable: true),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    PostingSeq = table.Column<long>(type: "bigint", nullable: false),
                    BankTransferId = table.Column<long>(type: "bigint", nullable: true),
                    CashBankMovementId = table.Column<long>(type: "bigint", nullable: true),
                    CashTransitId = table.Column<long>(type: "bigint", nullable: true),
                    ReversalOfId = table.Column<long>(type: "bigint", nullable: true),
                    ReversalId = table.Column<long>(type: "bigint", nullable: true),
                    ReversalReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankTransactions", x => x.Id);
                    table.CheckConstraint("CK_BankTransactions_Amount", "\"Amount\" > 0 AND \"Amount\" <= 9999999999999999.99");
                    table.CheckConstraint("CK_BankTransactions_Kind", "\"Kind\" IN ('receipt','payment','fee','transfer_in','transfer_out','cash_deposit','cash_withdrawal','collection_in','reversal')");
                    table.CheckConstraint("CK_BankTransactions_KindType", "(\"Kind\" IN ('receipt','transfer_in','cash_deposit','collection_in') AND \"Type\"='income') OR (\"Kind\" IN ('payment','fee','transfer_out','cash_withdrawal') AND \"Type\"='expense') OR \"Kind\"='reversal'");
                    table.CheckConstraint("CK_BankTransactions_Reversal", "(\"Kind\"='reversal') = (\"ReversalOfId\" IS NOT NULL) AND (\"ReversalOfId\" IS NULL OR nullif(btrim(\"ReversalReason\"),'') IS NOT NULL)");
                    table.CheckConstraint("CK_BankTransactions_Type", "\"Type\" IN ('income','expense')");
                    table.ForeignKey(
                        name: "FK_BankTransactions_BankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "BankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankTransactions_BankTransactions_ReversalId",
                        column: x => x.ReversalId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankTransactions_BankTransactions_ReversalOfId",
                        column: x => x.ReversalOfId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankTransactions_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankTransactions_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankTransactions_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BankStatementLines",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ImportId = table.Column<long>(type: "bigint", nullable: false),
                    BankAccountId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CounterpartyName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    BankTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    MatchedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    MatchedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankStatementLines", x => x.Id);
                    table.CheckConstraint("CK_BankStatementLines_Status", "\"Status\" IN ('unmatched','matched','ignored') AND ((\"Status\"='matched') = (\"BankTransactionId\" IS NOT NULL))");
                    table.CheckConstraint("CK_BankStatementLines_Values", "\"Type\" IN ('income','expense') AND \"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_BankStatementLines_BankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "BankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankStatementLines_BankStatementImports_ImportId",
                        column: x => x.ImportId,
                        principalTable: "BankStatementImports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankStatementLines_BankTransactions_BankTransactionId",
                        column: x => x.BankTransactionId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BankTransfers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SourceAccountId = table.Column<long>(type: "bigint", nullable: false),
                    TargetAccountId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TargetAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SourceTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    TargetTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankTransfers", x => x.Id);
                    table.CheckConstraint("CK_BankTransfers_Values", "\"SourceAccountId\" <> \"TargetAccountId\" AND \"Amount\" > 0 AND \"TargetAmount\" > 0 AND (\"Rate\" IS NULL OR \"Rate\" > 0)");
                    table.ForeignKey(
                        name: "FK_BankTransfers_BankAccounts_SourceAccountId",
                        column: x => x.SourceAccountId,
                        principalTable: "BankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankTransfers_BankAccounts_TargetAccountId",
                        column: x => x.TargetAccountId,
                        principalTable: "BankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankTransfers_BankTransactions_SourceTransactionId",
                        column: x => x.SourceTransactionId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankTransfers_BankTransactions_TargetTransactionId",
                        column: x => x.TargetTransactionId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CashBankMovements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Direction = table.Column<string>(type: "text", nullable: false),
                    CashboxId = table.Column<long>(type: "bigint", nullable: false),
                    BankAccountId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    OperationId = table.Column<long>(type: "bigint", nullable: true),
                    BankTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashBankMovements", x => x.Id);
                    table.CheckConstraint("CK_CashBankMovements_Values", "\"Direction\" IN ('deposit','withdrawal') AND \"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_CashBankMovements_BankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "BankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashBankMovements_BankTransactions_BankTransactionId",
                        column: x => x.BankTransactionId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashBankMovements_Cashboxes_CashboxId",
                        column: x => x.CashboxId,
                        principalTable: "Cashboxes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashBankMovements_Operations_OperationId",
                        column: x => x.OperationId,
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CashTransits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    SourceCashboxId = table.Column<long>(type: "bigint", nullable: false),
                    TargetCashboxId = table.Column<long>(type: "bigint", nullable: true),
                    TargetBankAccountId = table.Column<long>(type: "bigint", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ReceivedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    ShortageAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CourierId = table.Column<Guid>(type: "uuid", nullable: false),
                    DispatchDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ReceiveDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DispatchOperationId = table.Column<long>(type: "bigint", nullable: true),
                    ReceiveOperationId = table.Column<long>(type: "bigint", nullable: true),
                    ReceiveBankTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    ReturnOperationId = table.Column<long>(type: "bigint", nullable: true),
                    DiscrepancyNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ResolutionNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReceivedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolvedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashTransits", x => x.Id);
                    table.CheckConstraint("CK_CashTransits_Amounts", "\"Amount\" > 0 AND (\"Status\" IN ('in_transit','returned') AND \"ReceivedAmount\" IS NULL AND \"ShortageAmount\" IS NULL OR \"Status\" IN ('received','discrepancy','resolved') AND \"ReceivedAmount\" > 0 AND \"ReceivedAmount\" + coalesce(\"ShortageAmount\",0) = \"Amount\")");
                    table.CheckConstraint("CK_CashTransits_Status", "\"Status\" IN ('in_transit','received','discrepancy','resolved','returned')");
                    table.CheckConstraint("CK_CashTransits_Target", "(\"Kind\"='cash_to_cash' AND \"TargetCashboxId\" IS NOT NULL AND \"TargetBankAccountId\" IS NULL AND \"TargetCashboxId\" <> \"SourceCashboxId\") OR (\"Kind\"='collection' AND \"TargetBankAccountId\" IS NOT NULL AND \"TargetCashboxId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_CashTransits_BankAccounts_TargetBankAccountId",
                        column: x => x.TargetBankAccountId,
                        principalTable: "BankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashTransits_BankTransactions_ReceiveBankTransactionId",
                        column: x => x.ReceiveBankTransactionId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashTransits_Cashboxes_SourceCashboxId",
                        column: x => x.SourceCashboxId,
                        principalTable: "Cashboxes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashTransits_Cashboxes_TargetCashboxId",
                        column: x => x.TargetCashboxId,
                        principalTable: "Cashboxes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashTransits_Operations_DispatchOperationId",
                        column: x => x.DispatchOperationId,
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashTransits_Operations_ReceiveOperationId",
                        column: x => x.ReceiveOperationId,
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashTransits_Operations_ReturnOperationId",
                        column: x => x.ReturnOperationId,
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashTransits_Users_CourierId",
                        column: x => x.CourierId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_SourceModule_SourceDocumentType_SourceDocumentId",
                table: "Settlements",
                columns: new[] { "SourceModule", "SourceDocumentType", "SourceDocumentId" },
                unique: true,
                filter: "\"SourceModule\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Operations_RequiredApprovals",
                table: "Operations",
                sql: "\"RequiredApprovals\" BETWEEN 0 AND 3");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalLimits_BranchId",
                table: "ApprovalLimits",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalLimits_CategoryId",
                table: "ApprovalLimits",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalLimits_Kind_Active",
                table: "ApprovalLimits",
                columns: new[] { "Kind", "Active" });

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalLimits_UserId",
                table: "ApprovalLimits",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_BankId_Number",
                table: "BankAccounts",
                columns: new[] { "BankId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_BranchId",
                table: "BankAccounts",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_CreatedBy",
                table: "BankAccounts",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_CurrencyId",
                table: "BankAccounts",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_Banks_Name",
                table: "Banks",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankStatementImports_BankAccountId",
                table: "BankStatementImports",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_BankStatementImports_CreatedBy_RequestKey",
                table: "BankStatementImports",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankStatementLines_BankAccountId_Hash",
                table: "BankStatementLines",
                columns: new[] { "BankAccountId", "Hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankStatementLines_BankTransactionId",
                table: "BankStatementLines",
                column: "BankTransactionId",
                unique: true,
                filter: "\"BankTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BankStatementLines_ImportId",
                table: "BankStatementLines",
                column: "ImportId");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_BankAccountId_Date",
                table: "BankTransactions",
                columns: new[] { "BankAccountId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_BankAccountId_PostingSeq",
                table: "BankTransactions",
                columns: new[] { "BankAccountId", "PostingSeq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_CategoryId",
                table: "BankTransactions",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_CounterpartyId",
                table: "BankTransactions",
                column: "CounterpartyId");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_CreatedBy_RequestKey",
                table: "BankTransactions",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_Number",
                table: "BankTransactions",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_ReversalId",
                table: "BankTransactions",
                column: "ReversalId");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_ReversalOfId",
                table: "BankTransactions",
                column: "ReversalOfId",
                unique: true,
                filter: "\"ReversalOfId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransfers_CreatedBy_RequestKey",
                table: "BankTransfers",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankTransfers_Number",
                table: "BankTransfers",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankTransfers_SourceAccountId",
                table: "BankTransfers",
                column: "SourceAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransfers_SourceTransactionId",
                table: "BankTransfers",
                column: "SourceTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransfers_TargetAccountId",
                table: "BankTransfers",
                column: "TargetAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransfers_TargetTransactionId",
                table: "BankTransfers",
                column: "TargetTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_BranchId_CategoryId_Month",
                table: "Budgets",
                columns: new[] { "BranchId", "CategoryId", "Month" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_CategoryId",
                table: "Budgets",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_CashBankMovements_BankAccountId",
                table: "CashBankMovements",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_CashBankMovements_BankTransactionId",
                table: "CashBankMovements",
                column: "BankTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_CashBankMovements_CashboxId",
                table: "CashBankMovements",
                column: "CashboxId");

            migrationBuilder.CreateIndex(
                name: "IX_CashBankMovements_CreatedBy_RequestKey",
                table: "CashBankMovements",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CashBankMovements_Number",
                table: "CashBankMovements",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CashBankMovements_OperationId",
                table: "CashBankMovements",
                column: "OperationId",
                unique: true,
                filter: "\"OperationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_CourierId",
                table: "CashTransits",
                column: "CourierId");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_CreatedBy_RequestKey",
                table: "CashTransits",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_DispatchOperationId",
                table: "CashTransits",
                column: "DispatchOperationId");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_Number",
                table: "CashTransits",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_ReceiveBankTransactionId",
                table: "CashTransits",
                column: "ReceiveBankTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_ReceiveOperationId",
                table: "CashTransits",
                column: "ReceiveOperationId");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_ReturnOperationId",
                table: "CashTransits",
                column: "ReturnOperationId");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_SourceCashboxId",
                table: "CashTransits",
                column: "SourceCashboxId");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_Status",
                table: "CashTransits",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_TargetBankAccountId",
                table: "CashTransits",
                column: "TargetBankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_CashTransits_TargetCashboxId",
                table: "CashTransits",
                column: "TargetCashboxId");

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationExchanges_System_EntityType_ExternalId",
                table: "IntegrationExchanges",
                columns: new[] { "System", "EntityType", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlannedPayments_BranchId",
                table: "PlannedPayments",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_PlannedPayments_CategoryId",
                table: "PlannedPayments",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_PlannedPayments_CounterpartyId",
                table: "PlannedPayments",
                column: "CounterpartyId");

            migrationBuilder.CreateIndex(
                name: "IX_PlannedPayments_CreatedBy_RequestKey",
                table: "PlannedPayments",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlannedPayments_SettlementId",
                table: "PlannedPayments",
                column: "SettlementId");

            migrationBuilder.CreateIndex(
                name: "IX_PlannedPayments_Status_Date",
                table: "PlannedPayments",
                columns: new[] { "Status", "Date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApprovalLimits");

            migrationBuilder.DropTable(
                name: "BankStatementLines");

            migrationBuilder.DropTable(
                name: "BankTransfers");

            migrationBuilder.DropTable(
                name: "Budgets");

            migrationBuilder.DropTable(
                name: "CashBankMovements");

            migrationBuilder.DropTable(
                name: "CashTransits");

            migrationBuilder.DropTable(
                name: "IntegrationExchanges");

            migrationBuilder.DropTable(
                name: "PlannedPayments");

            migrationBuilder.DropTable(
                name: "BankStatementImports");

            migrationBuilder.DropTable(
                name: "BankTransactions");

            migrationBuilder.DropTable(
                name: "BankAccounts");

            migrationBuilder.DropTable(
                name: "Banks");

            migrationBuilder.DropIndex(
                name: "IX_Settlements_SourceModule_SourceDocumentType_SourceDocumentId",
                table: "Settlements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Operations_RequiredApprovals",
                table: "Operations");

            migrationBuilder.DropColumn(
                name: "SourceDocumentId",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "SourceDocumentType",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "SourceModule",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "RequiredApprovals",
                table: "Operations");
        }
    }
}
