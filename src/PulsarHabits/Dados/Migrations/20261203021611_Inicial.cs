using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PulsarHabits.Dados.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "core");

            migrationBuilder.EnsureSchema(
                name: "treino");

            migrationBuilder.EnsureSchema(
                name: "corpo");

            migrationBuilder.EnsureSchema(
                name: "nutricao");

            migrationBuilder.CreateTable(
                name: "alerta",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    regra = table.Column<string>(type: "text", nullable: false),
                    prioridade = table.Column<int>(type: "integer", nullable: false),
                    dados_json = table.Column<string>(type: "text", nullable: false),
                    texto = table.Column<string>(type: "text", nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    dia_local = table.Column<DateOnly>(type: "date", nullable: false),
                    seguranca = table.Column<bool>(type: "boolean", nullable: false),
                    enviado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alerta", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chamada_ia",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    agente = table.Column<string>(type: "text", nullable: false),
                    inicio_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    duracao_ms = table.Column<int>(type: "integer", nullable: false),
                    sucesso = table.Column<bool>(type: "boolean", nullable: false),
                    tipo_erro = table.Column<string>(type: "text", nullable: true),
                    correlacao_id = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chamada_ia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "configuracao",
                schema: "core",
                columns: table => new
                {
                    chave = table.Column<string>(type: "text", nullable: false),
                    valor = table.Column<string>(type: "text", nullable: false),
                    descricao = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_configuracao", x => x.chave);
                });

            migrationBuilder.CreateTable(
                name: "exercicio",
                schema: "treino",
                columns: table => new
                {
                    codigo = table.Column<string>(type: "text", nullable: false),
                    nome = table.Column<string>(type: "text", nullable: false),
                    grupo = table.Column<string>(type: "text", nullable: false),
                    incluido_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_exercicio", x => x.codigo);
                });

            migrationBuilder.CreateTable(
                name: "foto_progresso",
                schema: "corpo",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    registrada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    dia_local = table.Column<DateOnly>(type: "date", nullable: false),
                    caminho = table.Column<string>(type: "text", nullable: false),
                    hash = table.Column<string>(type: "text", nullable: true),
                    entrada_id = table.Column<long>(type: "bigint", nullable: true),
                    analise_json = table.Column<string>(type: "text", nullable: true),
                    resumo = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_foto_progresso", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "medida",
                schema: "corpo",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    registrada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    dia_local = table.Column<DateOnly>(type: "date", nullable: false),
                    peso_kg = table.Column<double>(type: "double precision", nullable: true),
                    cintura_cm = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_medida", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "mensagem_entrada",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    update_id = table.Column<long>(type: "bigint", nullable: false),
                    chat_id = table.Column<long>(type: "bigint", nullable: false),
                    tipo = table.Column<string>(type: "text", nullable: false),
                    texto = table.Column<string>(type: "text", nullable: true),
                    file_id = table.Column<string>(type: "text", nullable: true),
                    midia_caminho = table.Column<string>(type: "text", nullable: true),
                    midia_hash = table.Column<string>(type: "text", nullable: true),
                    callback_id = table.Column<string>(type: "text", nullable: true),
                    callback_dados = table.Column<string>(type: "text", nullable: true),
                    bruto = table.Column<string>(type: "text", nullable: false),
                    recebida_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    tentativas = table.Column<int>(type: "integer", nullable: false),
                    proxima_tentativa_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ultimo_erro = table.Column<string>(type: "text", nullable: true),
                    processada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    correlacao_id = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mensagem_entrada", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "mensagem_saida",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    chat_id = table.Column<long>(type: "bigint", nullable: false),
                    texto = table.Column<string>(type: "text", nullable: false),
                    botoes_json = table.Column<string>(type: "text", nullable: true),
                    origem = table.Column<string>(type: "text", nullable: false),
                    entrada_id = table.Column<long>(type: "bigint", nullable: true),
                    criada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    tentativas = table.Column<int>(type: "integer", nullable: false),
                    proxima_tentativa_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ultimo_erro = table.Column<string>(type: "text", nullable: true),
                    enviada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mensagem_saida", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "perfil",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    altura_cm = table.Column<double>(type: "double precision", nullable: true),
                    peso_kg = table.Column<double>(type: "double precision", nullable: true),
                    idade = table.Column<int>(type: "integer", nullable: true),
                    dias_treino_semana = table.Column<int>(type: "integer", nullable: true),
                    meta_kcal = table.Column<int>(type: "integer", nullable: true),
                    meta_proteina_g = table.Column<int>(type: "integer", nullable: true),
                    fase = table.Column<string>(type: "text", nullable: false),
                    pausado_ate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    estado_conversa = table.Column<string>(type: "text", nullable: true),
                    atualizado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_perfil", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "refeicao",
                schema: "nutricao",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    registrada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    dia_local = table.Column<DateOnly>(type: "date", nullable: false),
                    tipo = table.Column<string>(type: "text", nullable: false),
                    origem = table.Column<string>(type: "text", nullable: false),
                    foto_caminho = table.Column<string>(type: "text", nullable: true),
                    entrada_id = table.Column<long>(type: "bigint", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    observacoes = table.Column<string>(type: "text", nullable: true),
                    confianca = table.Column<string>(type: "text", nullable: true),
                    corrigida = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_refeicao", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rotina_execucao",
                schema: "core",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    nome = table.Column<string>(type: "text", nullable: false),
                    dia_local = table.Column<DateOnly>(type: "date", nullable: false),
                    executada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    modo = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rotina_execucao", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sessao",
                schema: "treino",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    registrada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    dia_local = table.Column<DateOnly>(type: "date", nullable: false),
                    texto_original = table.Column<string>(type: "text", nullable: false),
                    duracao_min = table.Column<int>(type: "integer", nullable: true),
                    esforco = table.Column<int>(type: "integer", nullable: true),
                    boxe_rounds = table.Column<int>(type: "integer", nullable: true),
                    boxe_min_por_round = table.Column<double>(type: "double precision", nullable: true),
                    boxe_foco = table.Column<string>(type: "text", nullable: true),
                    entrada_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sessao", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "item_refeicao",
                schema: "nutricao",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    refeicao_id = table.Column<long>(type: "bigint", nullable: false),
                    alimento = table.Column<string>(type: "text", nullable: false),
                    gramas_min = table.Column<double>(type: "double precision", nullable: false),
                    gramas_max = table.Column<double>(type: "double precision", nullable: false),
                    kcal_min = table.Column<double>(type: "double precision", nullable: false),
                    kcal_max = table.Column<double>(type: "double precision", nullable: false),
                    proteina_g = table.Column<double>(type: "double precision", nullable: false),
                    carbo_g = table.Column<double>(type: "double precision", nullable: false),
                    gordura_g = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_item_refeicao", x => x.id);
                    table.ForeignKey(
                        name: "fk_item_refeicao_refeicao_refeicao_id",
                        column: x => x.refeicao_id,
                        principalSchema: "nutricao",
                        principalTable: "refeicao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "registro_treinei",
                schema: "treino",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    sessao_id = table.Column<long>(type: "bigint", nullable: false),
                    registrado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    texto = table.Column<string>(type: "text", nullable: false),
                    texto_anterior = table.Column<string>(type: "text", nullable: true),
                    boxe_rounds = table.Column<int>(type: "integer", nullable: false),
                    entrada_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_registro_treinei", x => x.id);
                    table.ForeignKey(
                        name: "fk_registro_treinei_sessao_sessao_id",
                        column: x => x.sessao_id,
                        principalSchema: "treino",
                        principalTable: "sessao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "serie",
                schema: "treino",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    sessao_id = table.Column<long>(type: "bigint", nullable: false),
                    exercicio = table.Column<string>(type: "text", nullable: false),
                    grupo = table.Column<string>(type: "text", nullable: false),
                    series = table.Column<int>(type: "integer", nullable: false),
                    repeticoes = table.Column<int>(type: "integer", nullable: true),
                    carga_kg = table.Column<double>(type: "double precision", nullable: true),
                    registro_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_serie", x => x.id);
                    table.ForeignKey(
                        name: "fk_serie_registro_treinei_registro_id",
                        column: x => x.registro_id,
                        principalSchema: "treino",
                        principalTable: "registro_treinei",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_serie_sessao_sessao_id",
                        column: x => x.sessao_id,
                        principalSchema: "treino",
                        principalTable: "sessao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_alerta_regra_criado_em",
                schema: "core",
                table: "alerta",
                columns: new[] { "regra", "criado_em" });

            migrationBuilder.CreateIndex(
                name: "ix_foto_progresso_hash",
                schema: "corpo",
                table: "foto_progresso",
                column: "hash");

            migrationBuilder.CreateIndex(
                name: "ix_item_refeicao_refeicao_id",
                schema: "nutricao",
                table: "item_refeicao",
                column: "refeicao_id");

            migrationBuilder.CreateIndex(
                name: "ix_medida_dia_local",
                schema: "corpo",
                table: "medida",
                column: "dia_local");

            migrationBuilder.CreateIndex(
                name: "ix_mensagem_entrada_status_proxima_tentativa_em",
                schema: "core",
                table: "mensagem_entrada",
                columns: new[] { "status", "proxima_tentativa_em" });

            migrationBuilder.CreateIndex(
                name: "ix_mensagem_entrada_update_id",
                schema: "core",
                table: "mensagem_entrada",
                column: "update_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mensagem_saida_status_proxima_tentativa_em",
                schema: "core",
                table: "mensagem_saida",
                columns: new[] { "status", "proxima_tentativa_em" });

            migrationBuilder.CreateIndex(
                name: "ix_refeicao_dia_local_status",
                schema: "nutricao",
                table: "refeicao",
                columns: new[] { "dia_local", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_registro_treinei_registrado_em",
                schema: "treino",
                table: "registro_treinei",
                column: "registrado_em");

            migrationBuilder.CreateIndex(
                name: "ix_registro_treinei_sessao_id",
                schema: "treino",
                table: "registro_treinei",
                column: "sessao_id");

            migrationBuilder.CreateIndex(
                name: "ix_rotina_execucao_nome_dia_local",
                schema: "core",
                table: "rotina_execucao",
                columns: new[] { "nome", "dia_local" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_serie_registro_id",
                schema: "treino",
                table: "serie",
                column: "registro_id");

            migrationBuilder.CreateIndex(
                name: "ix_serie_sessao_id",
                schema: "treino",
                table: "serie",
                column: "sessao_id");

            migrationBuilder.CreateIndex(
                name: "ix_sessao_dia_local",
                schema: "treino",
                table: "sessao",
                column: "dia_local");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alerta",
                schema: "core");

            migrationBuilder.DropTable(
                name: "chamada_ia",
                schema: "core");

            migrationBuilder.DropTable(
                name: "configuracao",
                schema: "core");

            migrationBuilder.DropTable(
                name: "exercicio",
                schema: "treino");

            migrationBuilder.DropTable(
                name: "foto_progresso",
                schema: "corpo");

            migrationBuilder.DropTable(
                name: "item_refeicao",
                schema: "nutricao");

            migrationBuilder.DropTable(
                name: "medida",
                schema: "corpo");

            migrationBuilder.DropTable(
                name: "mensagem_entrada",
                schema: "core");

            migrationBuilder.DropTable(
                name: "mensagem_saida",
                schema: "core");

            migrationBuilder.DropTable(
                name: "perfil",
                schema: "core");

            migrationBuilder.DropTable(
                name: "rotina_execucao",
                schema: "core");

            migrationBuilder.DropTable(
                name: "serie",
                schema: "treino");

            migrationBuilder.DropTable(
                name: "refeicao",
                schema: "nutricao");

            migrationBuilder.DropTable(
                name: "registro_treinei",
                schema: "treino");

            migrationBuilder.DropTable(
                name: "sessao",
                schema: "treino");
        }
    }
}
