using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulsarHabits.Dados.Migrations
{
    /// <inheritdoc />
    public partial class PorcaoHabitual : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "origem",
                schema: "nutricao",
                table: "item_refeicao",
                type: "text",
                nullable: false,
                defaultValue: "");

            // Itens antigos: a origem é a da refeição (foto, texto ou repetida); as já corrigidas não dizem quais itens mudaram.
            migrationBuilder.Sql(
                "UPDATE nutricao.item_refeicao i SET origem = r.origem FROM nutricao.refeicao r WHERE r.id = i.refeicao_id;");

            migrationBuilder.CreateTable(
                name: "porcao_habitual",
                schema: "nutricao",
                columns: table => new
                {
                    chave = table.Column<string>(type: "text", nullable: false),
                    alimento = table.Column<string>(type: "text", nullable: false),
                    gramas = table.Column<double>(type: "double precision", nullable: false),
                    vezes = table.Column<int>(type: "integer", nullable: false),
                    atualizada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_porcao_habitual", x => x.chave);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "porcao_habitual",
                schema: "nutricao");

            migrationBuilder.DropColumn(
                name: "origem",
                schema: "nutricao",
                table: "item_refeicao");
        }
    }
}
