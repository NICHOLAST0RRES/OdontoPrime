using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using OdontoPrime.Api.Dtos.Consulta;
using OdontoPrime.Api.Dtos.TipoAtendimento;
using OdontoPrime.Application;
using OdontoPrime.Services;

namespace OdontoPrime.Pages.Consultas;

public class CreateModel : PageModel
{
    private readonly IConsultaApiService _consultaApiService;
    private readonly IPacienteApiService _pacienteApiService;
    private readonly IProfissionalApiService _profissionalApiService;
    private readonly ITipoAtendimentoApiService _tipoAtendimentoApiService;
    private readonly IAgendaApiService _agendaApiService;
    private readonly RelogioDaClinica _relogio;

    // O botão "Ver horários livres" busca de hoje até 6 dias depois: uma semana.
    private const int DiasDaBuscaNaTela = 7;

    public CreateModel(
        IConsultaApiService consultaApiService,
        IPacienteApiService pacienteApiService,
        IProfissionalApiService profissionalApiService,
        ITipoAtendimentoApiService tipoAtendimentoApiService,
        IAgendaApiService agendaApiService,
        RelogioDaClinica relogio)
    {
        _agendaApiService = agendaApiService;
        _consultaApiService = consultaApiService;
        _pacienteApiService = pacienteApiService;
        _profissionalApiService = profissionalApiService;
        _tipoAtendimentoApiService = tipoAtendimentoApiService;
        _relogio = relogio;
    }

    [BindProperty]
    public ConsultaFormInput Input { get; set; } = new();

    // Fica true quando a API respondeu "fora da jornada" (422): a tela mostra o campo de motivo do encaixe.
    public bool OferecerEncaixe { get; private set; }
    public string? AvisoEncaixe { get; private set; }

    public List<SelectListItem> Pacientes { get; set; } = [];
    public List<SelectListItem> Dentistas { get; set; } = [];
    public List<TipoAtendimentoResponseDTO> TiposAtendimento { get; set; } = [];

    public async Task OnGetAsync()
    {
        // Sugere "agora" no horário da clínica, sem segundos, como antes.
        var agora = _relogio.AgoraNaClinica();
        Input.DataHora = agora.AddSeconds(-agora.Second).AddMilliseconds(-agora.Millisecond);

        await CarregarListasAsync();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            await CarregarListasAsync();
            return Page();
        }

        var dto = new ConsultaRequestDTO
        {
            PacienteId = Input.PacienteId,
            ProfissionalId = Input.ProfissionalId,
            DataHora = Input.DataHora,
            TipoAtendimentoId = Input.TipoAtendimentoId,
            DuracaoMinutos = Input.DuracaoMinutos,
            Observacao = string.IsNullOrWhiteSpace(Input.Observacao) ? null : Input.Observacao,
            MotivoEncaixe = string.IsNullOrWhiteSpace(Input.MotivoEncaixe) ? null : Input.MotivoEncaixe
        };

        var resultado = await _consultaApiService.CriarAsync(dto);
        if (!resultado.Success)
        {
            if (resultado.ForaDaJornada)
            {
                OferecerEncaixe = true;
                AvisoEncaixe = resultado.ErrorMessage;
            }
            else
            {
                ModelState.AddModelError(string.Empty, resultado.ErrorMessage!);
                OferecerEncaixe = !string.IsNullOrWhiteSpace(Input.MotivoEncaixe);   // mantém o campo se já estava aberto
            }

            await CarregarListasAsync();
            return Page();
        }

        TempData["Mensagem"] = "Consulta agendada com sucesso.";
        return RedirectToPage("Index");
    }

    // Chamado pelo botão "Ver horários livres", com fetch, sem recarregar a página.
    // Devolve a próxima semana já no horário da clínica: a conversão de fuso fica no servidor, não no navegador.
    public async Task<IActionResult> OnGetHorariosLivresAsync(Guid? profissionalId, int tipoAtendimentoId)
    {
        var hoje = DateOnly.FromDateTime(_relogio.HojeNaClinica());
        var resultado = await _agendaApiService.HorariosLivresAsync(
            profissionalId, hoje, hoje.AddDays(DiasDaBuscaNaTela - 1), tipoAtendimentoId);

        if (!resultado.Success)
        {
            return new JsonResult(new { erro = resultado.ErrorMessage }) { StatusCode = StatusCodes.Status400BadRequest };
        }

        var ptBr = CultureInfo.GetCultureInfo("pt-BR");
        var horarios = resultado.Data!.Select(h =>
        {
            var inicio = _relogio.ParaHorarioDaClinica(h.Inicio);
            return new
            {
                profissionalId = h.ProfissionalId,
                profissional = h.ProfissionalNome,
                dia = inicio.ToString("ddd dd/MM", ptBr),     // "seg. 12/10": o título de cada grupo
                hora = inicio.ToString("HH:mm"),               // o texto do botão
                valor = inicio.ToString("dd/MM/yyyy HH:mm")    // o formato do campo "Data e hora"
            };
        });

        return new JsonResult(horarios);
    }

    private async Task CarregarListasAsync()
    {
        var pacientes = await _pacienteApiService.ListarAsync();
        Pacientes = pacientes.Select(p => new SelectListItem($"{p.Nome} ({p.Cpf})", p.Id.ToString())).ToList();

        var profissionais = await _profissionalApiService.ListarAsync();
        Dentistas = profissionais
            .Where(p => p.TipoProfissional == "Dentista")
            .Select(p => new SelectListItem(p.Nome, p.Id.ToString()))
            .ToList();

        TiposAtendimento = await _tipoAtendimentoApiService.ListarAsync();
    }
}
