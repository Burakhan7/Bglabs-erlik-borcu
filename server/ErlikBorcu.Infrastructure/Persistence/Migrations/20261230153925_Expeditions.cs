using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErlikBorcu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Expeditions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "fallen_layer_id",
                table: "heroes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "anvil_heat_layers",
                table: "generations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "deep_expeditions_started",
                table: "generations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "action_requests",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    body = table.Column<string>(type: "json", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_action_requests", x => new { x.account_id, x.request_id });
                    table.CheckConstraint("ck_action_requests_status", "status BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_action_requests_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "deep_expeditions",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    descent_number = table.Column<int>(type: "integer", nullable: false),
                    layer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    start_depth = table.Column<int>(type: "integer", nullable: false),
                    ember_multiplier_raw = table.Column<long>(type: "bigint", nullable: false),
                    team = table.Column<string>(type: "jsonb", nullable: false),
                    telling = table.Column<int>(type: "integer", nullable: false),
                    start_minute = table.Column<long>(type: "bigint", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_deep_expeditions", x => x.account_id);
                    table.CheckConstraint("ck_deep_expeditions_descent_number", "descent_number >= 0");
                    table.CheckConstraint("ck_deep_expeditions_number", "number >= 0");
                    table.CheckConstraint("ck_deep_expeditions_start_depth", "start_depth BETWEEN 0 AND 10000");
                    table.CheckConstraint("ck_deep_expeditions_start_minute", "start_minute >= 0");
                    table.CheckConstraint("ck_deep_expeditions_telling", "telling BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "FK_deep_expeditions_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_deep_expeditions_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_heroes_fallen_layer",
                table: "heroes",
                sql: "status <> 4 OR fallen_layer_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_anvil_heat_layers",
                table: "generations",
                sql: "anvil_heat_layers BETWEEN 0 AND 9");

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_deep_expeditions_started",
                table: "generations",
                sql: "deep_expeditions_started >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_action_requests_created_at",
                table: "action_requests",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_deep_expeditions_account_id_generation_id",
                table: "deep_expeditions",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_deep_expeditions_generation_id_number",
                table: "deep_expeditions",
                columns: new[] { "generation_id", "number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "action_requests");

            migrationBuilder.DropTable(
                name: "deep_expeditions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_heroes_fallen_layer",
                table: "heroes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_anvil_heat_layers",
                table: "generations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_deep_expeditions_started",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "fallen_layer_id",
                table: "heroes");

            migrationBuilder.DropColumn(
                name: "anvil_heat_layers",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "deep_expeditions_started",
                table: "generations");
        }
    }
}
