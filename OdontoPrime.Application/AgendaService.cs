using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Application;

public class AgendaService
{
      private readonly IClinicaDbContext _context;
    private readonly RelogioDaClinica _relogio;
    private readonly OpcoesDaClinica _opcoes;

    public AgendaService(IClinicaDbContext context, RelogioDaClinica relogio, IOptions<OpcoesDaClinica> opcoes)
    {
        _context = context;
        _relogio = relogio;
        _opcoes = opcoes.Value;
    }

    // de e ate são datas do calendário da clínica, as duas incluídas.
    // Sem profissionalId, busca em todos os dentistas.
    public async Task<Result<IReadOnlyList<HorarioLivre>>> HorariosLivresAsync(
        Guid? profissionalId, DateOnly de, DateOnly ate, int tipoAtendimentoId)
    {
        // 1. Validar o pedido
        if (ate < de)
            return Result<IReadOnlyList<HorarioLivre>>.Falha("A data final tem que ser igual ou depois da inicial.", TipoError.Invalido);

        var dias = ate.DayNumber - de.DayNumber + 1;
        if (dias > _opcoes.DiasMaximosDaBusca)
            return Result<IReadOnlyList<HorarioLivre>>.Falha(
                $"A busca pode ter no máximo {_opcoes.DiasMaximosDaBusca} dias.", TipoError.Invalido);

        var tipo = await _context.TiposAtendimento
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tipoAtendimentoId);

        if (tipo is null)
            return Result<IReadOnlyList<HorarioLivre>>.Falha("Tipo de atendimento não encontrado.", TipoError.NaoEncontrado);

        var duracao = TimeSpan.FromMinutes(tipo.DuracaoPadraoMinutos);

        // 2. O período em UTC: da meia-noite de "de" até a meia-noite do dia seguinte a "ate", no relógio da clínica.
        var inicioUtc = _relogio.ParaUtc(de.ToDateTime(TimeOnly.MinValue));
        var fimUtc = _relogio.ParaUtc(ate.AddDays(1).ToDateTime(TimeOnly.MinValue));

        // 3. Três consultas ao banco no total, qualquer que seja o tamanho do período.
        var dentistas = await _context.Profissionais
            .AsNoTracking()
            .Where(p => p.TipoProfissionalId == TipoProfissional.DentistaId)
            .Where(p => profissionalId == null || p.Id == profissionalId)
            .ToListAsync();   // a jornada vem junto: é owned

        if (profissionalId is not null && dentistas.Count == 0)
            return Result<IReadOnlyList<HorarioLivre>>.Falha("Dentista não encontrado.", TipoError.NaoEncontrado);

        var ids = dentistas.Select(d => d.Id).ToList();

        var bloqueios = await _context.Bloqueios
            .AsNoTracking()
            .Where(b => ids.Contains(b.ProfissionalId) && b.Inicio < fimUtc && b.Fim > inicioUtc)
            .ToListAsync();

        var consultas = await _context.Consultas
            .AsNoTracking()
            .Where(c => ids.Contains(c.ProfissionalId)
                        && c.StatusConsultaId == StatusConsulta.AgendadaId
                        && c.DataHora < fimUtc && c.Fim > inicioUtc)
            .ToListAsync();

        // 4. Em memória: tudo o que está ocupado, separado por dentista.
        var ocupadosPorDentista = bloqueios
            .Select(b => (b.ProfissionalId, b.Periodo))
            .Concat(consultas.Select(c => (c.ProfissionalId, c.Periodo)))
            .ToLookup(o => o.ProfissionalId, o => o.Periodo);

        // 5. Calcular, dentista por dentista e dia por dia.
        var aPartirDe = _relogio.AgoraUtc().AddHours(_opcoes.AntecedenciaMinimaEmHoras);
        var horarios = new List<HorarioLivre>();

        foreach (var dentista in dentistas)
        {
            var ocupados = ocupadosPorDentista[dentista.Id].ToList();

            for (var data = de; data <= ate; data = data.AddDays(1))
            {
                var jornada = dentista.JornadaEm(data, _relogio.Fuso);

                foreach (var inicio in CalculadoraDeHorariosLivres.Calcular(jornada, ocupados, duracao, aPartirDe))
                {
                    horarios.Add(new HorarioLivre(dentista.Id, dentista.Nome, inicio, inicio + duracao));
                }
            }
        }

        IReadOnlyList<HorarioLivre> ordenados = horarios
            .OrderBy(h => h.Inicio)
            .ThenBy(h => h.ProfissionalNome)
            .ToList();

        return Result<IReadOnlyList<HorarioLivre>>.Ok(ordenados);
    }
}