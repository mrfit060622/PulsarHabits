using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PulsarHabits.Dados.Migrations
{
    /// <inheritdoc />
    public partial class Recorde : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recorde",
                schema: "treino",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    registro_id = table.Column<long>(type: "bigint", nullable: false),
                    dia_local = table.Column<DateOnly>(type: "date", nullable: false),
                    exercicio = table.Column<string>(type: "text", nullable: false),
                    carga_kg = table.Column<double>(type: "double precision", nullable: false),
                    repeticoes = table.Column<int>(type: "integer", nullable: false),
                    um_rm_kg = table.Column<double>(type: "double precision", nullable: false),
                    um_rm_anterior_kg = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recorde", x => x.id);
                    table.ForeignKey(
                        name: "fk_recorde_registros_treinei_registro_id",
                        column: x => x.registro_id,
                        principalSchema: "treino",
                        principalTable: "registro_treinei",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_recorde_exercicio",
                schema: "treino",
                table: "recorde",
                column: "exercicio");

            migrationBuilder.CreateIndex(
                name: "ix_recorde_registro_id",
                schema: "treino",
                table: "recorde",
                column: "registro_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recorde",
                schema: "treino");
        }
    }
}
