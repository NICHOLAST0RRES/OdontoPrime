using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Infra.Interceptors;

public class TravaDaAgendaInterceptor : DbTransactionInterceptor
{
    public override async ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        var context = eventData.Context;
        if (context is null)
        {
            return result;
        }

        var chaves = context.ChangeTracker.Entries<Consulta>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .Select(e => ChaveDoDentista(e.Entity.ProfissionalId))
            .Distinct()
            .Order()   // sempre na mesma ordem: duas transações nunca pegam as travas cruzadas
            .ToList();

        foreach (var chave in chaves)
        {
            await using var comando = connection.CreateCommand();
            comando.Transaction = result;
            comando.CommandText = "SELECT pg_advisory_xact_lock(@chave)";

            var parametro = comando.CreateParameter();
            parametro.ParameterName = "chave";
            parametro.Value = chave;
            comando.Parameters.Add(parametro);

            await comando.ExecuteNonQueryAsync(cancellationToken);
        }

        return result;
    }

    // A trava do Postgres pede um bigint. Os 8 primeiros bytes do Guid bastam:
    // uma colisão entre dois dentistas só faria um esperar o outro, sem erro.
    private static long ChaveDoDentista(Guid profissionalId)
        => BitConverter.ToInt64(profissionalId.ToByteArray(), 0);
}