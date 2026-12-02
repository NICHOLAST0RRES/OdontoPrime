namespace OdontoPrime.Api.Dtos.Agenda;

// Início e fim em UTC. Quem mostra (a tela, o agente) converte pro horário da clínica.
public record HorarioLivreResponseDTO
{
    public Guid ProfissionalId { get; set; }
    public string ProfissionalNome { get; set; } = null!;
    public DateTime Inicio { get; set; }
    public DateTime Fim { get; set; }
}
