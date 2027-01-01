using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErlikBorcu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DoorAndDailyCounters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_heroes_status",
                table: "heroes");

            migrationBuilder.CreateTable(
                name: "daily_counters",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    game_day = table.Column<long>(type: "bigint", nullable: false),
                    daily_hero = table.Column<int>(type: "integer", nullable: false),
                    ads = table.Column<int>(type: "integer", nullable: false),
                    lamp_incense = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_counters", x => new { x.account_id, x.game_day });
                    table.CheckConstraint("ck_daily_counters_ads", "ads BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_daily_counters_daily_hero", "daily_hero BETWEEN 0 AND 1");
                    table.CheckConstraint("ck_daily_counters_lamp_incense", "lamp_incense BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "FK_daily_counters_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "door_heroes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    game_day = table.Column<long>(type: "bigint", nullable: false),
                    return_number = table.Column<long>(type: "bigint", nullable: true),
                    number = table.Column<int>(type: "integer", nullable: false),
                    template_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    @class = table.Column<int>(name: "class", type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    profession = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    wish = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    origin = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    arrived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    hero_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replaced_hero_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_door_heroes", x => x.id);
                    table.CheckConstraint("ck_door_heroes_accepted", "(status = 1) = (hero_id IS NOT NULL)");
                    table.CheckConstraint("ck_door_heroes_class", "class BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_door_heroes_kind", "kind BETWEEN 0 AND 1");
                    table.CheckConstraint("ck_door_heroes_number", "number >= 1");
                    table.CheckConstraint("ck_door_heroes_resolved", "(status = 0) = (resolved_at IS NULL)");
                    table.CheckConstraint("ck_door_heroes_return", "(kind = 1) = (return_number IS NOT NULL)");
                    table.CheckConstraint("ck_door_heroes_status", "status BETWEEN 0 AND 3");
                    table.ForeignKey(
                        name: "FK_door_heroes_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_door_heroes_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_door_heroes_heroes_hero_id",
                        column: x => x.hero_id,
                        principalTable: "heroes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lodge_state",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_processed_game_day = table.Column<long>(type: "bigint", nullable: true),
                    returns = table.Column<long>(type: "bigint", nullable: false),
                    door_heroes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lodge_state", x => x.account_id);
                    table.CheckConstraint("ck_lodge_state_door_heroes", "door_heroes >= 0");
                    table.CheckConstraint("ck_lodge_state_returns", "returns >= 0");
                    table.ForeignKey(
                        name: "FK_lodge_state_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_heroes_status",
                table: "heroes",
                sql: "status BETWEEN 0 AND 5");

            migrationBuilder.CreateIndex(
                name: "IX_door_heroes_account_id_generation_id",
                table: "door_heroes",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_door_heroes_hero_id",
                table: "door_heroes",
                column: "hero_id");

            migrationBuilder.CreateIndex(
                name: "ux_door_heroes_account_id_number",
                table: "door_heroes",
                columns: new[] { "account_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_door_heroes_daily",
                table: "door_heroes",
                columns: new[] { "account_id", "game_day" },
                unique: true,
                filter: "kind = 0");

            migrationBuilder.CreateIndex(
                name: "ux_door_heroes_floor",
                table: "door_heroes",
                columns: new[] { "account_id", "return_number" },
                unique: true,
                filter: "kind = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "daily_counters");

            migrationBuilder.DropTable(
                name: "door_heroes");

            migrationBuilder.DropTable(
                name: "lodge_state");

            migrationBuilder.DropCheckConstraint(
                name: "ck_heroes_status",
                table: "heroes");

            migrationBuilder.AddCheckConstraint(
                name: "ck_heroes_status",
                table: "heroes",
                sql: "status BETWEEN 0 AND 4");
        }
    }
}
