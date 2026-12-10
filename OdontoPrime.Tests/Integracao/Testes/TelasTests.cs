using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace OdontoPrime.Tests;

// Função: conferir, como um navegador, que as telas da recepção exigem login e que a página de login fica aberta.
// Protege: telas acessíveis sem login (dados de pacientes expostos) e uma página de login que exige login,
// o que trancaria todo mundo do lado de fora.
[Collection(ColecaoDeIntegracao.Nome)]
public class TelasTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    [Fact]
    public async Task Tela_da_recepcao_sem_login_manda_pro_login()
    {
        var navegador = Infra.App.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var resposta = await navegador.GetAsync("/Consultas", Ct);

        Assert.Equal(HttpStatusCode.Redirect, resposta.StatusCode);
        Assert.Contains("/Login", resposta.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Pagina_de_login_abre_sem_login()
    {
        var navegador = Infra.App.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var resposta = await navegador.GetAsync("/Login", Ct);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }
}
