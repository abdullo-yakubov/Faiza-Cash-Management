using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReceiptCashDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "OperationId",
                table: "RepresentativeReceipts",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RepresentativeReceipts_CashboxId",
                table: "RepresentativeReceipts",
                column: "CashboxId");

            migrationBuilder.CreateIndex(
                name: "IX_RepresentativeReceipts_OperationId",
                table: "RepresentativeReceipts",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RepresentativeReceipts_RepresentativeId",
                table: "RepresentativeReceipts",
                column: "RepresentativeId");

            migrationBuilder.AddForeignKey(
                name: "FK_RepresentativeReceipts_Cashboxes_CashboxId",
                table: "RepresentativeReceipts",
                column: "CashboxId",
                principalTable: "Cashboxes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RepresentativeReceipts_Operations_OperationId",
                table: "RepresentativeReceipts",
                column: "OperationId",
                principalTable: "Operations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RepresentativeReceipts_Users_RepresentativeId",
                table: "RepresentativeReceipts",
                column: "RepresentativeId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RepresentativeReceipts_Cashboxes_CashboxId",
                table: "RepresentativeReceipts");

            migrationBuilder.DropForeignKey(
                name: "FK_RepresentativeReceipts_Operations_OperationId",
                table: "RepresentativeReceipts");

            migrationBuilder.DropForeignKey(
                name: "FK_RepresentativeReceipts_Users_RepresentativeId",
                table: "RepresentativeReceipts");

            migrationBuilder.DropIndex(
                name: "IX_RepresentativeReceipts_CashboxId",
                table: "RepresentativeReceipts");

            migrationBuilder.DropIndex(
                name: "IX_RepresentativeReceipts_OperationId",
                table: "RepresentativeReceipts");

            migrationBuilder.DropIndex(
                name: "IX_RepresentativeReceipts_RepresentativeId",
                table: "RepresentativeReceipts");

            migrationBuilder.DropColumn(
                name: "OperationId",
                table: "RepresentativeReceipts");
        }
    }
}
