using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErlikBorcu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SyncState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_heroes_status",
                table: "heroes");

            migrationBuilder.AddColumn<int>(
                name: "descent_number",
                table: "generations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "expeditions_started",
                table: "generations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "kol_seed",
                table: "accounts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // Var olan hesaplara kol_seed: PostgreSQL'in CSPRNG'si (gen_random_uuid, v4). İki UUID'nin ilk 8 onaltılık
            // hanesi (sürüm hanesinden önce, tamamen rastgele) birleşip 64 bit olur. Yeni hesaplarda Domain üretir.
            migrationBuilder.Sql("""
                UPDATE accounts
                SET kol_seed = ('x' || left(gen_random_uuid()::text, 8) || left(gen_random_uuid()::text, 8))::bit(64)::bigint;
                """);
            migrationBuilder.Sql("ALTER TABLE accounts ALTER COLUMN kol_seed DROP DEFAULT;");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_synced_at",
                table: "accounts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ordinary_expeditions",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    queue_index = table.Column<int>(type: "integer", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    descent_number = table.Column<int>(type: "integer", nullable: false),
                    layer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    effective_minutes = table.Column<int>(type: "integer", nullable: false),
                    ends_in_defeat = table.Column<bool>(type: "boolean", nullable: false),
                    start_depth = table.Column<int>(type: "integer", nullable: false),
                    ember_multiplier_raw = table.Column<long>(type: "bigint", nullable: false),
                    team = table.Column<string>(type: "jsonb", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    minutes_elapsed = table.Column<int>(type: "integer", nullable: false),
                    kills = table.Column<long>(type: "bigint", nullable: false),
                    embers = table.Column<long>(type: "bigint", nullable: false),
                    depth = table.Column<int>(type: "integer", nullable: false),
                    loot = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ordinary_expeditions", x => new { x.account_id, x.queue_index });
                    table.CheckConstraint("ck_ordinary_expeditions_depth", "depth BETWEEN start_depth AND 10000");
                    table.CheckConstraint("ck_ordinary_expeditions_descent_number", "descent_number >= 0");
                    table.CheckConstraint("ck_ordinary_expeditions_duration", "duration_minutes > 0");
                    table.CheckConstraint("ck_ordinary_expeditions_effective", "effective_minutes BETWEEN 1 AND duration_minutes");
                    table.CheckConstraint("ck_ordinary_expeditions_elapsed", "minutes_elapsed BETWEEN 0 AND effective_minutes");
                    table.CheckConstraint("ck_ordinary_expeditions_number", "number >= 0");
                    table.CheckConstraint("ck_ordinary_expeditions_progress", "kills >= 0 AND embers >= 0");
                    table.CheckConstraint("ck_ordinary_expeditions_start_depth", "start_depth BETWEEN 0 AND 10000");
                    table.ForeignKey(
                        name: "FK_ordinary_expeditions_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ordinary_expeditions_daily_budgets_account_id_queue_index",
                        columns: x => new { x.account_id, x.queue_index },
                        principalTable: "daily_budgets",
                        principalColumns: new[] { "account_id", "queue_index" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ordinary_expeditions_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_heroes_status",
                table: "heroes",
                sql: "status BETWEEN 0 AND 4");

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_descent_number",
                table: "generations",
                sql: "descent_number >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_expeditions_started",
                table: "generations",
                sql: "expeditions_started >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_ordinary_expeditions_account_id_generation_id",
                table: "ordinary_expeditions",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_ordinary_expeditions_generation_id_number",
                table: "ordinary_expeditions",
                columns: new[] { "generation_id", "number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ordinary_expeditions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_heroes_status",
                table: "heroes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_descent_number",
                table: "generations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_expeditions_started",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "descent_number",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "expeditions_started",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "kol_seed",
                table: "accounts");

            migrationBuilder.DropColumn(
                name: "last_synced_at",
                table: "accounts");

            migrationBuilder.AddCheckConstraint(
                name: "ck_heroes_status",
                table: "heroes",
                sql: "status BETWEEN 0 AND 3");
        }
    }
}
