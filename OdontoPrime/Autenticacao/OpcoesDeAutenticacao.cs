using System.ComponentModel.DataAnnotations;

namespace OdontoPrime.Autenticacao;

public class OpcoesDeAutenticacao
{
    public const string Secao = "Autenticacao";

    // Segredo que assina os tokens. Nunca no appsettings: user-secrets no Rider, variável de ambiente no compose.
    [Required, MinLength(32)]
    public string ChaveDeAssinatura { get; set; } = "";

    public string Emissor { get; set; } = "OdontoPrime";
    public string Audiencia { get; set; } = "OdontoPrime";
    public int HorasDoTokenDeFuncionario { get; set; } = 8;    // um turno
    public int MinutosDoTokenDePaciente { get; set; } = 60;

    // Chave que o Gestão manda pra pedir token de paciente. Vazia = rota fechada. Nunca no appsettings.
    public string? ChaveDoGestao { get; set; }

    // Só usada pra criar a "recepcao" num banco sem nenhum usuário.
    public string? SenhaDoUsuarioInicial { get; set; }
}