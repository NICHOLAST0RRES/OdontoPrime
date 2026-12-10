using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Data.Configurations;

public class UsuarioConfiguration : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        builder.ToTable("Usuarios");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Login).HasMaxLength(50).IsRequired();
        builder.HasIndex(u => u.Login).IsUnique();
        builder.Property(u => u.Nome).HasMaxLength(100).IsRequired();
        builder.Property(u => u.SenhaHash).IsRequired();
    }
    
}