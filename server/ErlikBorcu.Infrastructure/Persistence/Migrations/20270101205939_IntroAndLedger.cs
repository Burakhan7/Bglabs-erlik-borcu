using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErlikBorcu.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntroAndLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_door_heroes_floor",
                table: "door_heroes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_door_heroes_kind",
                table: "door_heroes");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "intro_completed_at",
                table: "generations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "intro_hero_id",
                table: "generations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "intro_returns_at_done",
                table: "generations",
                type: "bigint",
                nullable: true);

            // F3-04'ten önce açılmış kuşakların girişi bitmiş sayılır (5 = done): mevcut hesaplar girişi görmez, kadroları
            // değişmez. Varsayılan yalnızca bu satırlar içindir; sonra kaldırılır, yeni satır adımı hep açıkça yazar.
            migrationBuilder.AddColumn<int>(
                name: "intro_step",
                table: "generations",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.Sql("ALTER TABLE generations ALTER COLUMN intro_step DROP DEFAULT;");

            migrationBuilder.AddColumn<int>(
                name: "intro_variant",
                table: "generations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "tutorial_started_at",
                table: "generations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "return_order",
                table: "door_heroes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ledger_pages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    ancestor = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    text = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: false),
                    written_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ledger_pages", x => x.id);
                    table.CheckConstraint("ck_ledger_pages_number", "number >= 1");
                    table.CheckConstraint("ck_ledger_pages_text", "text <> ''");
                    table.ForeignKey(
                        name: "FK_ledger_pages_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ledger_pages_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ledger_paid",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    source = table.Column<int>(type: "integer", nullable: false),
                    written_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ledger_paid", x => x.id);
                    table.CheckConstraint("ck_ledger_paid_number", "number >= 1");
                    table.CheckConstraint("ck_ledger_paid_source", "source BETWEEN 0 AND 0");
                    table.ForeignKey(
                        name: "FK_ledger_paid_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ledger_paid_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_intro_completed",
                table: "generations",
                sql: "intro_completed_at IS NULL OR intro_step = 5");

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_intro_hero",
                table: "generations",
                sql: "intro_step < 3 OR intro_step = 5 OR intro_hero_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_intro_returns",
                table: "generations",
                sql: "(intro_completed_at IS NULL) = (intro_returns_at_done IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_intro_step",
                table: "generations",
                sql: "intro_step BETWEEN 0 AND 5");

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_intro_variant",
                table: "generations",
                sql: "intro_variant = 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_generations_tutorial",
                table: "generations",
                sql: "tutorial_started_at IS NULL OR intro_hero_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_door_heroes_floor",
                table: "door_heroes",
                columns: new[] { "account_id", "return_number", "return_order" },
                unique: true,
                filter: "kind = 1");

            migrationBuilder.CreateIndex(
                name: "ux_door_heroes_intro",
                table: "door_heroes",
                column: "generation_id",
                unique: true,
                filter: "kind = 2");

            migrationBuilder.AddCheckConstraint(
                name: "ck_door_heroes_kind",
                table: "door_heroes",
                sql: "kind BETWEEN 0 AND 2");

            migrationBuilder.AddCheckConstraint(
                name: "ck_door_heroes_return_order",
                table: "door_heroes",
                sql: "return_order >= 0 AND (kind = 1 OR return_order = 0)");

            migrationBuilder.CreateIndex(
                name: "IX_ledger_pages_account_id_generation_id",
                table: "ledger_pages",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_ledger_pages_account_id_number",
                table: "ledger_pages",
                columns: new[] { "account_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ledger_paid_account_id_generation_id",
                table: "ledger_paid",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_ledger_paid_account_id_number",
                table: "ledger_paid",
                columns: new[] { "account_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_ledger_paid_first_melt",
                table: "ledger_paid",
                column: "generation_id",
                unique: true,
                filter: "source = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ledger_pages");

            migrationBuilder.DropTable(
                name: "ledger_paid");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_intro_completed",
                table: "generations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_intro_hero",
                table: "generations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_intro_returns",
                table: "generations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_intro_step",
                table: "generations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_intro_variant",
                table: "generations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_generations_tutorial",
                table: "generations");

            migrationBuilder.DropIndex(
                name: "ux_door_heroes_floor",
                table: "door_heroes");

            migrationBuilder.DropIndex(
                name: "ux_door_heroes_intro",
                table: "door_heroes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_door_heroes_kind",
                table: "door_heroes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_door_heroes_return_order",
                table: "door_heroes");

            migrationBuilder.DropColumn(
                name: "intro_completed_at",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "intro_hero_id",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "intro_returns_at_done",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "intro_step",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "intro_variant",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "tutorial_started_at",
                table: "generations");

            migrationBuilder.DropColumn(
                name: "return_order",
                table: "door_heroes");

            migrationBuilder.CreateIndex(
                name: "ux_door_heroes_floor",
                table: "door_heroes",
                columns: new[] { "account_id", "return_number" },
                unique: true,
                filter: "kind = 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_door_heroes_kind",
                table: "door_heroes",
                sql: "kind BETWEEN 0 AND 1");
        }
    }
}
