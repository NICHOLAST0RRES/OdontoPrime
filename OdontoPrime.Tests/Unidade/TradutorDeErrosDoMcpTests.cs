using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using OdontoPrime.Mpc;

namespace OdontoPrime.Tests;

// Função: testar a tradução de erros do MCP direto, sem subir a API.
// Protege: detalhe interno vazando pro modelo numa falha inesperada,
// e a mensagem de uma regra do domínio sendo trocada por uma genérica.
public class TradutorDeErrosDoMcpTests
{
    [Fact]
    public void Falha_inesperada_nao_vaza_detalhe_e_traz_codigo()
    {
        var resultado = TradutorDeErrosDoMcp.Traduzir(
            new InvalidOperationException("relation \"Consultas\" does not exist"), "agendar", servicos: null);

        var texto = Texto(resultado);
        Assert.True(resultado.IsError);
        Assert.DoesNotContain("Consultas", texto);   // nada do banco chega ao modelo
        Assert.Contains("código", texto);            // mas há como achar o erro no log
    }

    [Fact]
    public void Erro_de_regra_mantem_a_mensagem_do_dominio()
    {
        var resultado = TradutorDeErrosDoMcp.Traduzir(
            new McpException("Consulta não encontrada."), "cancelar", servicos: null);

        Assert.True(resultado.IsError);
        Assert.Equal("Consulta não encontrada.", Texto(resultado));
    }

    private static string Texto(CallToolResult resultado)
        => string.Concat(resultado.Content.OfType<TextContentBlock>().Select(c => c.Text));
}
