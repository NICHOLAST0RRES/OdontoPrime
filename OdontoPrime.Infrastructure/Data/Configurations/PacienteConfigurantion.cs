using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Data.Configurations;

public class PacienteConfiguration : IEntityTypeConfiguration<Paciente>
{
    public void Configure(EntityTypeBuilder<Paciente> builder)
    {
        builder.ToTable("Pacientes");
        
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Nome).HasMaxLength(150).IsRequired();
        builder.Property(p => p.Cpf).HasMaxLength(11).IsRequired();
        builder.HasIndex(p => p.Cpf).IsUnique();
        // Índice sem unicidade: mãe e filho podem ter o mesmo telefone.
        builder.Property(p => p.TelefoneNormalizado).HasMaxLength(13);
        builder.HasIndex(p => p.TelefoneNormalizado);
        builder.HasQueryFilter(p => p.Ativo);

        
    }
}