using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace OdontoPrime.Mpc;

// Decide o que o modelo vê quando uma ferramenta falha.
// Regra do domínio passa como está; entrada mal formada vira uma dica de correção;
// falha inesperada vira um código de rastreio, e o detalhe fica só no log.
public static class TradutorDeErrosDoMcp
{
    public static CallToolResult Traduzir(Exception ex, string? ferramenta, IServiceProvider? servicos)
    {
        switch (ex)
        {
            case McpException:
                return Erro(ex.Message);

            case ArgumentException or JsonException or FormatException:
                return Erro($"Parâmetros inválidos em {ferramenta}: {ex.Message} " +
                            "Confira os nomes e formatos na descrição da ferramenta (datas em AAAA-MM-DD).");

            default:
                var codigo = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N")[..12];

                servicos?.GetService<ILoggerFactory>()
                    ?.CreateLogger("OdontoPrime.Mcp")
                    .LogError(ex, "Falha inesperada na ferramenta {Ferramenta}. Código {Codigo}.", ferramenta, codigo);

                return Erro($"Erro interno ao executar {ferramenta}. Informe o código {codigo} ao suporte.");
        }
    }

    private static CallToolResult Erro(string mensagem) => new()
    {
        Content = [new TextContentBlock { Text = mensagem }],
        IsError = true
    };
}
