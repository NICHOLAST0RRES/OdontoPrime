using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdontoPrime.Migrations
{
    /// <inheritdoc />
    public partial class RemoveLembreteDaConsulta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Lembretes ainda não publicados não têm mais quem os receba: sem isso, travariam a outbox.
            migrationBuilder.Sql("""DELETE FROM "OutboxMensagens" WHERE "Tipo" = 'LembreteDeConsulta' AND "PublicadoEm" IS NULL""");

            migrationBuilder.DropIndex(
                name: "IX_Consultas_LembretesPendentes",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "LembrarEm",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "LembreteEnviadoEm",
                table: "Consultas");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LembrarEm",
                table: "Consultas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LembreteEnviadoEm",
                table: "Consultas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Consultas_LembretesPendentes",
                table: "Consultas",
                column: "LembrarEm",
                filter: "\"LembreteEnviadoEm\" IS NULL AND \"LembrarEm\" IS NOT NULL");
        }
    }
}
