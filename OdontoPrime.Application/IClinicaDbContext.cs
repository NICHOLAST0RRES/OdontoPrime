using Microsoft.EntityFrameworkCore;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Application;

public interface IClinicaDbContext
{
    
    DbSet<Usuario> Usuarios { get; }
    DbSet<Paciente> Pacientes { get; }
    DbSet<Profissional> Profissionais { get; }
    DbSet<Consulta> Consultas { get; }
    DbSet<TipoAtendimento> TiposAtendimento { get; }
    DbSet<Bloqueio> Bloqueios { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}