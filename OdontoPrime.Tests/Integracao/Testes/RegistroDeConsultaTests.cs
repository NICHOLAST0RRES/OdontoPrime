using System.Net;
using Clinica.Contratos;
using Microsoft.Extensions.DependencyInjection;
using OdontoPrime.Application;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

// Função: testar o registro de falta pelo serviço e pela API, com banco de verdade,
// e conferir que as datas de auditoria seguem o relógio da aplicação.
// Protege: falta registrada antes da hora, lembrete que continua agendado depois da falta,
// mensagem enviada ao paciente por engano e auditoria com a hora real em vez do relógio de teste.
// A consulta dos testes é na segunda, 12/10, às 10h. O relógio padrão está na sexta anterior.
[Collection(ColecaoDeIntegracao.Nome)]
public class RegistroDeConsultaTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    private static readonly DateTimeOffset Inicio = NaClinica(10, 12, 10);
    private static readonly DateTimeOffset DepoisDoInicio = NaClinica(10, 12, 10, 30);

    // ---------- Pelo serviço ----------

    [Fact]
    public async Task Falta_depois_do_inicio_grava_Faltou_e_tira_o_lembrete()
    {
        var consultaId = await AgendarConsultaAsync();
        Relogio.Ajustar(DepoisDoInicio);

        var resultado = await MarcarFaltaAsync(consultaId);

        Assert.True(resultado.Sucesso, resultado.Erro);
        var consulta = await ConsultaAsync(consultaId);
        Assert.Equal(StatusConsulta.FaltouId, consulta.StatusConsultaId);
        Assert.Null(consulta.LembrarEm);
    }

    [Fact]
    public async Task Falta_antes_do_inicio_e_recusada_e_nada_muda()
    {
        var consultaId = await AgendarConsultaAsync();   // relógio ainda na sexta

        var resultado = await MarcarFaltaAsync(consultaId);

        Assert.False(resultado.Sucesso);
        Assert.Equal(TipoError.Invalido, resultado.TipoErro);
        Assert.Equal(StatusConsulta.AgendadaId, (await ConsultaAsync(consultaId)).StatusConsultaId);
    }

    [Fact]
    public async Task Falta_em_consulta_inexistente_devolve_NaoEncontrado()
    {
        var resultado = await MarcarFaltaAsync(Guid.NewGuid());

        Assert.Equal(TipoError.NaoEncontrado, resultado.TipoErro);
    }

    [Fact]
    public async Task Falta_nao_gera_evento_na_outbox()
    {
        var consultaId = await AgendarConsultaAsync();
        Relogio.Ajustar(DepoisDoInicio);

        await MarcarFaltaAsync(consultaId);

        // Só o evento do agendamento: a falta não avisa ninguém.
        var unico = Assert.Single(await OutboxAsync());
        Assert.Equal(nameof(ConsultaAgendada), unico.Tipo);
    }

    // ---------- Pela API ----------

    [Fact]
    public async Task Falta_pela_api_devolve_204()
    {
        var consultaId = await AgendarConsultaAsync();
        Relogio.Ajustar(DepoisDoInicio);
        var api = Infra.App.CreateClient();

        var resposta = await api.PostAsync($"Consulta/{consultaId}/falta", null, Ct);

        Assert.Equal(HttpStatusCode.NoContent, resposta.StatusCode);
        Assert.Equal(StatusConsulta.FaltouId, (await ConsultaAsync(consultaId)).StatusConsultaId);
    }

    [Fact]
    public async Task Falta_antes_do_inicio_pela_api_devolve_400()
    {
        var consultaId = await AgendarConsultaAsync();
        var api = Infra.App.CreateClient();

        var resposta = await api.PostAsync($"Consulta/{consultaId}/falta", null, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    // ---------- Auditoria ----------

    [Fact]
    public async Task Auditoria_usa_o_relogio_da_aplicacao()
    {
        var agendadaEm = Relogio.GetUtcNow().UtcDateTime;
        var consultaId = await AgendarConsultaAsync();
        Relogio.Ajustar(DepoisDoInicio);

        await MarcarFaltaAsync(consultaId);

        var consulta = await ConsultaAsync(consultaId);
        Assert.Equal(agendadaEm, consulta.CriadoEm);
        Assert.Equal(DepoisDoInicio.UtcDateTime, consulta.AtualizadoEm);
    }

    // ---------- Apoio ----------

    private async Task<Guid> AgendarConsultaAsync()
    {
        var (pacienteId, dentistaId) = await CriarPacienteEDentistaAsync();
        return await AgendarAsync(pacienteId, dentistaId, Inicio);
    }

    private async Task<Result> MarcarFaltaAsync(Guid consultaId)
    {
        using var escopo = NovoEscopo();
        var servico = escopo.ServiceProvider.GetRequiredService<ConsultaService>();
        return await servico.MarcarFaltaAsync(consultaId);
    }
}
