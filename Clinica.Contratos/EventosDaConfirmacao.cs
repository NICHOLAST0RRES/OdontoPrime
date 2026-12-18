// Eventos que o Gestão (Java) publica quando o paciente responde ao lembrete pelo Telegram.
// O EventoId não muda entre reenvios: é a chave do Inbox do Atendimento.
// O DataHora é o horário da consulta que o lembrete mostrou: a resposta só vale se a consulta continua nele.

namespace Clinica.Contratos;

public record PresencaConfirmada(
    Guid EventoId,
    Guid ConsultaId,
    DateTimeOffset DataHora,
    DateTimeOffset OcorridoEm
);

public record RemarcacaoSolicitada(
    Guid EventoId,
    Guid ConsultaId,
    DateTimeOffset DataHora,
    DateTimeOffset OcorridoEm
);

public record CancelamentoSolicitado(
    Guid EventoId,
    Guid ConsultaId,
    DateTimeOffset DataHora,
    DateTimeOffset OcorridoEm
);
