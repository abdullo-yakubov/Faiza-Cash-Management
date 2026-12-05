using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FaizaDistribution.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class V81SecurityApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Operations_PostingMetadata",
                table: "Operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Operations_Status",
                table: "Operations");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Users",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmployeeCode",
                table: "Users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Number",
                table: "Transfers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DifferenceReviewNote",
                table: "Shifts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DifferenceReviewedAt",
                table: "Shifts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DifferenceReviewedBy",
                table: "Shifts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DifferenceStatus",
                table: "Shifts",
                type: "text",
                nullable: false,
                defaultValue: "none");

            migrationBuilder.AddColumn<string>(
                name: "Number",
                table: "Shifts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SessionId",
                table: "RefreshTokens",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ApprovalThreshold",
                table: "Organizations",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IdleLockMinutes",
                table: "Organizations",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<int>(
                name: "SessionAbsoluteHours",
                table: "Organizations",
                type: "integer",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "Operations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedBy",
                table: "Operations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "Operations",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequiresApproval",
                table: "Operations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedAt",
                table: "Operations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Basis",
                table: "Openings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "Cashboxes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResponsibleUserId",
                table: "Cashboxes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BranchId",
                table: "AuditEvents",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CashboxId",
                table: "AuditEvents",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorrelationId",
                table: "AuditEvents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IpAddress",
                table: "AuditEvents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "AuditEvents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Result",
                table: "AuditEvents",
                type: "text",
                nullable: false,
                defaultValue: "success");

            migrationBuilder.AddColumn<Guid>(
                name: "SessionId",
                table: "AuditEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ShiftId",
                table: "AuditEvents",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserAgent",
                table: "AuditEvents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserRole",
                table: "AuditEvents",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Approvals",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OperationId = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Approvals", x => x.Id);
                    table.CheckConstraint("CK_OperationApprovals_Action", "\"Action\" IN ('submitted','approved','rejected')");
                    table.ForeignKey(
                        name: "FK_Approvals_Operations_OperationId",
                        column: x => x.OperationId,
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Approvals_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AuditSeals",
                columns: table => new
                {
                    Seq = table.Column<long>(type: "bigint", nullable: false),
                    EventId = table.Column<long>(type: "bigint", nullable: false),
                    PrevHash = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "text", nullable: false),
                    SealedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditSeals", x => x.Seq);
                    table.ForeignKey(
                        name: "FK_AuditSeals_AuditEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "AuditEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NumberSequences",
                columns: table => new
                {
                    Scope = table.Column<string>(type: "text", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    LastNumber = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NumberSequences", x => new { x.Scope, x.Year });
                });

            migrationBuilder.CreateTable(
                name: "Sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastActivityAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AbsoluteExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LockedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UnlockFailures = table.Column<int>(type: "integer", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevokeReason = table.Column<string>(type: "text", nullable: true),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UserAgent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    DeviceHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sessions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true,
                filter: "\"Email\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Users_EmployeeCode",
                table: "Users",
                column: "EmployeeCode",
                unique: true,
                filter: "\"EmployeeCode\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_Number",
                table: "Transfers",
                column: "Number",
                unique: true,
                filter: "\"Number\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_DifferenceReviewedBy",
                table: "Shifts",
                column: "DifferenceReviewedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_Number",
                table: "Shifts",
                column: "Number",
                unique: true,
                filter: "\"Number\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CashShifts_DifferenceStatus",
                table: "Shifts",
                sql: "\"DifferenceStatus\" IN ('none','pending','approved','rejected')");

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_SessionId",
                table: "RefreshTokens",
                column: "SessionId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Organizations_Session",
                table: "Organizations",
                sql: "\"IdleLockMinutes\" BETWEEN 1 AND 60 AND \"SessionAbsoluteHours\" BETWEEN 1 AND 24 AND (\"ApprovalThreshold\" IS NULL OR \"ApprovalThreshold\" > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Operations_Approval",
                table: "Operations",
                sql: "\"Status\" NOT IN ('approved') OR (\"ApprovedBy\" IS NOT NULL AND \"ApprovedBy\" <> \"CreatedBy\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Operations_PostingMetadata",
                table: "Operations",
                sql: "(\"Status\"<>'posted' AND \"DocumentNumber\" IS NULL AND \"PostingSeq\" IS NULL AND \"PostedAt\" IS NULL AND \"PostedBy\" IS NULL) OR (\"Status\"='posted' AND \"DocumentNumber\" IS NOT NULL AND \"PostingSeq\" IS NOT NULL AND \"PostedAt\" IS NOT NULL AND \"PostedBy\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Operations_Status",
                table: "Operations",
                sql: "\"Status\" IN ('draft','pending_approval','approved','rejected','posted')");

            migrationBuilder.CreateIndex(
                name: "IX_Cashboxes_ResponsibleUserId",
                table: "Cashboxes",
                column: "ResponsibleUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_Action",
                table: "AuditEvents",
                column: "Action");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_CashboxId",
                table: "AuditEvents",
                column: "CashboxId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_Entity_EntityId",
                table: "AuditEvents",
                columns: new[] { "Entity", "EntityId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditEvents_Result",
                table: "AuditEvents",
                sql: "\"Result\" IN ('success','denied','failed')");

            migrationBuilder.CreateIndex(
                name: "IX_Approvals_ActorId",
                table: "Approvals",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_Approvals_OperationId",
                table: "Approvals",
                column: "OperationId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditSeals_EventId",
                table: "AuditSeals",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_UserId_RevokedAt",
                table: "Sessions",
                columns: new[] { "UserId", "RevokedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Cashboxes_Users_ResponsibleUserId",
                table: "Cashboxes",
                column: "ResponsibleUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RefreshTokens_Sessions_SessionId",
                table: "RefreshTokens",
                column: "SessionId",
                principalTable: "Sessions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Shifts_Users_DifferenceReviewedBy",
                table: "Shifts",
                column: "DifferenceReviewedBy",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Существующие данные получают коды и номера. Номера проведённых документов не меняются.
            migrationBuilder.Sql("""
                UPDATE "Users" u SET "EmployeeCode" = 'EMP-' || lpad(x.n::text, 6, '0')
                FROM (SELECT "Id", row_number() OVER (ORDER BY "Login") AS n FROM "Users") x WHERE x."Id" = u."Id";
                INSERT INTO "NumberSequences" ("Scope","Year","LastNumber") SELECT 'employee', 0, count(*) FROM "Users" HAVING count(*) > 0;
                UPDATE "Users" u SET "Email" = lower(u."Login") WHERE u."Login" ~ '^[^@\s]+@[^@\s]+\.[^@\s]+$';

                UPDATE "Shifts" s SET "Number" = 'SHF-' || extract(year FROM s."Date")::int || '-' || lpad(x.n::text, 6, '0')
                FROM (SELECT "Id", row_number() OVER (PARTITION BY extract(year FROM "Date") ORDER BY "Id") AS n FROM "Shifts") x WHERE x."Id" = s."Id";
                INSERT INTO "NumberSequences" ("Scope","Year","LastNumber") SELECT 'shift', extract(year FROM "Date")::int, count(*) FROM "Shifts" GROUP BY 2;
                UPDATE "Shifts" SET "DifferenceStatus" = 'approved' WHERE "Status" = 'closed' AND coalesce("ClosingDifference", 0) <> 0;

                UPDATE "Transfers" t SET "Number" = 'TRF-' || extract(year FROM t."Date")::int || '-' || lpad(x.n::text, 6, '0')
                FROM (SELECT "Id", row_number() OVER (PARTITION BY extract(year FROM "Date") ORDER BY "Id") AS n FROM "Transfers") x WHERE x."Id" = t."Id";
                INSERT INTO "NumberSequences" ("Scope","Year","LastNumber") SELECT 'transfer', extract(year FROM "Date")::int, count(*) FROM "Transfers" GROUP BY 2;

                UPDATE "Cashboxes" SET "ArchivedAt" = now() WHERE NOT "Active";

                -- Звенья хеш-цепочки и история согласований только дополняются; журнал нельзя очистить TRUNCATE.
                CREATE FUNCTION faiza_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION '% is append-only', TG_TABLE_NAME; END $$;
                CREATE TRIGGER audit_seals_append_only BEFORE UPDATE OR DELETE ON "AuditSeals" FOR EACH ROW EXECUTE FUNCTION faiza_append_only();
                CREATE TRIGGER approvals_append_only BEFORE UPDATE OR DELETE ON "Approvals" FOR EACH ROW EXECUTE FUNCTION faiza_append_only();
                CREATE TRIGGER audit_truncate_forbidden BEFORE TRUNCATE ON "AuditEvents" FOR EACH STATEMENT EXECUTE FUNCTION faiza_append_only();
                CREATE TRIGGER audit_seals_truncate_forbidden BEFORE TRUNCATE ON "AuditSeals" FOR EACH STATEMENT EXECUTE FUNCTION faiza_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS audit_seals_truncate_forbidden ON "AuditSeals";
                DROP TRIGGER IF EXISTS audit_truncate_forbidden ON "AuditEvents";
                DROP TRIGGER IF EXISTS approvals_append_only ON "Approvals";
                DROP TRIGGER IF EXISTS audit_seals_append_only ON "AuditSeals";
                DROP FUNCTION IF EXISTS faiza_append_only();
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Cashboxes_Users_ResponsibleUserId",
                table: "Cashboxes");

            migrationBuilder.DropForeignKey(
                name: "FK_RefreshTokens_Sessions_SessionId",
                table: "RefreshTokens");

            migrationBuilder.DropForeignKey(
                name: "FK_Shifts_Users_DifferenceReviewedBy",
                table: "Shifts");

            migrationBuilder.DropTable(
                name: "Approvals");

            migrationBuilder.DropTable(
                name: "AuditSeals");

            migrationBuilder.DropTable(
                name: "NumberSequences");

            migrationBuilder.DropTable(
                name: "Sessions");

            migrationBuilder.DropIndex(
                name: "IX_Users_Email",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_EmployeeCode",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Transfers_Number",
                table: "Transfers");

            migrationBuilder.DropIndex(
                name: "IX_Shifts_DifferenceReviewedBy",
                table: "Shifts");

            migrationBuilder.DropIndex(
                name: "IX_Shifts_Number",
                table: "Shifts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CashShifts_DifferenceStatus",
                table: "Shifts");

            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_SessionId",
                table: "RefreshTokens");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Organizations_Session",
                table: "Organizations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Operations_Approval",
                table: "Operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Operations_PostingMetadata",
                table: "Operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Operations_Status",
                table: "Operations");

            migrationBuilder.DropIndex(
                name: "IX_Cashboxes_ResponsibleUserId",
                table: "Cashboxes");

            migrationBuilder.DropIndex(
                name: "IX_AuditEvents_Action",
                table: "AuditEvents");

            migrationBuilder.DropIndex(
                name: "IX_AuditEvents_CashboxId",
                table: "AuditEvents");

            migrationBuilder.DropIndex(
                name: "IX_AuditEvents_Entity_EntityId",
                table: "AuditEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditEvents_Result",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "EmployeeCode",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Number",
                table: "Transfers");

            migrationBuilder.DropColumn(
                name: "DifferenceReviewNote",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "DifferenceReviewedAt",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "DifferenceReviewedBy",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "DifferenceStatus",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "Number",
                table: "Shifts");

            migrationBuilder.DropColumn(
                name: "SessionId",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "ApprovalThreshold",
                table: "Organizations");

            migrationBuilder.DropColumn(
                name: "IdleLockMinutes",
                table: "Organizations");

            migrationBuilder.DropColumn(
                name: "SessionAbsoluteHours",
                table: "Organizations");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "Operations");

            migrationBuilder.DropColumn(
                name: "ApprovedBy",
                table: "Operations");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "Operations");

            migrationBuilder.DropColumn(
                name: "RequiresApproval",
                table: "Operations");

            migrationBuilder.DropColumn(
                name: "SubmittedAt",
                table: "Operations");

            migrationBuilder.DropColumn(
                name: "Basis",
                table: "Openings");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "Cashboxes");

            migrationBuilder.DropColumn(
                name: "ResponsibleUserId",
                table: "Cashboxes");

            migrationBuilder.DropColumn(
                name: "BranchId",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "CashboxId",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "CorrelationId",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "IpAddress",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "Result",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "SessionId",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "ShiftId",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "UserAgent",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "UserRole",
                table: "AuditEvents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Operations_PostingMetadata",
                table: "Operations",
                sql: "(\"Status\"='draft' AND \"DocumentNumber\" IS NULL AND \"PostingSeq\" IS NULL AND \"PostedAt\" IS NULL AND \"PostedBy\" IS NULL) OR (\"Status\"='posted' AND \"DocumentNumber\" IS NOT NULL AND \"PostingSeq\" IS NOT NULL AND \"PostedAt\" IS NOT NULL AND \"PostedBy\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Operations_Status",
                table: "Operations",
                sql: "\"Status\" IN ('draft','posted')");
        }
    }
}
