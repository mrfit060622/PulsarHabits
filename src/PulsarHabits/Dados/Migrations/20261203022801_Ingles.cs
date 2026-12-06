using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PulsarHabits.Dados.Migrations
{
    /// <inheritdoc />
    public partial class Ingles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "ingles");

            migrationBuilder.AddColumn<TimeOnly>(
                name: "ingles_horario",
                schema: "core",
                table: "perfil",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ingles_nivel",
                schema: "core",
                table: "perfil",
                type: "text",
                nullable: false,
                defaultValue: "B1"); // perfil existente começa no B1 (ADR 0002)

            migrationBuilder.CreateTable(
                name: "licao",
                schema: "ingles",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    dia_local = table.Column<DateOnly>(type: "date", nullable: false),
                    nivel = table.Column<string>(type: "text", nullable: false),
                    tema = table.Column<string>(type: "text", nullable: false),
                    conteudo_json = table.Column<string>(type: "text", nullable: false),
                    enviada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    resposta_texto = table.Column<string>(type: "text", nullable: true),
                    correcao_json = table.Column<string>(type: "text", nullable: true),
                    nota = table.Column<int>(type: "integer", nullable: true),
                    concluida_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    minutos = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_licao", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cartao",
                schema: "ingles",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    frente = table.Column<string>(type: "text", nullable: false),
                    verso = table.Column<string>(type: "text", nullable: false),
                    exemplo = table.Column<string>(type: "text", nullable: true),
                    caixa = table.Column<int>(type: "integer", nullable: false),
                    proxima_revisao = table.Column<DateOnly>(type: "date", nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    licao_id = table.Column<long>(type: "bigint", nullable: true),
                    origem = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cartao", x => x.id);
                    table.ForeignKey(
                        name: "fk_cartao_licao_licao_id",
                        column: x => x.licao_id,
                        principalSchema: "ingles",
                        principalTable: "licao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "revisao_cartao",
                schema: "ingles",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    cartao_id = table.Column<long>(type: "bigint", nullable: false),
                    em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    acertou = table.Column<bool>(type: "boolean", nullable: false),
                    caixa_antes = table.Column<int>(type: "integer", nullable: false),
                    caixa_depois = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revisao_cartao", x => x.id);
                    table.ForeignKey(
                        name: "fk_revisao_cartao_cartao_cartao_id",
                        column: x => x.cartao_id,
                        principalSchema: "ingles",
                        principalTable: "cartao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cartao_licao_id",
                schema: "ingles",
                table: "cartao",
                column: "licao_id");

            migrationBuilder.CreateIndex(
                name: "ix_cartao_proxima_revisao",
                schema: "ingles",
                table: "cartao",
                column: "proxima_revisao");

            migrationBuilder.CreateIndex(
                name: "ix_licao_dia_local",
                schema: "ingles",
                table: "licao",
                column: "dia_local",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_revisao_cartao_cartao_id",
                schema: "ingles",
                table: "revisao_cartao",
                column: "cartao_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "revisao_cartao",
                schema: "ingles");

            migrationBuilder.DropTable(
                name: "cartao",
                schema: "ingles");

            migrationBuilder.DropTable(
                name: "licao",
                schema: "ingles");

            migrationBuilder.DropColumn(
                name: "ingles_horario",
                schema: "core",
                table: "perfil");

            migrationBuilder.DropColumn(
                name: "ingles_nivel",
                schema: "core",
                table: "perfil");
        }
    }
}
