using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulsarHabits.Dados.Migrations
{
    /// <inheritdoc />
    public partial class FotosTresPoses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "midia_grupo",
                schema: "core",
                table: "mensagem_entrada",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pose",
                schema: "corpo",
                table: "foto_progresso",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_mensagem_entrada_midia_grupo",
                schema: "core",
                table: "mensagem_entrada",
                column: "midia_grupo");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_mensagem_entrada_midia_grupo",
                schema: "core",
                table: "mensagem_entrada");

            migrationBuilder.DropColumn(
                name: "midia_grupo",
                schema: "core",
                table: "mensagem_entrada");

            migrationBuilder.DropColumn(
                name: "pose",
                schema: "corpo",
                table: "foto_progresso");
        }
    }
}
