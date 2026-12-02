using Microsoft.Extensions.DependencyInjection;
using OdontoPrime.Application;
using OdontoPrime.Data;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

[Collection(ColecaoDeIntegracao.Nome)]
public class AgendaServiceTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    private static readonly DateOnly Hoje = new(2026, 10, 9);      // sexta
    private static readonly DateOnly Segunda = new(2026, 10, 12);

    [Fact]
    public async Task Exemplo_do_plano_de_ponta_a_ponta()
    {
        var (pacienteId, anaId) = await CriarCenarioAsync();
        await AgendarAsync(pacienteId, anaId, NaClinica(10, 12, 8, 30));           // consulta 08:30–09:00
        await BloquearAsync(anaId, NaClinica(10, 12, 10), NaClinica(10, 12, 11));  // bloqueio 10:00–11:00

        var horarios = await BuscarAsync(anaId, Segunda, Segunda);

        var manha = horarios.Where(h => h.Inicio < NaClinica(10, 12, 12).UtcDateTime).Select(h => h.Inicio);
        Assert.Equal(
            new[] { "08:00", "09:00", "09:15", "09:30", "11:00", "11:15", "11:30" }
                .Select(h => NaClinica(10, 12, int.Parse(h[..2]), int.Parse(h[3..])).UtcDateTime),
            manha);
    }

    [Fact]
    public async Task Hoje_so_oferece_depois_da_antecedencia()
    {
        var (_, anaId) = await CriarCenarioAsync();

        var horarios = await BuscarAsync(anaId, Hoje, Hoje);

        // São 10h. Com 2h de antecedência, a manhã acabou: o primeiro horário é o começo da tarde.
        Assert.Equal(NaClinica(10, 9, 14).UtcDateTime, horarios.First().Inicio);
    }

    [Fact]
    public async Task Busca_acima_do_limite_e_recusada()
    {
        var (_, anaId) = await CriarCenarioAsync();

        var resultado = await ServicoAsync(s => s.HorariosLivresAsync(anaId, Segunda, Segunda.AddDays(31), TipoAtendimento.AvaliacaoId));

        Assert.Equal(TipoError.Invalido, resultado.TipoErro);   // 32 dias
    }

    [Fact]
    public async Task Dentista_inexistente_e_nao_encontrado()
    {
        var resultado = await ServicoAsync(s => s.HorariosLivresAsync(Guid.NewGuid(), Segunda, Segunda, TipoAtendimento.AvaliacaoId));

        Assert.Equal(TipoError.NaoEncontrado, resultado.TipoErro);
    }

    [Fact]
    public async Task Busca_sem_dentista_traz_todos()
    {
        var (_, anaId) = await CriarCenarioAsync();   // o helper padrão também cria um dentista, com jornada ampla

        var horarios = await BuscarAsync(profissionalId: null, Segunda, Segunda);

        Assert.Equal(2, horarios.Select(h => h.ProfissionalId).Distinct().Count());
        Assert.Contains(horarios, h => h.ProfissionalId == anaId);
    }

    // ---------- Apoio ----------

    // Paciente e dentista do helper padrão, mais a Dra. Ana com jornada comercial: seg–sex, 08–12 e 14–18.
    private async Task<(Guid PacienteId, Guid AnaId)> CriarCenarioAsync()
    {
        var (pacienteId, _) = await CriarPacienteEDentistaAsync();

        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        var ana = new Profissional("Dra. Ana", "71900000000", TipoProfissional.DentistaId, "CRO-BA 1111");
        ana.DefinirJornada(
            from dia in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
            from periodo in new[] { (Inicio: 8, Fim: 12), (Inicio: 14, Fim: 18) }
            select new PeriodoDeTrabalho(dia, new TimeOnly(periodo.Inicio, 0), new TimeOnly(periodo.Fim, 0)));

        db.Profissionais.Add(ana);
        await db.SaveChangesAsync(Ct);

        return (pacienteId, ana.Id);
    }

    private async Task<IReadOnlyList<HorarioLivre>> BuscarAsync(Guid? profissionalId, DateOnly de, DateOnly ate)
    {
        var resultado = await ServicoAsync(s => s.HorariosLivresAsync(profissionalId, de, ate, TipoAtendimento.AvaliacaoId));
        Assert.True(resultado.Sucesso, resultado.Erro);
        return resultado.Valor!;
    }

    private async Task<T> ServicoAsync<T>(Func<AgendaService, Task<T>> acao)
    {
        using var escopo = NovoEscopo();
        return await acao(escopo.ServiceProvider.GetRequiredService<AgendaService>());
    }

    private async Task BloquearAsync(Guid dentistaId, DateTimeOffset inicio, DateTimeOffset fim)
    {
        using var escopo = NovoEscopo();
        var resultado = await escopo.ServiceProvider.GetRequiredService<BloqueioService>()
            .CriarAsync(dentistaId, inicio.UtcDateTime, fim.UtcDateTime, "Reunião");
        Assert.True(resultado.Sucesso, resultado.Erro);
    }
}