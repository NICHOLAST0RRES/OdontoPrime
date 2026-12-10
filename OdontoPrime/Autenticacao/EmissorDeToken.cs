using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace OdontoPrime.Autenticacao;

public record TokenEmitido (string Token, DateTimeOffset ExpiraEm);

public class EmissorDeToken(IOptions<OpcoesDeAutenticacao> opcoes, TimeProvider relogio)
{
    private readonly OpcoesDeAutenticacao _opcoes = opcoes.Value;

    public TokenEmitido ParaFuncionario(Guid usuarioId, string nome) =>
        Emitir(TimeSpan.FromHours(_opcoes.HorasDoTokenDeFuncionario),
            new Claim(JwtRegisteredClaimNames.Sub, usuarioId.ToString()),
            new Claim(TiposDeClaim.Nome, nome),
            new Claim(TiposDeClaim.Perfil, Perfis.Funcionario));

    // O escopo do paciente está no token: nenhuma ferramenta recebe "qual paciente" como parâmetro.
    public TokenEmitido ParaPaciente(Guid pacienteId) =>
        Emitir(TimeSpan.FromMinutes(_opcoes.MinutosDoTokenDePaciente),
            new Claim(JwtRegisteredClaimNames.Sub, pacienteId.ToString()),
            new Claim(TiposDeClaim.Perfil, Perfis.Paciente),
            new Claim(TiposDeClaim.PacienteId, pacienteId.ToString()));

    private TokenEmitido Emitir(TimeSpan validade, params Claim[] claims)
    {
        var agora = relogio.GetUtcNow();
        var expiraEm = agora + validade;

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _opcoes.Emissor,
            Audience = _opcoes.Audiencia,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = agora.UtcDateTime,
            NotBefore = agora.UtcDateTime,
            Expires = expiraEm.UtcDateTime,
            SigningCredentials = new SigningCredentials(Chave(_opcoes), SecurityAlgorithms.HmacSha256)
        });

        return new TokenEmitido(token, expiraEm);
    }

    public static TokenValidationParameters ParametrosDeValidacao(OpcoesDeAutenticacao opcoes, TimeProvider relogio) => new()
    {
        ValidIssuer = opcoes.Emissor,
        ValidAudience = opcoes.Audiencia,
        IssuerSigningKey = Chave(opcoes),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        RoleClaimType = TiposDeClaim.Perfil,
        NameClaimType = TiposDeClaim.Nome,
        // Validade conferida no relógio da aplicação, não no da máquina.
        LifetimeValidator = (inicio, fim, _, _) =>
        {
            var agora = relogio.GetUtcNow().UtcDateTime;
            return (inicio is null || inicio <= agora) && fim is not null && fim > agora;
        }
    };

    private static SymmetricSecurityKey Chave(OpcoesDeAutenticacao opcoes)
        => new(Encoding.UTF8.GetBytes(opcoes.ChaveDeAssinatura));
}