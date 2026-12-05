using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V1011IntegrationOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IntegrationEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OperationId = table.Column<long>(type: "bigint", nullable: false),
                    CashboxId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    Sequence = table.Column<long>(type: "bigint", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationEvents", x => x.Id);
                    table.CheckConstraint("CK_IntegrationEvents_Type", "\"Type\" IN ('payment.posted','payment.reversed')");
                    table.ForeignKey(
                        name: "FK_IntegrationEvents_Operations_OperationId",
                        column: x => x.OperationId,
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationEvents_EventId",
                table: "IntegrationEvents",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationEvents_OperationId",
                table: "IntegrationEvents",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationEvents_Sequence",
                table: "IntegrationEvents",
                column: "Sequence",
                unique: true);

            // D-102: событие создаётся триггером в транзакции проведения (атомарно с документом, при любом пути проведения:
            // ПКО/РКО, сторно, межкассовый перевод, финансовые сервисы). Sequence присваивает публикатор после фиксации.
            migrationBuilder.Sql("""
                CREATE SEQUENCE "IntegrationEventSequence" AS bigint START 1;

                CREATE FUNCTION faiza_integration_event() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Status" = 'posted' AND (TG_OP = 'INSERT' OR OLD."Status" IS DISTINCT FROM 'posted') THEN
                    INSERT INTO "IntegrationEvents" ("Version", "Type", "OperationId", "CashboxId")
                    VALUES (1, CASE WHEN NEW."IsReversal" THEN 'payment.reversed' ELSE 'payment.posted' END, NEW."Id", NEW."CashboxId")
                    ON CONFLICT ("OperationId") DO NOTHING;
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER operations_integration_event AFTER INSERT OR UPDATE OF "Status" ON "Operations"
                  FOR EACH ROW EXECUTE FUNCTION faiza_integration_event();

                -- Событие неизменяемо; единственный допустимый переход — однократная публикация (Sequence: NULL -> значение).
                CREATE FUNCTION faiza_integration_event_immutable() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Integration events cannot be deleted'; END IF;
                  IF OLD."Sequence" IS NOT NULL OR NEW."Sequence" IS NULL
                     OR (to_jsonb(NEW) - 'Sequence' - 'PublishedAt') IS DISTINCT FROM (to_jsonb(OLD) - 'Sequence' - 'PublishedAt') THEN
                    RAISE EXCEPTION 'Integration events are immutable';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER integration_event_immutable BEFORE UPDATE OR DELETE ON "IntegrationEvents"
                  FOR EACH ROW EXECUTE FUNCTION faiza_integration_event_immutable();

                -- Уже проведённые документы публикуются сразу в порядке Id (все они зафиксированы до миграции).
                INSERT INTO "IntegrationEvents" ("Version", "Type", "OperationId", "CashboxId", "CreatedAt")
                SELECT 1, CASE WHEN o."IsReversal" THEN 'payment.reversed' ELSE 'payment.posted' END, o."Id", o."CashboxId", o."PostedAt"
                FROM "Operations" o WHERE o."Status" = 'posted' ORDER BY o."Id";
                UPDATE "IntegrationEvents" e SET "Sequence" = r.rn, "PublishedAt" = now()
                FROM (SELECT "Id", row_number() OVER (ORDER BY "Id") AS rn FROM "IntegrationEvents") r WHERE e."Id" = r."Id";
                SELECT setval('"IntegrationEventSequence"', COALESCE((SELECT max("Sequence") FROM "IntegrationEvents"), 0) + 1, false);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER operations_integration_event ON "Operations"; DROP FUNCTION faiza_integration_event();
                DROP TRIGGER integration_event_immutable ON "IntegrationEvents"; DROP FUNCTION faiza_integration_event_immutable();
                DROP SEQUENCE "IntegrationEventSequence";
                """);
            migrationBuilder.DropTable(
                name: "IntegrationEvents");
        }
    }
}
