using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PulsarHabits.Dados.Migrations
{
    /// <inheritdoc />
    public partial class RotinasNoBanco : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rotina",
                schema: "core",
                columns: table => new
                {
                    nome = table.Column<string>(type: "text", nullable: false),
                    descricao = table.Column<string>(type: "text", nullable: false),
                    horario = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    limite_normal = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    limite_atrasada = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    domingo = table.Column<bool>(type: "boolean", nullable: false),
                    ativa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rotina", x => x.nome);
                });

            migrationBuilder.InsertData(
                schema: "core",
                table: "rotina",
                columns: new[] { "nome", "ativa", "descricao", "domingo", "horario", "limite_atrasada", "limite_normal" },
                values: new object[,]
                {
                    { "backup", true, "Backup do banco e da mídia. PC desligado de madrugada: roda quando ligar.", true, new TimeOnly(2, 30, 0), null, new TimeOnly(23, 59, 0) },
                    { "foto_almoco", true, "Lembrete da foto do almoço. Depois das 14h a regra de refeição cobre.", false, new TimeOnly(12, 0, 0), null, new TimeOnly(14, 0, 0) },
                    { "ingles", true, "Lembrete de inglês. O horário do /ingles horario (perfil) tem prioridade sobre esta linha.", true, new TimeOnly(20, 0, 0), new TimeOnly(23, 0, 0), new TimeOnly(21, 0, 0) },
                    { "lembrete_treino", true, "Bom-dia: treino do dia e peso em um toque. Depois das 7h vira \"treinou hoje?\"; depois do meio-dia, pula.", false, new TimeOnly(5, 40, 0), new TimeOnly(12, 0, 0), new TimeOnly(7, 0, 0) },
                    { "resumo_noite", true, "Resumo do dia. Roda até 23h59, inclusive domingo e em pausa.", true, new TimeOnly(21, 0, 0), new TimeOnly(23, 59, 0), new TimeOnly(23, 59, 0) }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rotina",
                schema: "core");
        }
    }
}
