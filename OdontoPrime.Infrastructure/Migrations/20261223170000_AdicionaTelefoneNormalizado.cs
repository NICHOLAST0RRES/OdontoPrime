using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OdontoPrime.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaTelefoneNormalizado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TelefoneNormalizado",
                table: "Pacientes",
                type: "character varying(13)",
                maxLength: 13,
                nullable: true);

            // Mesma regra do Telefones.Normalizar, em SQL, pros pacientes que já estavam no banco.
            migrationBuilder.Sql("""
                UPDATE "Pacientes" AS p
                SET "TelefoneNormalizado" = n.valor
                FROM (
                    SELECT "Id",
                           CASE
                               WHEN btrim("Telefone") LIKE '+%' THEN regexp_replace("Telefone", '\D', '', 'g')
                               WHEN length(ltrim(regexp_replace("Telefone", '\D', '', 'g'), '0')) IN (10, 11)
                                   THEN '55' || ltrim(regexp_replace("Telefone", '\D', '', 'g'), '0')
                               ELSE ltrim(regexp_replace("Telefone", '\D', '', 'g'), '0')
                           END AS valor
                    FROM "Pacientes"
                ) AS n
                WHERE p."Id" = n."Id"
                  AND n.valor LIKE '55%'
                  AND length(n.valor) IN (12, 13);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Pacientes_TelefoneNormalizado",
                table: "Pacientes",
                column: "TelefoneNormalizado");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Pacientes_TelefoneNormalizado",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "TelefoneNormalizado",
                table: "Pacientes");
        }
    }
}
