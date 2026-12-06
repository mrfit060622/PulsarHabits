using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PulsarHabits.Dados.Migrations
{
    /// <inheritdoc />
    public partial class BoxeSessao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "boxe_sessao",
                schema: "treino",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    sessao_id = table.Column<long>(type: "bigint", nullable: false),
                    registro_id = table.Column<long>(type: "bigint", nullable: true),
                    rounds = table.Column<int>(type: "integer", nullable: false),
                    minutos_por_round = table.Column<double>(type: "double precision", nullable: true),
                    foco = table.Column<string>(type: "text", nullable: true),
                    esforco = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_boxe_sessao", x => x.id);
                    table.ForeignKey(
                        name: "fk_boxe_sessao_registro_treinei_registro_id",
                        column: x => x.registro_id,
                        principalSchema: "treino",
                        principalTable: "registro_treinei",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_boxe_sessao_sessao_sessao_id",
                        column: x => x.sessao_id,
                        principalSchema: "treino",
                        principalTable: "sessao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_boxe_sessao_registro_id",
                schema: "treino",
                table: "boxe_sessao",
                column: "registro_id");

            migrationBuilder.CreateIndex(
                name: "ix_boxe_sessao_sessao_id",
                schema: "treino",
                table: "boxe_sessao",
                column: "sessao_id");

            // boxe já registrado (um total por dia) vira um bloco; foco só se já estiver no vocabulário novo
            migrationBuilder.Sql("""
                INSERT INTO treino.boxe_sessao (sessao_id, rounds, minutos_por_round, foco, esforco)
                SELECT id, boxe_rounds, boxe_min_por_round,
                       CASE WHEN lower(boxe_foco) IN ('tecnica','saco','manopla','sparring','sombra') THEN lower(boxe_foco) END,
                       esforco
                FROM treino.sessao WHERE boxe_rounds > 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "boxe_sessao",
                schema: "treino");
        }
    }
}
