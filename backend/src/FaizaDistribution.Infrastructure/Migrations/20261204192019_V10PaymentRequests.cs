using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V10PaymentRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PaymentRequests",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BankAccountId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CounterpartyId = table.Column<long>(type: "bigint", nullable: true),
                    CategoryId = table.Column<long>(type: "bigint", nullable: true),
                    SettlementId = table.Column<long>(type: "bigint", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RequiredApprovals = table.Column<int>(type: "integer", nullable: false),
                    RejectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    BankTransactionId = table.Column<long>(type: "bigint", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    PostingKey = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PostedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentRequests", x => x.Id);
                    table.CheckConstraint("CK_PaymentRequests_Amount", "\"Amount\" > 0 AND \"RequiredApprovals\" BETWEEN 0 AND 3");
                    table.CheckConstraint("CK_PaymentRequests_Kind", "\"Kind\" IN ('payment','fee')");
                    table.CheckConstraint("CK_PaymentRequests_Posted", "(\"Status\" = 'posted') = (\"BankTransactionId\" IS NOT NULL)");
                    table.CheckConstraint("CK_PaymentRequests_Status", "\"Status\" IN ('draft','pending_approval','approved','rejected','posted','cancelled')");
                    table.ForeignKey(
                        name: "FK_PaymentRequests_BankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "BankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRequests_BankTransactions_BankTransactionId",
                        column: x => x.BankTransactionId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRequests_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRequests_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRequests_Settlements_SettlementId",
                        column: x => x.SettlementId,
                        principalTable: "Settlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRequests_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentRequestDecisions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PaymentRequestId = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentRequestDecisions", x => x.Id);
                    table.CheckConstraint("CK_PaymentRequestDecisions_Action", "\"Action\" IN ('submitted','approved_level','approved','rejected','cancelled','posted')");
                    table.ForeignKey(
                        name: "FK_PaymentRequestDecisions_PaymentRequests_PaymentRequestId",
                        column: x => x.PaymentRequestId,
                        principalTable: "PaymentRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRequestDecisions_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequestDecisions_ActorId",
                table: "PaymentRequestDecisions",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequestDecisions_PaymentRequestId_Id",
                table: "PaymentRequestDecisions",
                columns: new[] { "PaymentRequestId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequests_BankAccountId",
                table: "PaymentRequests",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequests_BankTransactionId",
                table: "PaymentRequests",
                column: "BankTransactionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequests_CategoryId",
                table: "PaymentRequests",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequests_CounterpartyId",
                table: "PaymentRequests",
                column: "CounterpartyId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequests_CreatedBy_RequestKey",
                table: "PaymentRequests",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequests_Number",
                table: "PaymentRequests",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequests_SettlementId",
                table: "PaymentRequests",
                column: "SettlementId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRequests_Status_Date",
                table: "PaymentRequests",
                columns: new[] { "Status", "Date" });
            // История решений по заявкам на платёж только дополняется.
            migrationBuilder.Sql("CREATE TRIGGER payment_request_decisions_append_only BEFORE UPDATE OR DELETE ON \"PaymentRequestDecisions\" FOR EACH ROW EXECUTE FUNCTION faiza_dist_append_only();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER payment_request_decisions_append_only ON \"PaymentRequestDecisions\";");
            migrationBuilder.DropTable(
                name: "PaymentRequestDecisions");

            migrationBuilder.DropTable(
                name: "PaymentRequests");
        }
    }
}
