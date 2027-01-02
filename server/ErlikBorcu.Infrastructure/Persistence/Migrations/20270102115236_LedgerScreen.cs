using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErlikBorcu.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// F3-07: defter ekranı. Sayfa metni sunucudan kalkar; sayfa türünü ve anının içerik kimliğini taşır. Paid satırı neyin
    /// eritildiğini (eşya ya da kahraman) ve yazdığı sayfayı anar.
    /// <para>
    /// Mevcut hesaplar: bu göçten önce yalnızca girişin ilk eritmesi sayfa yazıyordu ve o sayfa her zaman ilk katın efendisi
    /// Goldblack'in (soz_0012) anısıydı. O sayfalar Goldblack'in ilk anısına (ani_0001) bağlanır, ilk eritme satırı da o
    /// sayfayı anar. Başka atanın sayfası varsa ck_ledger_pages_memory göçü durdurur (sessizce yanlış bağlanmaz).
    /// </para>
    /// </summary>
    public partial class LedgerScreen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_paid_source",
                table: "ledger_paid");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_pages_text",
                table: "ledger_pages");

            migrationBuilder.DropColumn(
                name: "text",
                table: "ledger_pages");

            migrationBuilder.AddColumn<string>(
                name: "hero_name",
                table: "ledger_paid",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "item_id",
                table: "ledger_paid",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "page_number",
                table: "ledger_paid",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "rarity",
                table: "ledger_paid",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "slot",
                table: "ledger_paid",
                type: "integer",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ancestor",
                table: "ledger_pages",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AddColumn<int>(
                name: "kind",
                table: "ledger_pages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "memory_id",
                table: "ledger_pages",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.Sql("UPDATE ledger_pages SET memory_id = 'ani_0001' WHERE memory_id IS NULL AND ancestor = 'soz_0012';");
            migrationBuilder.Sql("""
                UPDATE ledger_paid r SET page_number = p.number
                FROM ledger_pages p
                WHERE r.source = 0 AND p.account_id = r.account_id AND p.generation_id = r.generation_id;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_paid_hero",
                table: "ledger_paid",
                sql: "(source = 2) = (hero_name IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_paid_item",
                table: "ledger_paid",
                sql: "source <> 1 OR (slot IS NOT NULL AND rarity IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_paid_page",
                table: "ledger_paid",
                sql: "page_number >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_paid_rarity",
                table: "ledger_paid",
                sql: "rarity BETWEEN 0 AND 4");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_paid_slot",
                table: "ledger_paid",
                sql: "slot BETWEEN 0 AND 2");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_paid_source",
                table: "ledger_paid",
                sql: "source BETWEEN 0 AND 2");

            migrationBuilder.CreateIndex(
                name: "ux_ledger_pages_memory",
                table: "ledger_pages",
                columns: new[] { "account_id", "memory_id" },
                unique: true,
                filter: "memory_id IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_pages_kind",
                table: "ledger_pages",
                sql: "kind BETWEEN 0 AND 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_pages_memory",
                table: "ledger_pages",
                sql: "kind <> 0 OR (memory_id IS NOT NULL AND ancestor IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Eski şema yalnızca girişin ilk eritmesini tanır: sonraki eritmelerin satırları geri alınamaz.
            migrationBuilder.Sql("DELETE FROM ledger_paid WHERE source <> 0;");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_paid_hero",
                table: "ledger_paid");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_paid_item",
                table: "ledger_paid");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_paid_page",
                table: "ledger_paid");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_paid_rarity",
                table: "ledger_paid");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_paid_slot",
                table: "ledger_paid");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_paid_source",
                table: "ledger_paid");

            migrationBuilder.DropIndex(
                name: "ux_ledger_pages_memory",
                table: "ledger_pages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_pages_kind",
                table: "ledger_pages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ledger_pages_memory",
                table: "ledger_pages");

            migrationBuilder.DropColumn(
                name: "hero_name",
                table: "ledger_paid");

            migrationBuilder.DropColumn(
                name: "item_id",
                table: "ledger_paid");

            migrationBuilder.DropColumn(
                name: "page_number",
                table: "ledger_paid");

            migrationBuilder.DropColumn(
                name: "rarity",
                table: "ledger_paid");

            migrationBuilder.DropColumn(
                name: "slot",
                table: "ledger_paid");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "ledger_pages");

            migrationBuilder.DropColumn(
                name: "memory_id",
                table: "ledger_pages");

            migrationBuilder.AlterColumn<string>(
                name: "ancestor",
                table: "ledger_pages",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "text",
                table: "ledger_pages",
                type: "character varying(4096)",
                maxLength: 4096,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("UPDATE ledger_pages SET text = '[PH] Goldblack''in bir anısı. Gerçek metin F3-11''de.';");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_paid_source",
                table: "ledger_paid",
                sql: "source BETWEEN 0 AND 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ledger_pages_text",
                table: "ledger_pages",
                sql: "text <> ''");
        }
    }
}
