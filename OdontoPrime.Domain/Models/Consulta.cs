using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Xml;

namespace OdontoPrime.Domain.Models;

public class Consulta :  IAuditavel, ISoftDelete
{
    public Guid Id { get; private set; }
    public Guid PacienteId { get; private set; }
    public Paciente Paciente { get; private set; } = null!;
    public Guid ProfissionalId { get; private set; }
    public Profissional Profissional { get; private set; } = null!;
    public int StatusConsultaId { get; private set; }
    public StatusConsulta StatusConsulta { get; private set; } = null!;
    public DateTime DataHora { get; private set; }
    public string? Observacao { get; private set; }
    public DateTime CriadoEm { get; private set; }
    public DateTime? AtualizadoEm { get; private set; }
    public bool Ativo { get; private set; }
    public DateTime AgendadaEm { get; private set; }   // quando o paciente marcou
    public DateTime? CanceladaEm { get; private set; }  // quando cancelou, se cancelou
    public DateTime? DeletadoEm { get; private set; }
    public int TipoAtendimentoId { get; private set; }
    public TipoAtendimento TipoAtendimento { get; private set; } = null!;
    public DateTime Fim { get; private set; }
    public TimeSpan Duracao => Fim - DataHora;   // calculada, não vai pro banco

    public const int TamanhoMaximoDoMotivoDeEncaixe = 200;
    public bool Encaixe { get; private set; }
    public string? MotivoEncaixe { get; private set; }
    public Intervalo Periodo => new(DataHora, Fim);   // calculado, não vai pro banco

    // Respostas do paciente ao lembrete, que chegam do Gestão pelo Telegram.
    public DateTime? PresencaConfirmadaEm { get; private set; }
    public DateTime? RemarcacaoSolicitadaEm { get; private set; }

    private Consulta()
    {
    }
    
    public Consulta(Guid pacienteId, Guid profissionalId, TipoAtendimento tipo, int? duracaoMinutos,
        DateTime dataHora, string? observacao, DateTime agoraUtc)
    {
        if (dataHora <= agoraUtc)
        {
            throw new ArgumentException("Consulta não pode ser marcada no passado.", nameof(dataHora));
        }

        var minutos = duracaoMinutos ?? tipo.DuracaoPadraoMinutos;   // sem ajuste, vale a padrão
        tipo.ValidarDuracao(minutos);

        Id = Guid.CreateVersion7();
        PacienteId = pacienteId;
        ProfissionalId = profissionalId;
        TipoAtendimentoId = tipo.Id;   // só o Id, veja abaixo
        DataHora = dataHora;
        Fim = dataHora.AddMinutes(minutos);
        Observacao = observacao;
        StatusConsultaId = StatusConsulta.AgendadaId;
        Ativo = true;
        AgendadaEm = agoraUtc;
    }

    public void Reagendar(DateTime novaDataHora, DateTime agoraUtc)
    {
        if (StatusConsultaId != StatusConsulta.AgendadaId)
        {
            throw new InvalidOperationException("Só consulta agendada pode ser reagendada.");
        }

        if (novaDataHora <= agoraUtc)
        {
            throw new ArgumentException("Consulta não pode ser marcada no passado.", nameof(novaDataHora));
        }

        var duracao = Duracao;   // guarda antes de mudar o início
        DataHora = novaDataHora;
        Fim = novaDataHora + duracao;

        // O novo horário é avaliado de novo pelo service: pode deixar de ser, ou passar a ser, encaixe.
        Encaixe = false;
        MotivoEncaixe = null;

        // Horário novo pede confirmação nova, e o pedido de remarcação, se havia, foi atendido.
        PresencaConfirmadaEm = null;
        RemarcacaoSolicitadaEm = null;
    }

    // A resposta ao lembrete só vale se a consulta continua agendada no horário que o lembrete
    // mostrou e ainda não começou. Entre o toque no Telegram e a chegada do evento, a recepção
    // pode ter remarcado ou cancelado.
    public bool AceitaRespostaDoLembrete(DateTime dataHoraDoLembreteUtc, DateTime agoraUtc)
        => StatusConsultaId == StatusConsulta.AgendadaId
           && DataHora == dataHoraDoLembreteUtc
           && !JaComecou(agoraUtc);

    public void ConfirmarPresenca(DateTime agoraUtc)
    {
        ExigirAgendada("ter a presença confirmada");
        PresencaConfirmadaEm ??= agoraUtc;   // vale a primeira confirmação
    }

    public void RegistrarPedidoDeRemarcacao(DateTime agoraUtc)
    {
        ExigirAgendada("receber pedido de remarcação");
        RemarcacaoSolicitadaEm ??= agoraUtc;
    }

    public void MarcarComoEncaixe(string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
            throw new ArgumentException("Informe o motivo do encaixe.", nameof(motivo));

        if (motivo.Trim().Length > TamanhoMaximoDoMotivoDeEncaixe)
            throw new ArgumentException($"O motivo do encaixe pode ter no máximo {TamanhoMaximoDoMotivoDeEncaixe} caracteres.", nameof(motivo));

        Encaixe = true;
        MotivoEncaixe = motivo.Trim();
    }

    public void Cancelar(DateTime agoraUtc)
    {
        if (StatusConsultaId != StatusConsulta.AgendadaId)
            throw new InvalidOperationException("Só consulta agendada pode ser cancelada.");

        if (JaComecou(agoraUtc))
            throw new InvalidOperationException("A consulta já começou: registre como realizada ou como falta.");

        StatusConsultaId = StatusConsulta.CanceladaId;
        CanceladaEm = agoraUtc;
    }

    public void MarcarComoRealizada(DateTime agoraUtc)
    {
        ExigirAgendadaEJaComecada(agoraUtc, "realizada");

        StatusConsultaId = StatusConsulta.RealizadaId;
    }

    public void MarcarFalta(DateTime agoraUtc)
    {
        ExigirAgendadaEJaComecada(agoraUtc, "falta");

        StatusConsultaId = StatusConsulta.FaltouId;
    }
    
    public void AtualizarObservacao(string? observacao)
    {
        Observacao = observacao;
    }
    
    private bool JaComecou(DateTime agoraUtc) => agoraUtc >= DataHora;

    private void ExigirAgendada(string acao)
    {
        if (StatusConsultaId != StatusConsulta.AgendadaId)
            throw new InvalidOperationException($"Só consulta agendada pode {acao}.");
    }

// Realizada e falta seguem a mesma regra: só consulta agendada, e só depois do início.
    private void ExigirAgendadaEJaComecada(DateTime agoraUtc, string registro)
    {
        if (StatusConsultaId != StatusConsulta.AgendadaId)
            throw new InvalidOperationException($"Só consulta agendada pode ser registrada como {registro}.");

        if (!JaComecou(agoraUtc))
            throw new InvalidOperationException($"A consulta ainda não começou: não dá pra registrar como {registro}.");
    }

    
}

