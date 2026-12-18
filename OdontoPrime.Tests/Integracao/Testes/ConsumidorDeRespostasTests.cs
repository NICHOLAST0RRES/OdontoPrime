using System.Text;
using Microsoft.Extensions.DependencyInjection;
using OdontoPrime.Application;
using OdontoPrime.Infra.Mensageria;
using OdontoPrime.Infra.Mensageria.Inbox;
using RabbitMQ.Client;

namespace OdontoPrime.Tests;

// Protege o caminho pelo RabbitMQ de verdade: uma resposta publicada na exchange, como o Gestão
// publica, chega na consulta; e uma mensagem que não dá pra ler vai pra DLQ do Atendimento em
// vez de travar a fila.
[Collection(ColecaoDeIntegracao.Nome)]
public class ConsumidorDeRespostasTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    [Fact]
    public async Task Resposta_publicada_no_RabbitMQ_chega_na_consulta()
    {
        var (pacienteId, dentistaId) = await CriarPacienteEDentistaAsync();
        var domingo10h = NaClinica(10, 11, 10);
        var consultaId = await AgendarAsync(pacienteId, dentistaId, domingo10h);

        await using var conexao = await ConectarAsync();
        await using var canal = await conexao.CreateChannelAsync(cancellationToken: Ct);
        await PrepararFilasAsync(canal);

        await RodandoOConsumidorAsync(async () =>
        {
            await PublicarAsync(canal, RoutingKeys.PresencaConfirmada,
                ProcessadorDeRespostasTests.Json(Guid.NewGuid(), consultaId, domingo10h));

            Assert.True(await EsperarAsync(async () => (await ConsultaAsync(consultaId)).PresencaConfirmadaEm is not null),
                "A confirmação não chegou na consulta");
        });
    }

    [Fact]
    public async Task Mensagem_que_nao_da_pra_ler_vai_pra_DLQ()
    {
        await using var conexao = await ConectarAsync();
        await using var canal = await conexao.CreateChannelAsync(cancellationToken: Ct);
        await PrepararFilasAsync(canal);

        await RodandoOConsumidorAsync(async () =>
        {
            await PublicarAsync(canal, RoutingKeys.PresencaConfirmada, Encoding.UTF8.GetBytes("isso não é json"));

            BasicGetResult? morta = null;
            Assert.True(await EsperarAsync(async () =>
            {
                morta = await canal.BasicGetAsync(ConsumidorDeRespostas.FilaDeMortas, autoAck: true, Ct);
                return morta is not null;
            }), "A mensagem inválida não chegou na DLQ");

            Assert.Equal("isso não é json", Encoding.UTF8.GetString(morta!.Body.Span));
        });
    }

    // ---------- Apoio ----------

    private async Task<IConnection> ConectarAsync()
        => await new ConnectionFactory { Uri = new Uri(Infra.RabbitMqConnectionString) }.CreateConnectionAsync(Ct);

    // Declara as filas antes de publicar (sem fila ligada, o RabbitMQ descarta) e limpa o que sobrou.
    private static async Task PrepararFilasAsync(IChannel canal)
    {
        await ConsumidorDeRespostas.DeclararTopologiaAsync(canal, Ct);
        await canal.QueuePurgeAsync(ConsumidorDeRespostas.Fila, Ct);
        await canal.QueuePurgeAsync(ConsumidorDeRespostas.FilaDeMortas, Ct);
    }

    private static async Task PublicarAsync(IChannel canal, string routingKey, byte[] corpo)
        => await canal.BasicPublishAsync(PublicadorRabbitMq.NomeDaExchange, routingKey, mandatory: false,
            basicProperties: new BasicProperties { ContentType = "application/json" }, body: corpo, cancellationToken: Ct);

    // No teste o consumidor não sobe sozinho (AppDeTeste): liga, roda o teste e desliga.
    private async Task RodandoOConsumidorAsync(Func<Task> teste)
    {
        using var consumidor = ActivatorUtilities.CreateInstance<ConsumidorDeRespostas>(Infra.App.Services);
        await consumidor.StartAsync(Ct);
        try
        {
            await teste();
        }
        finally
        {
            await consumidor.StopAsync(CancellationToken.None);
        }
    }

    // O consumidor trabalha em outra thread: espera até 10s pela condição.
    private static async Task<bool> EsperarAsync(Func<Task<bool>> condicao)
    {
        for (var tentativa = 0; tentativa < 50; tentativa++)
        {
            if (await condicao()) return true;
            await Task.Delay(200, Ct);
        }
        return false;
    }
}
