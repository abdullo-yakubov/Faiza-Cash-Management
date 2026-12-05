using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V10PartnerInteractions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DistPartnerInteractions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CounterpartyId = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Channel = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Result = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    NextActionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    NextAction = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    NextActionDoneAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RequestKey = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DistPartnerInteractions", x => x.Id);
                    table.CheckConstraint("CK_DistPartnerInteractions_Channel", "\"Channel\" IN ('call','visit','meeting','email','message')");
                    table.CheckConstraint("CK_DistPartnerInteractions_Next", "(\"NextActionDate\" IS NULL) = (\"NextAction\" IS NULL) AND (\"NextActionDate\" IS NULL OR \"NextActionDate\" >= \"Date\")");
                    table.ForeignKey(
                        name: "FK_DistPartnerInteractions_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DistPartnerInteractions_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DistPartnerInteractions_CounterpartyId_Date",
                table: "DistPartnerInteractions",
                columns: new[] { "CounterpartyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_DistPartnerInteractions_CreatedBy_RequestKey",
                table: "DistPartnerInteractions",
                columns: new[] { "CreatedBy", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DistPartnerInteractions_NextActionDate",
                table: "DistPartnerInteractions",
                column: "NextActionDate",
                filter: "\"NextActionDate\" IS NOT NULL AND \"NextActionDoneAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DistPartnerInteractions");
        }
    }
}
