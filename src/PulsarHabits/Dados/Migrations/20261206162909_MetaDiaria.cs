using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PulsarHabits.Dados.Migrations
{
    /// <inheritdoc />
    public partial class MetaDiaria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "local_treino",
                schema: "core",
                table: "perfil",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "meta_diaria",
                schema: "nutricao",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    vigente_desde = table.Column<DateOnly>(type: "date", nullable: false),
                    fase = table.Column<string>(type: "text", nullable: false),
                    kcal = table.Column<int>(type: "integer", nullable: false),
                    proteina_g = table.Column<int>(type: "integer", nullable: false),
                    gasto_kcal = table.Column<int>(type: "integer", nullable: false),
                    tmb_kcal = table.Column<int>(type: "integer", nullable: false),
                    piso_kcal = table.Column<int>(type: "integer", nullable: false),
                    no_piso = table.Column<bool>(type: "boolean", nullable: false),
                    criada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_meta_diaria", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_meta_diaria_vigente_desde",
                schema: "nutricao",
                table: "meta_diaria",
                column: "vigente_desde");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "meta_diaria",
                schema: "nutricao");

            migrationBuilder.DropColumn(
                name: "local_treino",
                schema: "core",
                table: "perfil");
        }
    }
}
