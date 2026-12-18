using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OdontoPrime.Infra.Mensageria.Inbox;

namespace OdontoPrime.Data.Configurations;

public class InboxMensagemConfiguration : IEntityTypeConfiguration<InboxMensagem>
{
    public void Configure(EntityTypeBuilder<InboxMensagem> builder)
    {
        builder.ToTable("InboxMensagens");

        // A chave é o id que vem no evento, não um id nosso: é ela que barra o repetido.
        builder.HasKey(m => m.EventoId);
        builder.Property(m => m.EventoId).ValueGeneratedNever();

        builder.Property(m => m.Tipo).HasMaxLength(100).IsRequired();
        builder.Property(m => m.Resultado).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(m => m.ProcessadaEm).IsRequired();
    }
}
