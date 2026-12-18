using System.Text.Json;
using Clinica.Contratos;
using OdontoPrime.Infra.Mensageria;

namespace OdontoPrime.Tests;

// Protege a leitura dos eventos que o Gestão (Java) publica: os arquivos em Contratos/ têm o
// formato exato do Jackson, inclusive a fração de segundo com 9 dígitos do OffsetDateTime.now(),
// e o .NET precisa ler os quatro campos sem perder nenhum.
public class ContratoDasRespostasTests
{
    private static readonly TimeSpan Salvador = TimeSpan.FromHours(-3);
    private static readonly Guid Consulta = Guid.Parse("0199f000-0000-7000-8000-000000000001");
    private static readonly DateTimeOffset DataHora = new(2026, 10, 11, 10, 0, 0, Salvador);
    private static readonly DateTimeOffset OcorridoEm = new(2026, 10, 9, 18, 30, 15, 123, Salvador);

    [Fact]
    public void Le_a_PresencaConfirmada_do_Gestao()
    {
        var evento = Ler<PresencaConfirmada>("presenca-confirmada.json");

        Assert.Equal(Guid.Parse("0199f000-0000-7000-8000-0000000000a1"), evento.EventoId);
        Assert.Equal(Consulta, evento.ConsultaId);
        Assert.Equal(DataHora, evento.DataHora);
        AssertQuaseIgual(OcorridoEm, evento.OcorridoEm);   // 9 dígitos viram 7 no .NET
    }

    [Fact]
    public void Le_a_RemarcacaoSolicitada_do_Gestao()
    {
        var evento = Ler<RemarcacaoSolicitada>("remarcacao-solicitada.json");

        Assert.Equal(Guid.Parse("0199f000-0000-7000-8000-0000000000a2"), evento.EventoId);
        Assert.Equal(Consulta, evento.ConsultaId);
        Assert.Equal(DataHora, evento.DataHora);
        AssertQuaseIgual(OcorridoEm, evento.OcorridoEm);
    }

    [Fact]
    public void Le_o_CancelamentoSolicitado_do_Gestao()
    {
        var evento = Ler<CancelamentoSolicitado>("cancelamento-solicitado.json");

        Assert.Equal(Guid.Parse("0199f000-0000-7000-8000-0000000000a3"), evento.EventoId);
        Assert.Equal(Consulta, evento.ConsultaId);
        Assert.Equal(DataHora, evento.DataHora);
        AssertQuaseIgual(OcorridoEm, evento.OcorridoEm);
    }

    // O .NET guarda até 7 casas da fração de segundo: a diferença pro contrato fica abaixo de 1 ms.
    private static void AssertQuaseIgual(DateTimeOffset esperado, DateTimeOffset lido)
        => Assert.True(Math.Abs((esperado - lido).TotalMilliseconds) < 1, $"Esperado {esperado:O}, lido {lido:O}");

    // Com as mesmas opções que o consumidor usa.
    private static T Ler<T>(string arquivo)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Contratos", arquivo));
        return JsonSerializer.Deserialize<T>(json, OpcoesJsonMensageria.Padrao)!;
    }
}
