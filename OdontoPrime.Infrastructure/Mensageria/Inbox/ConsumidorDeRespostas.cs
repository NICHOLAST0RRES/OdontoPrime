using OdontoPrime.Application;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace OdontoPrime.Infra.Mensageria.Inbox;

// O primeiro consumidor do Atendimento: ouve as respostas do paciente que o Gestão publica.
// Uma fila só, ligada às três routing keys; o processador escolhe o evento pela routing key.
// A mensagem só sai da fila (ack) depois que o banco confirmou a transação.
public class ConsumidorDeRespostas : BackgroundService
{
    public const string Fila = "clinica.atendimento.respostas-do-paciente";

    // DLX e DLQ próprias do Atendimento: as mensagens mortas daqui não se misturam com as do Gestão.
    public const string DeadLetterExchange = "clinica.atendimento.dlx";
    public const string FilaDeMortas = "clinica.atendimento.dlq";

    public static readonly string[] RoutingKeysOuvidas =
    [
        RoutingKeys.PresencaConfirmada,
        RoutingKeys.RemarcacaoSolicitada,
        RoutingKeys.CancelamentoSolicitado
    ];

    private const int MaximoDeTentativas = 3;
    private static readonly TimeSpan EsperaParaReconectar = TimeSpan.FromSeconds(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ConsumidorDeRespostas> _logger;
    private IConnection? _conexao;
    private IChannel? _canal;

    public ConsumidorDeRespostas(IServiceScopeFactory scopeFactory, IConfiguration configuration,
        ILogger<ConsumidorDeRespostas> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // O RabbitMQ pode subir depois da API: tenta até conseguir a primeira conexão.
        // Depois dela, a recuperação automática do cliente reconecta e recria fila e consumidor.
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConectarAsync(stoppingToken);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning("RabbitMQ indisponível pro consumidor de respostas, nova tentativa em {Segundos}s: {Erro}",
                    EsperaParaReconectar.TotalSeconds, ex.Message);
                await FecharAsync();
                await Task.Delay(EsperaParaReconectar, stoppingToken);
            }
        }
    }

    private async Task ConectarAsync(CancellationToken ct)
    {
        var fabrica = new ConnectionFactory
        {
            Uri = new Uri(_configuration["RabbitMq:ConnectionString"]!),
            ClientProvidedName = "odontoprime-atendimento-respostas"
        };

        _conexao = await fabrica.CreateConnectionAsync(ct);
        _canal = await _conexao.CreateChannelAsync(cancellationToken: ct);

        await DeclararTopologiaAsync(_canal, ct);

        // Uma mensagem por vez: a próxima só chega depois do ack da anterior.
        await _canal.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: ct);

        var consumidor = new AsyncEventingBasicConsumer(_canal);
        consumidor.ReceivedAsync += AoReceberAsync;
        await _canal.BasicConsumeAsync(Fila, autoAck: false, consumer: consumidor, cancellationToken: ct);

        _logger.LogInformation("Consumidor de respostas ouvindo a fila {Fila}", Fila);
    }

    // Fila durável (o RabbitMQ 4 não aceita fila transitória compartilhada), com a DLQ do Atendimento.
    internal static async Task DeclararTopologiaAsync(IChannel canal, CancellationToken ct = default)
    {
        await canal.ExchangeDeclareAsync(PublicadorRabbitMq.NomeDaExchange, ExchangeType.Topic,
            durable: true, autoDelete: false, cancellationToken: ct);

        await canal.ExchangeDeclareAsync(DeadLetterExchange, ExchangeType.Fanout,
            durable: true, autoDelete: false, cancellationToken: ct);
        await canal.QueueDeclareAsync(FilaDeMortas, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: ct);
        await canal.QueueBindAsync(FilaDeMortas, DeadLetterExchange, routingKey: "", cancellationToken: ct);

        await canal.QueueDeclareAsync(Fila, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-dead-letter-exchange"] = DeadLetterExchange },
            cancellationToken: ct);

        foreach (var routingKey in RoutingKeysOuvidas)
        {
            await canal.QueueBindAsync(Fila, PublicadorRabbitMq.NomeDaExchange, routingKey, cancellationToken: ct);
        }
    }

    private async Task AoReceberAsync(object sender, BasicDeliverEventArgs entrega)
    {
        var canal = _canal!;

        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                // Escopo novo a cada tentativa: um DbContext que falhou não é reaproveitado.
                using var escopo = _scopeFactory.CreateScope();
                var processador = escopo.ServiceProvider.GetRequiredService<ProcessadorDeRespostas>();

                var resultado = await processador.ProcessarAsync(entrega.RoutingKey, entrega.Body);

                await canal.BasicAckAsync(entrega.DeliveryTag, multiple: false);
                _logger.LogInformation("Mensagem {RoutingKey} processada: {Resultado}", entrega.RoutingKey, resultado);
                return;
            }
            catch (MensagemInvalidaException ex)
            {
                // Tentar de novo não conserta uma mensagem inválida: vai direto pra DLQ.
                _logger.LogError(ex, "Mensagem {RoutingKey} inválida, enviada pra DLQ", entrega.RoutingKey);
                await canal.BasicNackAsync(entrega.DeliveryTag, multiple: false, requeue: false);
                return;
            }
            catch (Exception ex) when (tentativa < MaximoDeTentativas)
            {
                // Falha passageira (banco reiniciando, por exemplo): espera um pouco mais a cada vez.
                _logger.LogWarning(ex, "Falha ao processar {RoutingKey} (tentativa {Tentativa} de {Maximo})",
                    entrega.RoutingKey, tentativa, MaximoDeTentativas);
                await Task.Delay(TimeSpan.FromSeconds(tentativa));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Mensagem {RoutingKey} falhou {Maximo} vezes, enviada pra DLQ",
                    entrega.RoutingKey, MaximoDeTentativas);
                await canal.BasicNackAsync(entrega.DeliveryTag, multiple: false, requeue: false);
                return;
            }
        }
    }

    private async Task FecharAsync()
    {
        try
        {
            if (_canal is not null) await _canal.DisposeAsync();
            if (_conexao is not null) await _conexao.DisposeAsync();
        }
        catch
        {
            // a conexão já estava morta
        }

        _canal = null;
        _conexao = null;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await FecharAsync();
    }
}
