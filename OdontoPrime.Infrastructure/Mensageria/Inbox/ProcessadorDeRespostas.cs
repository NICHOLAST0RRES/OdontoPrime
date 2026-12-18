using System.Text.Json;
using Clinica.Contratos;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OdontoPrime.Application;
using OdontoPrime.Data;

namespace OdontoPrime.Infra.Mensageria.Inbox;

// Aplica uma resposta do paciente vinda do Gestão. O registro no Inbox, a mudança na consulta e,
// no cancelamento, o ConsultaCancelada na outbox vão juntos num SaveChanges só: ou tudo, ou nada.
// Não conhece o RabbitMQ: recebe a routing key e o corpo da mensagem.
public class ProcessadorDeRespostas
{
    private readonly AppDbContext _context;
    private readonly ConsultaService _consultas;
    private readonly TimeProvider _tempo;
    private readonly ILogger<ProcessadorDeRespostas> _logger;

    public ProcessadorDeRespostas(AppDbContext context, ConsultaService consultas, TimeProvider tempo,
        ILogger<ProcessadorDeRespostas> logger)
    {
        _context = context;
        _consultas = consultas;
        _tempo = tempo;
        _logger = logger;
    }

    public async Task<ResultadoDaResposta> ProcessarAsync(string routingKey, ReadOnlyMemory<byte> corpo,
        CancellationToken ct = default)
    {
        var resposta = Ler(routingKey, corpo);

        // Atalho pro caso comum. A garantia de verdade é a chave da tabela, no SaveChanges.
        if (await _context.InboxMensagens.AnyAsync(m => m.EventoId == resposta.EventoId, ct))
        {
            return ResultadoDaResposta.Repetida;
        }

        var agora = _tempo.GetUtcNow().UtcDateTime;
        var registro = new InboxMensagem(resposta.EventoId, resposta.Tipo, ResultadoDaResposta.Aplicada, agora);
        _context.InboxMensagens.Add(registro);

        var consulta = await _context.Consultas.FirstOrDefaultAsync(c => c.Id == resposta.ConsultaId, ct);

        try
        {
            if (consulta is null || !consulta.AceitaRespostaDoLembrete(resposta.DataHoraUtc, agora))
            {
                // O Atendimento tem a palavra final: o evento fica registrado, mas não muda nada.
                registro.MarcarComo(ResultadoDaResposta.Ignorada);
                _logger.LogInformation("{Tipo} da consulta {ConsultaId} ignorado: a consulta mudou depois do lembrete",
                    resposta.Tipo, resposta.ConsultaId);
                await _context.SaveChangesAsync(ct);
                return ResultadoDaResposta.Ignorada;
            }

            switch (resposta.Tipo)
            {
                case nameof(PresencaConfirmada):
                    consulta.ConfirmarPresenca(agora);
                    await _context.SaveChangesAsync(ct);
                    break;

                case nameof(RemarcacaoSolicitada):
                    consulta.RegistrarPedidoDeRemarcacao(agora);
                    await _context.SaveChangesAsync(ct);
                    break;

                case nameof(CancelamentoSolicitado):
                    // O mesmo caminho da tela: a regra do cancelamento e o ConsultaCancelada na outbox.
                    // O CancelarAsync salva o contexto inteiro, então o registro do Inbox vai junto.
                    var cancelamento = await _consultas.CancelarAsync(consulta.Id);
                    if (!cancelamento.Sucesso)
                    {
                        registro.MarcarComo(ResultadoDaResposta.Ignorada);
                        await _context.SaveChangesAsync(ct);
                        return ResultadoDaResposta.Ignorada;
                    }
                    break;
            }

            _logger.LogInformation("{Tipo} aplicado na consulta {ConsultaId}", resposta.Tipo, resposta.ConsultaId);
            return ResultadoDaResposta.Aplicada;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Duas entregas do mesmo evento ao mesmo tempo: a outra gravou primeiro.
            return ResultadoDaResposta.Repetida;
        }
    }

    private static RespostaRecebida Ler(string routingKey, ReadOnlyMemory<byte> corpo)
    {
        try
        {
            var resposta = routingKey switch
            {
                RoutingKeys.PresencaConfirmada => Deserializar<PresencaConfirmada>(corpo) is { } e
                    ? new RespostaRecebida(e.EventoId, e.ConsultaId, e.DataHora, nameof(PresencaConfirmada))
                    : null,
                RoutingKeys.RemarcacaoSolicitada => Deserializar<RemarcacaoSolicitada>(corpo) is { } e
                    ? new RespostaRecebida(e.EventoId, e.ConsultaId, e.DataHora, nameof(RemarcacaoSolicitada))
                    : null,
                RoutingKeys.CancelamentoSolicitado => Deserializar<CancelamentoSolicitado>(corpo) is { } e
                    ? new RespostaRecebida(e.EventoId, e.ConsultaId, e.DataHora, nameof(CancelamentoSolicitado))
                    : null,
                _ => throw new MensagemInvalidaException($"Routing key desconhecida: {routingKey}")
            };

            // Campo faltando no JSON vira valor padrão, sem erro: aqui ele é recusado.
            if (resposta is null || resposta.EventoId == Guid.Empty || resposta.ConsultaId == Guid.Empty
                || resposta.DataHora == default)
            {
                throw new MensagemInvalidaException($"Mensagem de {routingKey} sem os campos obrigatórios");
            }

            return resposta;
        }
        catch (JsonException ex)
        {
            throw new MensagemInvalidaException($"JSON inválido em {routingKey}", ex);
        }
    }

    private static T? Deserializar<T>(ReadOnlyMemory<byte> corpo)
        => JsonSerializer.Deserialize<T>(corpo.Span, OpcoesJsonMensageria.Padrao);

    private sealed record RespostaRecebida(Guid EventoId, Guid ConsultaId, DateTimeOffset DataHora, string Tipo)
    {
        public DateTime DataHoraUtc => DataHora.UtcDateTime;
    }
}

// Mensagem que nunca vai ser processada, por mais que se tente: vai direto pra DLQ.
public class MensagemInvalidaException(string mensagem, Exception? causa = null) : Exception(mensagem, causa);
