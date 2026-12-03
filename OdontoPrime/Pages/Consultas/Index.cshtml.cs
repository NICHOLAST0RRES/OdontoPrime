using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OdontoPrime.Api.Dtos.Consulta;
using OdontoPrime.Application;
using OdontoPrime.Services;

namespace OdontoPrime.Pages.Consultas;

public class IndexModel : PageModel
{
    private readonly IConsultaApiService _consultaApiService;
    private readonly RelogioDaClinica _relogio;

    public IndexModel(IConsultaApiService consultaApiService, RelogioDaClinica relogio)
    {
        _consultaApiService = consultaApiService;
        _relogio = relogio;
    }

    public List<ConsultaResponseDTO> Consultas { get; private set; } = [];

    // Agendadas que já começaram: a recepção precisa dizer se foram realizadas ou se o paciente faltou.
    public List<ConsultaResponseDTO> AguardandoRegistro { get; private set; } = [];

    // Todo o resto: futuras e as que já têm um desfecho.
    public List<ConsultaResponseDTO> Demais { get; private set; } = [];

    [TempData]
    public string? Mensagem { get; set; }

    [TempData]
    public string? Erro { get; set; }

    public async Task OnGetAsync()
    {
        Consultas = await _consultaApiService.ListarAsync();

        var agora = _relogio.AgoraUtc();
        AguardandoRegistro = Consultas
            .Where(c => c.Status == "Agendada" && c.DataHora <= agora)
            .OrderBy(c => c.DataHora)
            .ToList();
        Demais = Consultas.Except(AguardandoRegistro).ToList();
    }

    public async Task<IActionResult> OnPostCancelarAsync(Guid id)
    {
        var resultado = await _consultaApiService.CancelarAsync(id);
        Mensagem = resultado.Success ? "Consulta cancelada com sucesso." : null;
        Erro = resultado.Success ? null : resultado.ErrorMessage;

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRealizarAsync(Guid id)
    {
        var resultado = await _consultaApiService.RealizarAsync(id);
        Mensagem = resultado.Success ? "Consulta marcada como realizada." : null;
        Erro = resultado.Success ? null : resultado.ErrorMessage;

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostFaltouAsync(Guid id)
    {
        var resultado = await _consultaApiService.MarcarFaltaAsync(id);
        Mensagem = resultado.Success ? "Falta registrada." : null;
        Erro = resultado.Success ? null : resultado.ErrorMessage;

        return RedirectToPage();
    }
}
