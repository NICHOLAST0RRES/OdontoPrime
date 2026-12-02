using System.Net.Http.Json;
using OdontoPrime.Api.Dtos.Agenda;

namespace OdontoPrime.Services;

public interface IAgendaApiService
{
    Task<ApiResult<List<HorarioLivreResponseDTO>>> HorariosLivresAsync(
        Guid? profissionalId, DateOnly de, DateOnly ate, int tipoAtendimentoId);
}

public class AgendaApiClient : IAgendaApiService
{
    private readonly HttpClient _client;

    public AgendaApiClient(IHttpClientFactory httpClientFactory)
    {
        _client = httpClientFactory.CreateClient("Api");
    }

    // As datas vão no formato ISO (2026-10-12), que a API lê sem depender da cultura do servidor.
    public async Task<ApiResult<List<HorarioLivreResponseDTO>>> HorariosLivresAsync(
        Guid? profissionalId, DateOnly de, DateOnly ate, int tipoAtendimentoId)
    {
        var url = $"Agenda/horarios-livres?de={de:yyyy-MM-dd}&ate={ate:yyyy-MM-dd}&tipoAtendimentoId={tipoAtendimentoId}";
        if (profissionalId is not null)
        {
            url += $"&profissionalId={profissionalId}";
        }

        var response = await _client.GetAsync(url);
        if (!response.IsSuccessStatusCode)
        {
            return ApiResult<List<HorarioLivreResponseDTO>>.Fail(
                await ApiErrorHelper.ExtractErrorMessageAsync(response), response.StatusCode);
        }

        var horarios = await response.Content.ReadFromJsonAsync<List<HorarioLivreResponseDTO>>() ?? [];
        return ApiResult<List<HorarioLivreResponseDTO>>.Ok(horarios);
    }
}
