using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ErlikBorcu.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// F3-08: ata yüzleşmeleri (<c>confrontations</c>). Var olan hesaplar: geriye dönük satır yazılmaz. Goldblack'i henüz yenmemiş
    /// hesap, inişinin bir sonraki boss oturumunda sahneyi görür (o inişte daha önce oturum açmış olsa bile: yüzleşme o zaman
    /// yoktu). Goldblack'i yenmiş hesap Kat 1'e bu inişte tekrar girmez; yüzleşmesi yoktur.
    /// </summary>
    public partial class GoldenPit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "confrontations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    descent_number = table.Column<int>(type: "integer", nullable: false),
                    boss_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    lines = table.Column<string[]>(type: "text[]", nullable: false),
                    summary = table.Column<string[]>(type: "text[]", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_confrontations", x => x.id);
                    table.CheckConstraint("ck_confrontations_descent_number", "descent_number >= 0");
                    table.CheckConstraint("ck_confrontations_kind", "kind BETWEEN 0 AND 1");
                    table.CheckConstraint("ck_confrontations_lines", "cardinality(lines) >= 1 AND cardinality(summary) >= 1");
                    table.ForeignKey(
                        name: "FK_confrontations_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_confrontations_boss_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "boss_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_confrontations_generations_account_id_generation_id",
                        columns: x => new { x.account_id, x.generation_id },
                        principalTable: "generations",
                        principalColumns: new[] { "account_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_confrontations_account_id_generation_id",
                table: "confrontations",
                columns: new[] { "account_id", "generation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_confrontations_generation_id_descent_number_boss_id",
                table: "confrontations",
                columns: new[] { "generation_id", "descent_number", "boss_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_confrontations_session_id",
                table: "confrontations",
                column: "session_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "confrontations");
        }
    }
}
