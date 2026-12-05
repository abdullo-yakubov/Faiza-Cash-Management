using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FinanceControls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Transfers_RequestKey",
                table: "Transfers");

            migrationBuilder.DropIndex(
                name: "IX_RepresentativeReceipts_RequestKey",
                table: "RepresentativeReceipts");

            migrationBuilder.AddColumn<string>(
                name: "ClosingNote",
                table: "Shifts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BranchId",
                table: "Settlements",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "Settlements",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                table: "Settlements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledBy",
                table: "Settlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedBy",
                table: "Settlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RequestKey",
                table: "Settlements",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            migrationBuilder.AddColumn<Guid>(
                name: "ResponsibleId",
                table: "Settlements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "RepresentativeReceipts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAt",
                table: "RepresentativeReceipts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelledBy",
                table: "RepresentativeReceipts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_CreatedBy_RequestKey",
                table: "Transfers",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_BranchId",
                table: "Settlements",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_CancelledBy",
                table: "Settlements",
                column: "CancelledBy");

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_CreatedBy_RequestKey",
                table: "Settlements",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_ResponsibleId",
                table: "Settlements",
                column: "ResponsibleId");

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_Status_DueDate",
                table: "Settlements",
                columns: new[] { "Status", "DueDate" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Settlements_Status",
                table: "Settlements",
                sql: "\"Status\" IN ('open','partially_paid','paid','cancelled') AND (\"Status\" <> 'cancelled' OR (\"PaidAmount\" = 0 AND \"CancelledAt\" IS NOT NULL))");

            migrationBuilder.CreateIndex(
                name: "IX_RepresentativeReceipts_CancelledBy",
                table: "RepresentativeReceipts",
                column: "CancelledBy");

            migrationBuilder.CreateIndex(
                name: "IX_RepresentativeReceipts_CreatedBy_RequestKey",
                table: "RepresentativeReceipts",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_RepresentativeReceipts_Users_CancelledBy",
                table: "RepresentativeReceipts",
                column: "CancelledBy",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Settlements_Branches_BranchId",
                table: "Settlements",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Settlements_Users_CancelledBy",
                table: "Settlements",
                column: "CancelledBy",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Settlements_Users_CreatedBy",
                table: "Settlements",
                column: "CreatedBy",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Settlements_Users_ResponsibleId",
                table: "Settlements",
                column: "ResponsibleId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RepresentativeReceipts_Users_CancelledBy",
                table: "RepresentativeReceipts");

            migrationBuilder.DropForeignKey(
                name: "FK_Settlements_Branches_BranchId",
                table: "Settlements");

            migrationBuilder.DropForeignKey(
                name: "FK_Settlements_Users_CancelledBy",
                table: "Settlements");

            migrationBuilder.DropForeignKey(
                name: "FK_Settlements_Users_CreatedBy",
                table: "Settlements");

            migrationBuilder.DropForeignKey(
                name: "FK_Settlements_Users_ResponsibleId",
                table: "Settlements");

            migrationBuilder.DropIndex(
                name: "IX_Transfers_CreatedBy_RequestKey",
                table: "Transfers");

            migrationBuilder.DropIndex(
                name: "IX_Settlements_BranchId",
                table: "Settlements");

            migrationBuilder.DropIndex(
                name: "IX_Settlements_CancelledBy",
                table: "Settlements");

            migrationBuilder.DropIndex(
                name: "IX_Settlements_CreatedBy_RequestKey",
                table: "Settlements");

            migrationBuilder.DropIndex(
                name: "IX_Settlements_ResponsibleId",
                table: "Settlements");

            migrationBuilder.DropIndex(
                name: "IX_Settlements_Status_DueDate",
                table: "Settlements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Settlements_Status",
                table: "Settlements");

            migrationBuilder.DropIndex(
                name: "IX_RepresentativeReceipts_CancelledBy",
                table: "RepresentativeReceipts");

            migrationBuilder.DropIndex(
                name: "IX_RepresentativeReceipts_CreatedBy_RequestKey",
                table: "RepresentativeReceipts");

            migrationBuilder.DropColumn(
                name: "ClosingNote",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "BranchId",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "CancelledBy",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "RequestKey",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "ResponsibleId",
                table: "Settlements");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "RepresentativeReceipts");

            migrationBuilder.DropColumn(
                name: "CancelledAt",
                table: "RepresentativeReceipts");

            migrationBuilder.DropColumn(
                name: "CancelledBy",
                table: "RepresentativeReceipts");

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_RequestKey",
                table: "Transfers",
                column: "RequestKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RepresentativeReceipts_RequestKey",
                table: "RepresentativeReceipts",
                column: "RequestKey",
                unique: true);
        }
    }
}
