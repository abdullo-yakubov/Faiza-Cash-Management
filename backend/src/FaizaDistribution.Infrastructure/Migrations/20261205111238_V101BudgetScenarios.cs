using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V101BudgetScenarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BudgetScenarios",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    InflowFactor = table.Column<decimal>(type: "numeric(6,4)", precision: 6, scale: 4, nullable: false),
                    OutflowFactor = table.Column<decimal>(type: "numeric(6,4)", precision: 6, scale: 4, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BudgetScenarios", x => x.Id);
                    table.CheckConstraint("CK_BudgetScenarios_Code", "\"Code\" ~ '^[a-z0-9_-]{1,30}$'");
                    table.CheckConstraint("CK_BudgetScenarios_Factors", "\"InflowFactor\" >= 0 AND \"InflowFactor\" <= 5 AND \"OutflowFactor\" >= 0 AND \"OutflowFactor\" <= 5");
                    table.ForeignKey(
                        name: "FK_BudgetScenarios_Users_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "BudgetScenarios",
                columns: new[] { "Id", "Active", "Code", "InflowFactor", "Name", "Note", "OutflowFactor", "UpdatedAt", "UpdatedBy" },
                values: new object[,]
                {
                    { 1L, true, "base", 1.0000m, "Базовый", "Плановые платежи и погашения долгов без изменений.", 1.0000m, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { 2L, true, "optimistic", 1.1000m, "Оптимистичный", "Поступления +10 %, расходы −5 %.", 0.9500m, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), null },
                    { 3L, true, "pessimistic", 0.8500m, "Пессимистичный", "Поступления −15 %, расходы +10 %.", 1.1000m, new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), null }
                });

            // Засеянные сценарии заняли Id 1–3: следующий созданный сценарий получает Id не меньше 100.
            migrationBuilder.Sql("ALTER TABLE \"BudgetScenarios\" ALTER COLUMN \"Id\" RESTART WITH 100;");

            migrationBuilder.CreateIndex(
                name: "IX_BudgetScenarios_Code",
                table: "BudgetScenarios",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BudgetScenarios_UpdatedBy",
                table: "BudgetScenarios",
                column: "UpdatedBy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BudgetScenarios");
        }
    }
}
