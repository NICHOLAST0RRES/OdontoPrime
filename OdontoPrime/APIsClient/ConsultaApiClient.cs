using System.Net.Http.Json;
using OdontoPrime.Api.Dtos.Consulta;
using OdontoPrime.Application;
using OdontoPrime.Data;
using OdontoPrime.Infra.Mensageria;

namespace OdontoPrime.Services;

public interface IConsultaApiService
{
    Task<List<ConsultaResponseDTO>> ListarAsync();
    Task<ConsultaResponseDTO?> ObterAsync(Guid id);
    Task<ApiResult<ConsultaResponseDTO>> CriarAsync(ConsultaRequestDTO dto);
    Task<ApiResult> ReagendarAsync(Guid id, DateTime novaDataHora, string? motivoEncaixe = null);
    Task<ApiResult> CancelarAsync(Guid id);
    Task<ApiResult> RealizarAsync(Guid id);
    Task<ApiResult> MarcarFaltaAsync(Guid id);
}


public class ConsultaApiClient : IConsultaApiService
{
    private readonly HttpClient _client;
    private readonly RelogioDaClinica _relogio; 
    private readonly AppDbContext _context;

    public ConsultaApiClient(IHttpClientFactory httpClientFactory , RelogioDaClinica relogio)
    {
        _client = httpClientFactory.CreateClient("Api");
        _relogio = relogio; 

    }
    public async Task<List<ConsultaResponseDTO>> ListarAsync()
    {
        return await _client.GetFromJsonAsync<List<ConsultaResponseDTO>>("Consulta") ?? [];
    }

    public async Task<ConsultaResponseDTO?> ObterAsync(Guid id)
    {
        var response = await _client.GetAsync($"Consulta/{id}");
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        return await response.Content.ReadFromJsonAsync<ConsultaResponseDTO>();
    }

    public async Task<ApiResult<ConsultaResponseDTO>> CriarAsync(ConsultaRequestDTO dto)
    {
        dto = dto with { DataHora = _relogio.ParaUtc(dto.DataHora) };

        var response = await _client.PostAsJsonAsync("Consulta", dto);
        if (!response.IsSuccessStatusCode)
        {
            return ApiResult<ConsultaResponseDTO>.Fail(await ApiErrorHelper.ExtractErrorMessageAsync(response), response.StatusCode);
        }

        var criada = await response.Content.ReadFromJsonAsync<ConsultaResponseDTO>();
        return ApiResult<ConsultaResponseDTO>.Ok(criada!);
    }

    public async Task<ApiResult> ReagendarAsync(Guid id, DateTime novaDataHora, string? motivoEncaixe = null)
    {
        var dto = new ReagendarConsultaDTO
        {
            NovaDataHora = _relogio.ParaUtc(novaDataHora),
            MotivoEncaixe = string.IsNullOrWhiteSpace(motivoEncaixe) ? null : motivoEncaixe
        };

        var response = await _client.PutAsJsonAsync($"Consulta/{id}/reagendar", dto);
        if (!response.IsSuccessStatusCode)
        {
            return ApiResult.Fail(await ApiErrorHelper.ExtractErrorMessageAsync(response), response.StatusCode);
        }

        return ApiResult.Ok();
    }
    

    public async Task<ApiResult> CancelarAsync(Guid id)
    {
        var response = await _client.PostAsync($"Consulta/{id}/cancelar", null);
        if (!response.IsSuccessStatusCode)
        {
            return ApiResult.Fail(await ApiErrorHelper.ExtractErrorMessageAsync(response));
        }

        return ApiResult.Ok();
    }

    public async Task<ApiResult> RealizarAsync(Guid id)
    {
        var response = await _client.PostAsync($"Consulta/{id}/realizar", null);
        if (!response.IsSuccessStatusCode)
        {
            return ApiResult.Fail(await ApiErrorHelper.ExtractErrorMessageAsync(response));
        }

        return ApiResult.Ok();
    }

    public async Task<ApiResult> MarcarFaltaAsync(Guid id)
    {
        var response = await _client.PostAsync($"Consulta/{id}/falta", null);
        if (!response.IsSuccessStatusCode)
        {
            return ApiResult.Fail(await ApiErrorHelper.ExtractErrorMessageAsync(response), response.StatusCode);
        }

        return ApiResult.Ok();
    }
}
