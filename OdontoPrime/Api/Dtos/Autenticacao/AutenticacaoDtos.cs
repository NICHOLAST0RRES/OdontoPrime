using System.ComponentModel.DataAnnotations;

namespace OdontoPrime.Api.Dtos.Autenticacao;

public class AutenticacaoDtos
{
    public record LoginRequestDTO([Required] string Login, [Required] string Senha);

    public record TokenResponseDTO(string Token, DateTimeOffset ExpiraEm);

    public record TokenPacienteRequestDTO([Required] Guid PacienteId);

    public record TokenPorTelefoneRequestDTO([Required] string Telefone);
}