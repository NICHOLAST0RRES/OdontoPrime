using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OdontoPrime.Api.Dtos.Agenda;
using OdontoPrime.Application;
using Microsoft.AspNetCore.Authorization;
using OdontoPrime.Autenticacao;

namespace OdontoPrime.Api.Controllers;

// Só traduz HTTP: as regras (limite de dias, antecedência, poucas consultas ao banco) estão no AgendaService.
[Authorize(Roles = Perfis.Funcionario)]
[ApiController]
[Route("[controller]")]
public class AgendaController : ControllerBase
{
    private readonly AgendaService _service;

    public AgendaController(AgendaService service)
    {
        _service = service;
    }

    // GET /Agenda/horarios-livres?profissionalId=...&de=2026-10-12&ate=2026-10-16&tipoAtendimentoId=1
    // Sem profissionalId, busca em todos os dentistas.
    [HttpGet("horarios-livres")]
    public async Task<IActionResult> HorariosLivres(
        [FromQuery] Guid? profissionalId,
        [FromQuery, BindRequired] DateOnly de,
        [FromQuery, BindRequired] DateOnly ate,
        [FromQuery, BindRequired] int tipoAtendimentoId)
    {
        var resultado = await _service.HorariosLivresAsync(profissionalId, de, ate, tipoAtendimentoId);

        if (!resultado.Sucesso)
        {
            return resultado.TipoErro == TipoError.NaoEncontrado
                ? NotFound(resultado.Erro)
                : BadRequest(resultado.Erro);
        }

        var horarios = resultado.Valor!.Select(h => new HorarioLivreResponseDTO
        {
            ProfissionalId = h.ProfissionalId,
            ProfissionalNome = h.ProfissionalNome,
            Inicio = h.Inicio,
            Fim = h.Fim
        });

        return Ok(horarios);
    }
}
