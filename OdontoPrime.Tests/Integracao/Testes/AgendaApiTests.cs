using System.Net;
using System.Net.Http.Json;
using OdontoPrime.Api.Dtos.Agenda;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

// Função: testar o endpoint GET /Agenda/horarios-livres pela API HTTP de verdade.
// Protege: datas da URL lidas errado ou horários mudando no caminho até o JSON (UTC), o limite de 31 dias
// chegando à API como 500 em vez de 400, e um parâmetro obrigatório esquecido virando um valor padrão silencioso.
// O dentista do helper padrão atende todos os dias, 07h–22h: na segunda 12/10, o primeiro horário é 07:00 na clínica.
[Collection(ColecaoDeIntegracao.Nome)]
public class AgendaApiTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    private const int Avaliacao = TipoAtendimento.AvaliacaoId;

    [Fact]
    public async Task Devolve_os_horarios_livres_em_utc()
    {
        var (_, dentistaId) = await CriarPacienteEDentistaAsync();
        var api = Infra.App.CreateClient();

        var horarios = await api.GetFromJsonAsync<List<HorarioLivreResponseDTO>>(
            $"Agenda/horarios-livres?profissionalId={dentistaId}&de=2026-10-12&ate=2026-10-12&tipoAtendimentoId={Avaliacao}", Ct);

        var primeiro = horarios!.First();
        Assert.Equal(NaClinica(10, 12, 7).UtcDateTime, primeiro.Inicio.ToUniversalTime());   // 07:00 na clínica
        Assert.Equal(TimeSpan.FromMinutes(30), primeiro.Fim - primeiro.Inicio);               // a duração da avaliação
    }

    [Fact]
    public async Task Busca_acima_do_limite_devolve_400()
    {
        var (_, dentistaId) = await CriarPacienteEDentistaAsync();
        var api = Infra.App.CreateClient();

        var resposta = await api.GetAsync(
            $"Agenda/horarios-livres?profissionalId={dentistaId}&de=2026-10-12&ate=2026-11-12&tipoAtendimentoId={Avaliacao}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);   // 32 dias
    }

    [Fact]
    public async Task Sem_data_inicial_devolve_400()
    {
        var api = Infra.App.CreateClient();

        var resposta = await api.GetAsync($"Agenda/horarios-livres?ate=2026-10-12&tipoAtendimentoId={Avaliacao}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }
}
