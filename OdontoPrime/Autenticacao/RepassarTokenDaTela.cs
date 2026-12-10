using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;

namespace OdontoPrime.Autenticacao;

// Pendura o JWT da recepção logada em cada chamada que as telas fazem à própria API.
// O token fica dentro do cookie (criptografado pelo ASP.NET): o navegador e o JavaScript nunca o veem.
public class RepassarTokenDaTela(IHttpContextAccessor acessor) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var contexto = acessor.HttpContext;

        if (contexto is not null && request.Headers.Authorization is null)
        {
            var token = await contexto.GetTokenAsync(Esquemas.Telas, Esquemas.NomeDoTokenNoCookie);
            if (!string.IsNullOrEmpty(token))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
