using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace OdontoPrime.Tests;




[Collection(ColecaoDeIntegracao.Nome)]
public class ServidorMcpTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    [Fact]
    public async Task Lista_as_ferramentas_da_agenda()
    {
        await using var cliente = await ConectarAsync();

        var ferramentas = await cliente.ListToolsAsync(cancellationToken: Ct);

        var nomes = ferramentas.Select(f => f.Name).ToList();
        Assert.Contains("listar_dentistas", nomes);
        Assert.Contains("buscar_horarios_livres", nomes);
    }

    [Fact]
    public async Task Horarios_livres_vem_no_fuso_da_clinica()
    {
        await CriarPacienteEDentistaAsync();   // dentista com jornada ampla
        await using var cliente = await ConectarAsync();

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
        await using var cliente = await ConectarAsync();

        var resultado = await cliente.CallToolAsync("buscar_horarios_livres", new Dictionary<string, object?>
        {
            ["dataInicial"] = "2026-10-12",
            ["dataFinal"] = "2026-10-30",      // 19 dias: passa do limite de 7
            ["tipoAtendimento"] = 1
        }, cancellationToken: Ct);

        Assert.True(resultado.IsError);
        Assert.Contains("7 dias", Texto(resultado));
    }

    // ---------- Apoio ----------

    private async Task<McpClient> ConectarAsync()
    {
        var http = Infra.App.CreateClient();
        var transporte = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp") },
            http);

        return await McpClient.CreateAsync(transporte, cancellationToken: Ct);
    }

    private static string Texto(CallToolResult resultado)
        => string.Concat(resultado.Content.OfType<TextContentBlock>().Select(c => c.Text));
}