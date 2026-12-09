using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OdontoPrime.Application;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Mpc;

[McpServerToolType]
public class FerramentasDaAgenda (AgendaService agenda, IClinicaDbContext db, RelogioDaClinica relogio)
{
     private const int DiasMaximosPorBusca = 7;
    private const int HorariosMaximosPorResposta = 30;

    [McpServerTool(Name = "listar_dentistas", ReadOnly = true)]
    [Description("Lista os dentistas da clínica com o Id e os dias e horários de atendimento. " +
                 "Use antes de buscar horários de um dentista específico, pra descobrir o Id dele.")]
    public async Task<IReadOnlyList<DentistaMcp>> ListarDentistas()
    {
        var dentistas = await db.Profissionais
            .AsNoTracking()
            .Where(p => p.TipoProfissionalId == TipoProfissional.DentistaId)
            .OrderBy(p => p.Nome)
            .ToListAsync();

        return dentistas
            .Select(d => new DentistaMcp(
                d.Id,
                d.Nome,
                d.Jornada
                    .OrderBy(p => p.Dia == DayOfWeek.Sunday ? 7 : (int)p.Dia)   // segunda primeiro
                    .ThenBy(p => p.Inicio)
                    .Select(p => $"{PeriodoDeTrabalho.NomeDoDia(p.Dia)} {p.Inicio:HH\\:mm}–{p.Fim:HH\\:mm}")
                    .ToList()))
            .ToList();
    }

    [McpServerTool(Name = "buscar_horarios_livres", ReadOnly = true)]
    [Description("Busca horários livres pra marcar uma consulta, já respeitando a jornada dos dentistas, " +
                 "os bloqueios, as consultas marcadas e a antecedência mínima. " +
                 "Os horários vêm no fuso da clínica (America/Bahia). " +
                 "A resposta traz a data de hoje na clínica: use-a pra entender pedidos como 'amanhã' ou 'semana que vem'.")]
    public async Task<HorariosLivresMcp> BuscarHorariosLivres(
        [Description("Primeiro dia da busca, no formato AAAA-MM-DD.")]
        DateOnly dataInicial,
        [Description("Último dia da busca, no formato AAAA-MM-DD. No máximo 7 dias depois da data inicial.")]
        DateOnly dataFinal,
        [Description("Tipo de atendimento: 1 = Avaliação (30 min), 2 = Limpeza (45 min), 3 = Restauração (60 min), " +
                     "4 = Canal (90 min), 5 = Urgência (30 min). Na dúvida, use 1.")]
        int tipoAtendimento,
        [Description("Id de um dentista, obtido em listar_dentistas. Omita pra buscar em todos.")]
        Guid? dentistaId = null)
    {
        if (dataFinal.DayNumber - dataInicial.DayNumber + 1 > DiasMaximosPorBusca)
            throw new McpException($"A busca pode ter no máximo {DiasMaximosPorBusca} dias. Divida em períodos menores.");

        var resultado = await agenda.HorariosLivresAsync(dentistaId, dataInicial, dataFinal, tipoAtendimento);

        if (!resultado.Sucesso)
            throw new McpException(resultado.Erro!);   // mensagem do domínio, sem stack trace

        var todos = resultado.Valor!;

        return new HorariosLivresMcp(
            HojeNaClinica: DateOnly.FromDateTime(relogio.HojeNaClinica()),
            Horarios: todos
                .Take(HorariosMaximosPorResposta)
                .Select(h => new HorarioLivreMcp(h.ProfissionalId, h.ProfissionalNome, NoFusoDaClinica(h.Inicio), NoFusoDaClinica(h.Fim)))
                .ToList(),
            HaMaisHorarios: todos.Count > HorariosMaximosPorResposta);
    }

    // UTC do banco pro relógio da clínica, mantendo o deslocamento (-03:00) no texto.
    private DateTimeOffset NoFusoDaClinica(DateTime utc)
        => TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), relogio.Fuso);
}

public record DentistaMcp(Guid Id, string Nome, IReadOnlyList<string> Atendimento);

public record HorarioLivreMcp(Guid DentistaId, string Dentista, DateTimeOffset Inicio, DateTimeOffset Fim);

public record HorariosLivresMcp(DateOnly HojeNaClinica, IReadOnlyList<HorarioLivreMcp> Horarios, bool HaMaisHorarios);
