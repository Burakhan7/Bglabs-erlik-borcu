using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ErlikBorcu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GameDataModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "state_version",
                table: "accounts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "account_resources",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    incense_balance = table.Column<int>(type: "integer", nullable: false),
                    well_lamp_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    well_lamp_permanent = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_resources", x => x.account_id);
                    table.CheckConstraint("ck_account_resources_incense", "incense_balance >= 0");
                    table.ForeignKey(
                        name: "FK_account_resources_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "daily_budgets",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    queue_index = table.Column<int>(type: "integer", nullable: false),
                    game_day = table.Column<long>(type: "bigint", nullable: false),
                    used_minutes = table.Column<long>(type: "bigint", nullable: false),
                    last_tick_minute = table.Column<long>(type: "bigint", nullable: false),
                    last_visit_minute = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_budgets", x => new { x.account_id, x.queue_index });
                    table.CheckConstraint("ck_daily_budgets_queue_index", "queue_index >= 0");
                    table.CheckConstraint("ck_daily_budgets_used_minutes", "used_minutes BETWEEN 0 AND 1440");
                    table.ForeignKey(
                        name: "FK_daily_budgets_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "world_flags",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    value = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_world_flags", x => new { x.account_id, x.key });
                    table.CheckConstraint("ck_world_flags_key", "key ~ '^[a-z0-9_.:-]{1,64}$'");
                    table.ForeignKey(
                        name: "FK_world_flags_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "generation_stats",
                columns: table => new
                {
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    total_rerolls = table.Column<long>(type: "bigint", nullable: false),
                    heroes_melted = table.Column<int>(type: "integer", nullable: false),
                    heroes_buried = table.Column<int>(type: "integer", nullable: false),
                    lies = table.Column<int>(type: "integer", nullable: false),
                    bargains = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_generation_stats", x => x.generation_id);
                    table.CheckConstraint("ck_generation_stats_non_negative", "total_rerolls >= 0 AND heroes_melted >= 0 AND heroes_buried >= 0 AND lies >= 0 AND bargains >= 0");
                    table.ForeignKey(
                        name: "FK_generation_stats_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "generations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    heir_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    starting_blackening = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ending = table.Column<int>(type: "integer", nullable: true),
                    letter_left = table.Column<int>(type: "integer", nullable: true),
                    heirloom_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    embers = table.Column<long>(type: "bigint", nullable: false),
                    soul_essence = table.Column<long>(type: "bigint", nullable: false),
                    ysolde_arrived = table.Column<bool>(type: "boolean", nullable: false),
                    ysolde_trust = table.Column<int>(type: "integer", nullable: false),
                    ysolde_answers = table.Column<int>(type: "integer", nullable: false),
                    ysolde_floor7_decided = table.Column<bool>(type: "boolean", nullable: false),
                    ysolde_burials_since_arrival = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_generations", x => x.id);
                    table.UniqueConstraint("ak_generations_account_id_id", x => new { x.account_id, x.id });
                    table.CheckConstraint("ck_generations_closed", "(ended_at IS NULL) = (ending IS NULL)");
                    table.CheckConstraint("ck_generations_embers", "embers >= 0");
                    table.CheckConstraint("ck_generations_ending", "ending BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_generations_letter_left", "letter_left BETWEEN 0 AND 1");
                    table.CheckConstraint("ck_generations_number", "number >= 1");
                    table.CheckConstraint("ck_generations_soul_essence", "soul_essence >= 0");
                    table.CheckConstraint("ck_generations_starting_blackening", "starting_blackening BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_generations_ysolde_answers", "ysolde_answers BETWEEN 0 AND 2");
                    table.CheckConstraint("ck_generations_ysolde_burials", "ysolde_burials_since_arrival >= 0");
                    table.CheckConstraint("ck_generations_ysolde_trust", "ysolde_trust BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "FK_generations_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "heroes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    @class = table.Column<int>(name: "class", type: "integer", nullable: false),
                    is_story = table.Column<bool>(type: "boolean", nullable: false),
                    trust = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_heroes", x => x.id);
                    table.CheckConstraint("ck_heroes_class", "class BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_heroes_status", "status BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_heroes_trust", "trust BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "FK_heroes_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_heroes_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "karalik",
                columns: table => new
                {
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value = table.Column<int>(type: "integer", nullable: false),
                    recorded_changes = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_karalik", x => x.generation_id);
                    table.CheckConstraint("ck_karalik_recorded_changes", "recorded_changes >= 0");
                    table.CheckConstraint("ck_karalik_value", "value BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_karalik_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_karalik_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "karalik_log",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    @event = table.Column<int>(name: "event", type: "integer", nullable: false),
                    subject = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    delta = table.Column<int>(type: "integer", nullable: false),
                    before = table.Column<int>(type: "integer", nullable: false),
                    after = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_karalik_log", x => x.id);
                    table.CheckConstraint("ck_karalik_log_after", "after BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_karalik_log_before", "before BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_karalik_log_sequence", "sequence >= 0");
                    table.ForeignKey(
                        name: "FK_karalik_log_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_karalik_log_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "story_choices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    choice = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    outcome = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    chosen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_story_choices", x => x.id);
                    table.CheckConstraint("ck_story_choices_choice", "choice IN ('kat3', 'kat6', 'kat8', 'final')");
                    table.CheckConstraint("ck_story_choices_outcome", "outcome <> ''");
                    table.ForeignKey(
                        name: "FK_story_choices_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_story_choices_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tamu_lords",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    layer = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    source_generation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tamu_lords", x => x.id);
                    table.CheckConstraint("ck_tamu_lords_kind", "kind BETWEEN 0 AND 2");
                    table.CheckConstraint("ck_tamu_lords_layer", "layer BETWEEN 1 AND 9");
                    table.CheckConstraint("ck_tamu_lords_player_data_source", "kind <> 1 OR source_generation_id IS NOT NULL");
                    table.CheckConstraint("ck_tamu_lords_written_source", "kind <> 0 OR source_generation_id IS NULL");
                    table.ForeignKey(
                        name: "FK_tamu_lords_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_tamu_lords_generations_account_id_source_generation_id",
                        columns: x => new { x.account_id, x.source_generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" });
                });

            migrationBuilder.CreateTable(
                name: "graveyard",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hero_id = table.Column<Guid>(type: "uuid", nullable: false),
                    death_layer = table.Column<int>(type: "integer", nullable: false),
                    memory_bonus_permille = table.Column<int>(type: "integer", nullable: false),
                    dedicated_to_maiden = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    buried_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_graveyard", x => x.id);
                    table.CheckConstraint("ck_graveyard_death_layer", "death_layer BETWEEN 1 AND 9");
                    table.CheckConstraint("ck_graveyard_memory_bonus", "memory_bonus_permille >= 0");
                    table.ForeignKey(
                        name: "FK_graveyard_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_graveyard_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_graveyard_heroes_hero_id",
                        column: x => x.hero_id,
                        principalTable: "heroes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instance_id = table.Column<long>(type: "bigint", nullable: false),
                    source_layer = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    base_item_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    slot = table.Column<int>(type: "integer", nullable: false),
                    rarity = table.Column<int>(type: "integer", nullable: false),
                    affixes = table.Column<string>(type: "jsonb", nullable: false),
                    trace_kind = table.Column<int>(type: "integer", nullable: true),
                    trace_ancestor = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    trace_erlik_generation = table.Column<int>(type: "integer", nullable: true),
                    trace_hero = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    trace_read = table.Column<bool>(type: "boolean", nullable: false),
                    set_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    is_heirloom = table.Column<bool>(type: "boolean", nullable: false),
                    reroll_count = table.Column<int>(type: "integer", nullable: false),
                    equipped_hero_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_items", x => x.id);
                    table.CheckConstraint("ck_items_rarity", "rarity BETWEEN 0 AND 4");
                    table.CheckConstraint("ck_items_reroll_count", "reroll_count >= 0");
                    table.CheckConstraint("ck_items_slot", "slot BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_items_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_items_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_items_heroes_equipped_hero_id",
                        column: x => x.equipped_hero_id,
                        principalTable: "heroes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_generation_stats_account_id_generation_id",
                table: "generation_stats",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_generations_heirloom_item_id",
                table: "generations",
                column: "heirloom_item_id");

            migrationBuilder.CreateIndex(
                name: "ux_generations_account_id_number",
                table: "generations",
                columns: new[] { "account_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_generations_open",
                table: "generations",
                column: "account_id",
                unique: true,
                filter: "ended_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_graveyard_account_id_generation_id",
                table: "graveyard",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_graveyard_hero_id",
                table: "graveyard",
                column: "hero_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_heroes_account_id_generation_id",
                table: "heroes",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_items_account_id_generation_id",
                table: "items",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_items_equipped_hero_id",
                table: "items",
                column: "equipped_hero_id");

            migrationBuilder.CreateIndex(
                name: "ux_items_account_id_instance_id",
                table: "items",
                columns: new[] { "account_id", "instance_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_karalik_account_id_generation_id",
                table: "karalik",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_karalik_log_account_id_generation_id",
                table: "karalik_log",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_karalik_log_generation_id_sequence",
                table: "karalik_log",
                columns: new[] { "generation_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_story_choices_account_id_generation_id",
                table: "story_choices",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_story_choices_generation_id_choice",
                table: "story_choices",
                columns: new[] { "generation_id", "choice" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tamu_lords_account_id_source_generation_id",
                table: "tamu_lords",
                columns: new[] { "account_id", "source_generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_tamu_lords_account_id_layer",
                table: "tamu_lords",
                columns: new[] { "account_id", "layer" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_generation_stats_generations_account_id_generation_id",
                table: "generation_stats",
                columns: new[] { "account_id", "generation_id" },
                principalTable: "generations",
                principalColumns: new[] { "account_id", "id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_generations_items_heirloom_item_id",
                table: "generations",
                column: "heirloom_item_id",
                principalTable: "items",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_heroes_generations_account_id_generation_id",
                table: "heroes");

            migrationBuilder.DropForeignKey(
                name: "FK_items_generations_account_id_generation_id",
                table: "items");

            migrationBuilder.DropTable(
                name: "account_resources");

            migrationBuilder.DropTable(
                name: "daily_budgets");

            migrationBuilder.DropTable(
                name: "generation_stats");

            migrationBuilder.DropTable(
                name: "graveyard");

            migrationBuilder.DropTable(
                name: "karalik");

            migrationBuilder.DropTable(
                name: "karalik_log");

            migrationBuilder.DropTable(
                name: "story_choices");

            migrationBuilder.DropTable(
                name: "tamu_lords");

            migrationBuilder.DropTable(
                name: "world_flags");

            migrationBuilder.DropTable(
                name: "generations");

            migrationBuilder.DropTable(
                name: "items");

            migrationBuilder.DropTable(
                name: "heroes");

            migrationBuilder.DropColumn(
                name: "state_version",
                table: "accounts");
        }
    }
}
