using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OdontoPrime.Application;
using OdontoPrime.Domain;
using OdontoPrime.Domain.Models;
using OdontoPrime.Infra.Mensageria.Inbox;
using OdontoPrime.Infra.Mensageria.Outbox;

namespace OdontoPrime.Data;

public class AppDbContext : DbContext , IClinicaDbContext
{
    
    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        const int tentativas = 5;

        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                return await base.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException
                                               {
                                                   SqlState: PostgresErrorCodes.ExclusionViolation,
                                                   ConstraintName: "EX_Consultas_SemSobreposicao"
                                               })
            {
                throw new HorarioOcupadoException(ex);
            }
            catch (Exception ex) when (tentativa < tentativas && EhDeadlock(ex))
            {
                // O Postgres desfez a transação inteira pra quebrar o impasse. Tentar de novo é seguro:
                // o EF mantém as entidades como novas, e a nova tentativa enxerga quem venceu.
                // A espera aleatória evita que as vítimas colidam de novo no mesmo instante.
                var espera = TimeSpan.FromMilliseconds(Random.Shared.Next(10, 50) * tentativa);
                await Task.Delay(espera, cancellationToken);
            }
        }
    }

// O Npgsql trata deadlock como erro transitório e o embrulha numa InvalidOperationException,
// por cima da DbUpdateException. Por isso procuramos o 40P01 em toda a cadeia.
    private static bool EhDeadlock(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected })
                return true;
        }
        return false;
    }
    
    //ctor
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }
    
    //on model create que chama o Configuration que pega os detalhes de cada entidade
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(ISoftDelete).IsAssignableFrom(entityType.ClrType))
            {
                var parametro = Expression.Parameter(entityType.ClrType, "e");
                var propriedade = Expression.Property(parametro, nameof(ISoftDelete.Ativo));
                var lambda = Expression.Lambda(propriedade, parametro);

                modelBuilder.Entity(entityType.ClrType).HasQueryFilter(lambda);
            }
        }
    }
    
    // tables 

    
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    
    public DbSet<Paciente> Pacientes => Set<Paciente>();
    
    public DbSet<Convenio> Convenios => Set<Convenio>();
    
    public DbSet<OutboxMensagem> OutboxMensagens => Set<OutboxMensagem>();
    public DbSet<InboxMensagem> InboxMensagens => Set<InboxMensagem>();
    public DbSet<Profissional> Profissionais { get; set; }
    public DbSet<TipoProfissional> TipoProfissionais { get; set; }
    
    public DbSet<Bloqueio> Bloqueios => Set<Bloqueio>();
    
    public DbSet<Consulta> Consultas { get; set; }
    
    public DbSet<TipoAtendimento> TiposAtendimento => Set<TipoAtendimento>();


    
    

        

}

    
