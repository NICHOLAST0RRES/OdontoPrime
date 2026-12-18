using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

// Protege as regras da consulta pra resposta do paciente ao lembrete: ela só vale no mesmo
// horário que o lembrete mostrou, antes do início e com a consulta agendada; a primeira
// confirmação vale; e remarcar zera as respostas, porque o horário novo pede confirmação nova.
public class ConsultaRespostaDoLembreteTests
{
    private static readonly DateTime Agendamento = new(2026, 10, 9, 13, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Inicio = new(2026, 10, 12, 13, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime AntesDoInicio = Inicio.AddDays(-1);

    private static readonly TipoAtendimento Avaliacao = new()
    {
        Id = TipoAtendimento.AvaliacaoId, Nome = "Avaliação", DuracaoPadraoMinutos = 30, DuracaoMaximaMinutos = 60
    };

    private static Consulta NovaConsulta()
        => new(Guid.NewGuid(), Guid.NewGuid(), Avaliacao, duracaoMinutos: null, Inicio, observacao: null, Agendamento);

    [Fact]
    public void Aceita_resposta_do_mesmo_horario_antes_do_inicio()
    {
        Assert.True(NovaConsulta().AceitaRespostaDoLembrete(Inicio, AntesDoInicio));
    }

    [Fact]
    public void Recusa_resposta_de_um_horario_que_mudou()
    {
        // O lembrete mostrou as 10h; a consulta agora é 1h depois.
        Assert.False(NovaConsulta().AceitaRespostaDoLembrete(Inicio.AddHours(-1), AntesDoInicio));
    }

    [Fact]
    public void Recusa_resposta_depois_do_inicio()
    {
        Assert.False(NovaConsulta().AceitaRespostaDoLembrete(Inicio, Inicio.AddMinutes(5)));
    }

    [Fact]
    public void Recusa_resposta_de_consulta_cancelada()
    {
        var consulta = NovaConsulta();
        consulta.Cancelar(AntesDoInicio);

        Assert.False(consulta.AceitaRespostaDoLembrete(Inicio, AntesDoInicio));
    }

    [Fact]
    public void Vale_a_primeira_confirmacao()
    {
        var consulta = NovaConsulta();

        consulta.ConfirmarPresenca(AntesDoInicio);
        consulta.ConfirmarPresenca(AntesDoInicio.AddHours(1));

        Assert.Equal(AntesDoInicio, consulta.PresencaConfirmadaEm);
    }

    [Fact]
    public void Reagendar_zera_as_respostas()
    {
        var consulta = NovaConsulta();
        consulta.ConfirmarPresenca(AntesDoInicio);
        consulta.RegistrarPedidoDeRemarcacao(AntesDoInicio);

        consulta.Reagendar(Inicio.AddDays(2), AntesDoInicio);

        Assert.Null(consulta.PresencaConfirmadaEm);
        Assert.Null(consulta.RemarcacaoSolicitadaEm);
    }
}
