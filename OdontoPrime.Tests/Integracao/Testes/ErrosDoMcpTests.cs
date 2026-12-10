namespace OdontoPrime.Tests;

// Função: mandar chamadas mal formadas pelo MCP e conferir que o erro ajuda o modelo a se corrigir.
// Protege: parâmetro faltando ou data em formato errado chegando ao modelo como "An error occurred invoking...".
[Collection(ColecaoDeIntegracao.Nome)]
public class ErrosDoMcpTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    [Fact]
    public async Task Parametro_obrigatorio_faltando_diz_qual_e()
    {
        await using var cliente = await ConectarMcpAsync(ClienteDeFuncionario());

        var resultado = await cliente.CallToolAsync("buscar_horarios_livres", new Dictionary<string, object?>
        {
            ["dataFinal"] = "2026-10-12",
            ["tipoAtendimento"] = 1
        }, cancellationToken: Ct);

        Assert.True(resultado.IsError);
        Assert.Contains("dataInicial", Texto(resultado));
    }

    [Fact]
    public async Task Data_em_formato_errado_diz_o_formato_certo()
    {
        await using var cliente = await ConectarMcpAsync(ClienteDeFuncionario());

        var resultado = await cliente.CallToolAsync("buscar_horarios_livres", new Dictionary<string, object?>
        {
            ["dataInicial"] = "12/10/2026",   // formato brasileiro: a ferramenta pede AAAA-MM-DD
            ["dataFinal"] = "2026-10-12",
            ["tipoAtendimento"] = 1
        }, cancellationToken: Ct);

        Assert.True(resultado.IsError);
        Assert.Contains("AAAA-MM-DD", Texto(resultado));
    }
}
