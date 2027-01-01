using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErlikBorcu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BossSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "boss_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    descent_number = table.Column<int>(type: "integer", nullable: false),
                    layer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    floor = table.Column<int>(type: "integer", nullable: false),
                    boss_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    number = table.Column<long>(type: "bigint", nullable: false),
                    difficulty_raw = table.Column<long>(type: "bigint", nullable: false),
                    team = table.Column<string>(type: "jsonb", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    result_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    error = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    error_index = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_boss_sessions", x => x.id);
                    table.CheckConstraint("ck_boss_sessions_closed", "(status = 0) = (closed_at IS NULL)");
                    table.CheckConstraint("ck_boss_sessions_descent_number", "descent_number >= 0");
                    table.CheckConstraint("ck_boss_sessions_expires", "expires_at > opened_at");
                    table.CheckConstraint("ck_boss_sessions_floor", "floor BETWEEN 1 AND 9");
                    table.CheckConstraint("ck_boss_sessions_number", "number >= 0");
                    table.CheckConstraint("ck_boss_sessions_status", "status BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "FK_boss_sessions_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_boss_sessions_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "floor_progress",
                columns: table => new
                {
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    descent_number = table.Column<int>(type: "integer", nullable: false),
                    layer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    depth = table.Column<int>(type: "integer", nullable: false),
                    boss_defeated = table.Column<bool>(type: "boolean", nullable: false),
                    boss_sessions_started = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_floor_progress", x => new { x.generation_id, x.descent_number, x.layer_id });
                    table.CheckConstraint("ck_floor_progress_boss_defeated", "NOT boss_defeated OR depth = 10000");
                    table.CheckConstraint("ck_floor_progress_boss_sessions", "boss_sessions_started >= 0");
                    table.CheckConstraint("ck_floor_progress_depth", "depth BETWEEN 0 AND 10000");
                    table.CheckConstraint("ck_floor_progress_descent_number", "descent_number >= 0");
                    table.ForeignKey(
                        name: "FK_floor_progress_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_floor_progress_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_boss_sessions_account_id_generation_id",
                table: "boss_sessions",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_boss_sessions_generation_id_descent_number_layer_id_number",
                table: "boss_sessions",
                columns: new[] { "generation_id", "descent_number", "layer_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_boss_sessions_open",
                table: "boss_sessions",
                column: "account_id",
                unique: true,
                filter: "status = 0");

            migrationBuilder.CreateIndex(
                name: "IX_floor_progress_account_id_generation_id",
                table: "floor_progress",
                columns: new[] { "account_id", "generation_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "boss_sessions");

            migrationBuilder.DropTable(
                name: "floor_progress");
        }
    }
}
