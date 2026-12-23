using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace OdontoPrime.Autenticacao;

// Identifica o Gestão pela chave no cabeçalho. Só é consultado onde uma política pede este esquema.
public class ChaveDoGestaoHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> esquema,
    ILoggerFactory logs,
    UrlEncoder codificador,
    IOptions<OpcoesDeAutenticacao> opcoes)
    : AuthenticationHandler<AuthenticationSchemeOptions>(esquema, logs, codificador)
{
    public const string Cabecalho = "X-Chave-Do-Gestao";
    public const string NomeDoServico = "gestao";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(Cabecalho, out var recebida))
            return Task.FromResult(AuthenticateResult.NoResult());

        // Sem chave configurada, a rota fica fechada: nem uma chave vazia passa.
        var esperada = opcoes.Value.ChaveDoGestao;
        if (string.IsNullOrEmpty(esperada) || !MesmaChave(recebida.ToString(), esperada))
            return Task.FromResult(AuthenticateResult.Fail("Chave do Gestão inválida."));

        var identidade = new ClaimsIdentity(
            [new Claim(TiposDeClaim.Nome, NomeDoServico), new Claim(TiposDeClaim.Perfil, Perfis.Servico)],
            Scheme.Name, TiposDeClaim.Nome, TiposDeClaim.Perfil);

        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identidade), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    // Tempo constante: não para no primeiro caractere diferente, então o tempo de resposta não entrega a chave aos poucos.
    private static bool MesmaChave(string recebida, string esperada) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(recebida), Encoding.UTF8.GetBytes(esperada));
}
