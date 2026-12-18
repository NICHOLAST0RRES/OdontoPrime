using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OdontoPrime.Application;
using OdontoPrime.Data;
using OdontoPrime.Domain.Models;
using OdontoPrime.Infra.Mensageria.Inbox;

namespace OdontoPrime.Tests;

// Protege o Inbox do Atendimento: cada resposta do paciente muda a consulta e fica registrada
// na mesma transação; o mesmo evento duas vezes muda a consulta uma vez só; uma resposta pra um
// horário que mudou é registrada e ignorada; e mensagem inválida é recusada sem tocar no banco.
// O JSON de entrada é o mesmo que o Gestão publica.
[Collection(ColecaoDeIntegracao.Nome)]
public class ProcessadorDeRespostasTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    // O relógio está em sexta 09/10 10h; a consulta é no domingo 11/10 10h.
    private static readonly DateTimeOffset Domingo10h = NaClinica(10, 11, 10);

    [Fact]
    public async Task Confirmacao_marca_a_consulta_e_fica_no_inbox()
    {
        var consultaId = await AgendarConsultaAsync();
        var eventoId = Guid.NewGuid();

        var resultado = await ProcessarAsync(RoutingKeys.PresencaConfirmada, Json(eventoId, consultaId, Domingo10h));

        Assert.Equal(ResultadoDaResposta.Aplicada, resultado);
        Assert.NotNull((await ConsultaAsync(consultaId)).PresencaConfirmadaEm);
        var registro = Assert.Single(await InboxAsync());
        Assert.Equal(eventoId, registro.EventoId);
        Assert.Equal(ResultadoDaResposta.Aplicada, registro.Resultado);
    }

    [Fact]
    public async Task Pedido_de_remarcacao_marca_a_consulta()
    {
        var consultaId = await AgendarConsultaAsync();

        await ProcessarAsync(RoutingKeys.RemarcacaoSolicitada, Json(Guid.NewGuid(), consultaId, Domingo10h));

        var consulta = await ConsultaAsync(consultaId);
        Assert.NotNull(consulta.RemarcacaoSolicitadaEm);
        Assert.Equal(StatusConsulta.AgendadaId, consulta.StatusConsultaId);   // só marca: quem remarca é a recepção
    }

    [Fact]
    public async Task Cancelamento_cancela_e_avisa_o_Gestao_pela_outbox()
    {
        var consultaId = await AgendarConsultaAsync();

        var resultado = await ProcessarAsync(RoutingKeys.CancelamentoSolicitado, Json(Guid.NewGuid(), consultaId, Domingo10h));

        Assert.Equal(ResultadoDaResposta.Aplicada, resultado);
        Assert.Equal(StatusConsulta.CanceladaId, (await ConsultaAsync(consultaId)).StatusConsultaId);
        // A volta completa: o ConsultaCancelada vai pro Gestão, que desfaz o lembrete e avisa o paciente.
        Assert.Contains(await OutboxAsync(), m => m.Tipo == "ConsultaCancelada");
        Assert.Single(await InboxAsync());
    }

    [Fact]
    public async Task Mesmo_evento_duas_vezes_e_descartado_na_segunda()
    {
        var consultaId = await AgendarConsultaAsync();
        var corpo = Json(Guid.NewGuid(), consultaId, Domingo10h);

        await ProcessarAsync(RoutingKeys.CancelamentoSolicitado, corpo);
        var segunda = await ProcessarAsync(RoutingKeys.CancelamentoSolicitado, corpo);

        Assert.Equal(ResultadoDaResposta.Repetida, segunda);
        Assert.Single(await InboxAsync());
        Assert.Single(await OutboxAsync(), m => m.Tipo == "ConsultaCancelada");   // um cancelamento só
    }

    [Fact]
    public async Task Resposta_pra_um_horario_que_mudou_e_registrada_e_ignorada()
    {
        var consultaId = await AgendarConsultaAsync();
        using (var escopo = NovoEscopo())
        {
            var reagendada = await escopo.ServiceProvider.GetRequiredService<ConsultaService>()
                .ReagendarAsync(consultaId, NaClinica(10, 12, 10).UtcDateTime);
            Assert.True(reagendada.Sucesso, reagendada.Erro);
        }

        // O paciente tocou no lembrete do horário antigo, depois que a recepção remarcou.
        var resultado = await ProcessarAsync(RoutingKeys.PresencaConfirmada, Json(Guid.NewGuid(), consultaId, Domingo10h));

        Assert.Equal(ResultadoDaResposta.Ignorada, resultado);
        Assert.Null((await ConsultaAsync(consultaId)).PresencaConfirmadaEm);
        Assert.Equal(ResultadoDaResposta.Ignorada, Assert.Single(await InboxAsync()).Resultado);
    }

    [Fact]
    public async Task Consulta_que_nao_existe_e_ignorada()
    {
        var resultado = await ProcessarAsync(RoutingKeys.PresencaConfirmada, Json(Guid.NewGuid(), Guid.NewGuid(), Domingo10h));

        Assert.Equal(ResultadoDaResposta.Ignorada, resultado);
    }

    [Theory]
    [InlineData("routing.desconhecida", """{"eventoId":"0199f000-0000-7000-8000-0000000000a1","consultaId":"0199f000-0000-7000-8000-000000000001","dataHora":"2026-10-11T10:00:00-03:00","ocorridoEm":"2026-10-09T10:00:00-03:00"}""")]
    [InlineData(RoutingKeys.PresencaConfirmada, "isso não é json")]
    [InlineData(RoutingKeys.PresencaConfirmada, """{"consultaId":"0199f000-0000-7000-8000-000000000001","dataHora":"2026-10-11T10:00:00-03:00"}""")]
    public async Task Mensagem_invalida_e_recusada_sem_mexer_no_banco(string routingKey, string corpo)
    {
        await Assert.ThrowsAsync<MensagemInvalidaException>(() => ProcessarAsync(routingKey, Encoding.UTF8.GetBytes(corpo)));

        Assert.Empty(await InboxAsync());
    }

    // ---------- Apoio ----------

    private async Task<Guid> AgendarConsultaAsync()
    {
        var (pacienteId, dentistaId) = await CriarPacienteEDentistaAsync();
        return await AgendarAsync(pacienteId, dentistaId, Domingo10h);
    }

    // Um escopo por mensagem, como o consumidor faz.
    private async Task<ResultadoDaResposta> ProcessarAsync(string routingKey, byte[] corpo)
    {
        using var escopo = NovoEscopo();
        var processador = escopo.ServiceProvider.GetRequiredService<ProcessadorDeRespostas>();
        return await processador.ProcessarAsync(routingKey, corpo, Ct);
    }

    private async Task<List<InboxMensagem>> InboxAsync()
    {
        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.InboxMensagens.AsNoTracking().ToListAsync(Ct);
    }

    // O JSON como o Jackson do Gestão escreve: camelCase, data com offset e fração de 9 dígitos.
    internal static byte[] Json(Guid eventoId, Guid consultaId, DateTimeOffset dataHora)
    {
        var data = dataHora.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        return Encoding.UTF8.GetBytes(
            $$"""{"eventoId":"{{eventoId}}","consultaId":"{{consultaId}}","dataHora":"{{data}}","ocorridoEm":"2026-10-09T10:00:00.123456789-03:00"}""");
    }
}
