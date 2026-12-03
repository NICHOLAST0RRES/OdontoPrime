using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdontoPrime.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaRegistroDaConsulta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            
            migrationBuilder.AddColumn<DateTime>(
                name: "AgendadaEm",
                table: "Consultas",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "CanceladaEm",
                table: "Consultas",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.InsertData(
                table: "StatusConsultas",
                columns: new[] { "Id", "Nome" },
                values: new object[] { 4, "Faltou" });
            
            
            // Consultas antigas: a melhor aproximação de "quando foi marcada" é quando a linha foi gravada.
            migrationBuilder.Sql("""UPDATE "Consultas" SET "AgendadaEm" = "CriadoEm";""");

// Canceladas antigas: a última alteração é a melhor aproximação de "quando foi cancelada".
            migrationBuilder.Sql("""
                                 UPDATE "Consultas"
                                 SET "CanceladaEm" = COALESCE("AtualizadoEm", "CriadoEm")
                                 WHERE "StatusConsultaId" = 3;
                                 """);

// O default (ano 1) só servia pras linhas que já existiam.
            migrationBuilder.Sql("""ALTER TABLE "Consultas" ALTER COLUMN "AgendadaEm" DROP DEFAULT;""");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "StatusConsultas",
                keyColumn: "Id",
                keyValue: 4);

            migrationBuilder.DropColumn(
                name: "AgendadaEm",
                table: "Consultas");

            migrationBuilder.DropColumn(
                name: "CanceladaEm",
                table: "Consultas");
        }
    }
}
