using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OdontoPrime.Autenticacao;

namespace OdontoPrime.Tests;

// Função: conversar com a API por um cliente MCP de verdade, pelo endereço /mcp, e conferir quem pode conversar.
// Protege: servidor MCP fora do ar ou sem as ferramentas, horários em UTC em vez do fuso da clínica,
// erros de validação chegando ao modelo como falha genérica, /mcp aberto sem token
// e paciente sem acesso ao MCP (o agente da Fase 4 depende disso).
// Relógio padrão: sexta, 09/10, 10h na clínica. A busca é na segunda, 12/10.
[Collection(ColecaoDeIntegracao.Nome)]
public class ServidorMcpTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    [Fact]
    public async Task Lista_as_ferramentas_da_agenda()
    {
        await using var cliente = await ConectarAsync(ClienteDeFuncionario());

        var ferramentas = await cliente.ListToolsAsync(cancellationToken: Ct);

        var nomes = ferramentas.Select(f => f.Name).ToList();
        Assert.Contains("listar_dentistas", nomes);
        Assert.Contains("buscar_horarios_livres", nomes);
    }

    [Fact]
    public async Task Horarios_livres_vem_no_fuso_da_clinica()
    {
        await CriarPacienteEDentistaAsync();   // dentista com jornada ampla
        await using var cliente = await ConectarAsync(ClienteDeFuncionario());

        var resultado = await cliente.CallToolAsync("buscar_horarios_livres", new Dictionary<string, object?>
        {
            ["dataInicial"] = "2026-10-12",
            ["dataFinal"] = "2026-10-12",
            ["tipoAtendimento"] = 1
        }, cancellationToken: Ct);

        Assert.True(resultado.IsError is null or false, Texto(resultado));
        var texto = Texto(resultado);
        Assert.Contains("2026-10-09", texto);   // hoje na clínica, pro modelo se orientar
        Assert.Contains("-03:00", texto);       // horários no fuso da clínica, não em UTC
    }

    [Fact]
    public async Task Busca_longa_demais_devolve_erro_legivel()
    {
        await using var cliente = await ConectarAsync(ClienteDeFuncionario());

        var resultado = await cliente.CallToolAsync("buscar_horarios_livres", new Dictionary<string, object?>
        {
            ["dataInicial"] = "2026-10-12",
            ["dataFinal"] = "2026-10-30",      // 19 dias: passa do limite de 7
            ["tipoAtendimento"] = 1
        }, cancellationToken: Ct);

        Assert.True(resultado.IsError);
        Assert.Contains("7 dias", Texto(resultado));
    }

    // ---------- Quem pode conversar ----------

    [Fact]
    public async Task Sem_token_o_mcp_responde_401()
    {
        var anonimo = Infra.App.CreateClient();

        // A autorização roda antes do servidor MCP: o conteúdo do pedido nem chega a ser lido.
        var resposta = await anonimo.PostAsync("/mcp", new StringContent("{}", Encoding.UTF8, "application/json"), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Paciente_com_token_lista_as_ferramentas()
    {
        var (pacienteId, _) = await CriarPacienteEDentistaAsync();
        var token = Infra.App.Services.GetRequiredService<EmissorDeToken>().ParaPaciente(pacienteId).Token;
        await using var cliente = await ConectarAsync(ClienteCom(token));

        var ferramentas = await cliente.ListToolsAsync(cancellationToken: Ct);

        Assert.Contains(ferramentas, f => f.Name == "buscar_horarios_livres");
    }

    // ---------- Apoio ----------

    // Recebe o HttpClient já com (ou sem) token: quem chama decide com que identidade conectar.
    private async Task<McpClient> ConectarAsync(HttpClient http)
    {
        var transporte = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp") },
            http);

        return await McpClient.CreateAsync(transporte, cancellationToken: Ct);
    }

    private static string Texto(CallToolResult resultado)
        => string.Concat(resultado.Content.OfType<TextContentBlock>().Select(c => c.Text));
}
