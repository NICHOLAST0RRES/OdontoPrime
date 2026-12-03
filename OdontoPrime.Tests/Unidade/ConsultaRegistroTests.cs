using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

public class ConsultaRegistroTests
{
      private static readonly DateTime Agendamento = new(2026, 10, 9, 13, 0, 0, DateTimeKind.Utc);   // quando foi marcada
    private static readonly DateTime Inicio = new(2026, 10, 12, 13, 0, 0, DateTimeKind.Utc);       // quando acontece

    private static readonly TipoAtendimento Avaliacao = new()
    {
        Id = TipoAtendimento.AvaliacaoId, Nome = "Avaliação", DuracaoPadraoMinutos = 30, DuracaoMaximaMinutos = 60
    };

    private static Consulta NovaConsulta()
        => new(Guid.NewGuid(), Guid.NewGuid(), Avaliacao, duracaoMinutos: null, Inicio, observacao: null, Agendamento, lembrarEm: null);

    [Fact]
    public void Construtor_guarda_quando_foi_agendada()
    {
        Assert.Equal(Agendamento, NovaConsulta().AgendadaEm);
    }

    [Fact]
    public void Falta_antes_do_inicio_e_recusada()
    {
        Assert.Throws<InvalidOperationException>(() => NovaConsulta().MarcarFalta(Inicio.AddMinutes(-1)));
    }

    [Fact]
    public void Realizada_antes_do_inicio_e_recusada()
    {
        Assert.Throws<InvalidOperationException>(() => NovaConsulta().MarcarComoRealizada(Inicio.AddMinutes(-1)));
    }

    [Fact]
    public void Falta_depois_do_inicio_e_registrada()
    {
        var consulta = NovaConsulta();

        consulta.MarcarFalta(Inicio.AddMinutes(40));

        Assert.Equal(StatusConsulta.FaltouId, consulta.StatusConsultaId);
        Assert.Null(consulta.LembrarEm);
    }

    [Fact]
    public void No_minuto_do_inicio_ja_da_pra_registrar()
    {
        var consulta = NovaConsulta();

        consulta.MarcarComoRealizada(Inicio);

        Assert.Equal(StatusConsulta.RealizadaId, consulta.StatusConsultaId);
    }

    [Fact]
    public void Cancelar_depois_do_inicio_e_recusado()
    {
        Assert.Throws<InvalidOperationException>(() => NovaConsulta().Cancelar(Inicio.AddMinutes(10)));
    }

    [Fact]
    public void Cancelar_guarda_quando_foi_cancelada()
    {
        var consulta = NovaConsulta();
        var momento = Inicio.AddHours(-3);

        consulta.Cancelar(momento);

        Assert.Equal(StatusConsulta.CanceladaId, consulta.StatusConsultaId);
        Assert.Equal(momento, consulta.CanceladaEm);
    }

    [Fact]
    public void Cancelar_duas_vezes_e_recusado()
    {
        var consulta = NovaConsulta();
        consulta.Cancelar(Inicio.AddHours(-3));

        Assert.Throws<InvalidOperationException>(() => consulta.Cancelar(Inicio.AddHours(-2)));
    }

    [Fact]
    public void Nao_cancela_consulta_que_faltou()
    {
        var consulta = NovaConsulta();
        consulta.MarcarFalta(Inicio.AddMinutes(40));

        Assert.Throws<InvalidOperationException>(() => consulta.Cancelar(Inicio.AddMinutes(50)));
    }
}