using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OdontoPrime.Application;
using OdontoPrime.Data;
using OdontoPrime.Domain.Models;
using OdontoPrime.Infra.Dados;

namespace OdontoPrime.Tests;

// Função: rodar o gerador de dados de exemplo num banco de verdade e conferir a clínica que ele monta.
// Protege: dados duplicados a cada subida do compose, o gerador mexendo num banco que já tem dados reais,
// consultas fora da jornada ou em cima de um bloqueio, eventos fictícios indo pro worker
// e uma demonstração sem algum dos casos que as telas mostram (faltas, encaixe, aguardando registro).
// O relógio de teste está na sexta, 09/10, 10h: a Dra. Ana e o Dr. Carlos já atenderam de manhã.
[Collection(ColecaoDeIntegracao.Nome)]
public class GeradorDeDadosDeExemploTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    [Fact]
    public async Task Banco_vazio_ganha_a_clinica_de_exemplo()
    {
        var gerou = await GerarAsync();

        Assert.True(gerou);
        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(3, await db.Convenios.CountAsync(Ct));
        Assert.Equal(30, await db.Pacientes.CountAsync(Ct));
        Assert.Equal(3, await db.Profissionais.CountAsync(Ct));
        Assert.True(await db.Consultas.CountAsync(Ct) > 50);
    }

    [Fact]
    public async Task Segunda_execucao_nao_duplica_nada()
    {
        await GerarAsync();
        var consultasAntes = await ContarConsultasAsync();

        var gerouDeNovo = await GerarAsync();

        Assert.False(gerouDeNovo);
        Assert.Equal(consultasAntes, await ContarConsultasAsync());
    }

    [Fact]
    public async Task Banco_com_pacientes_nao_e_tocado()
    {
        await CriarPacienteEDentistaAsync();   // um convênio, um paciente e um dentista "de verdade"

        var gerou = await GerarAsync();

        Assert.False(gerou);
        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Convenios.CountAsync(Ct));
        Assert.Equal(1, await db.Pacientes.CountAsync(Ct));
        Assert.Equal(0, await db.Consultas.CountAsync(Ct));
    }

    [Fact]
    public async Task Consultas_respeitam_jornada_e_bloqueios_menos_o_encaixe()
    {
        await GerarAsync();

        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var relogio = escopo.ServiceProvider.GetRequiredService<RelogioDaClinica>();
        var dentistas = await db.Profissionais.AsNoTracking().ToDictionaryAsync(p => p.Id, Ct);
        var bloqueios = await db.Bloqueios.AsNoTracking().ToListAsync(Ct);
        var consultas = await db.Consultas.AsNoTracking()
            .Where(c => !c.Encaixe && c.StatusConsultaId != StatusConsulta.CanceladaId)
            .ToListAsync(Ct);

        Assert.All(consultas, consulta =>
        {
            var dia = DateOnly.FromDateTime(relogio.ParaHorarioDaClinica(consulta.DataHora));
            var jornada = dentistas[consulta.ProfissionalId].JornadaEm(dia, relogio.Fuso);
            var bloqueiosDoDentista = bloqueios
                .Where(b => b.ProfissionalId == consulta.ProfissionalId)
                .Select(b => b.Periodo)
                .ToList();

            Assert.Equal(SituacaoDoHorario.Livre, RegraDaAgenda.Avaliar(consulta.Periodo, jornada, bloqueiosDoDentista));
        });
    }

    [Fact]
    public async Task Tem_um_pouco_de_cada_situacao_que_as_telas_mostram()
    {
        await GerarAsync();

        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = Relogio.GetUtcNow().UtcDateTime;
        var consultas = await db.Consultas.AsNoTracking().ToListAsync(Ct);

        Assert.Contains(consultas, c => c.StatusConsultaId == StatusConsulta.RealizadaId);
        Assert.Contains(consultas, c => c.StatusConsultaId == StatusConsulta.FaltouId);
        Assert.Contains(consultas, c => c.StatusConsultaId == StatusConsulta.CanceladaId);
        Assert.Contains(consultas, c => c.StatusConsultaId == StatusConsulta.AgendadaId && c.DataHora > agora);   // agenda futura
        Assert.Contains(consultas, c => c.StatusConsultaId == StatusConsulta.AgendadaId && c.DataHora <= agora);  // aguardando registro
        Assert.Single(consultas, c => c.Encaixe);
        Assert.Single(await db.Bloqueios.ToListAsync(Ct));
    }

    [Fact]
    public async Task Nao_gera_eventos_na_outbox()
    {
        await GerarAsync();

        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Cpfs_sao_validos_e_nao_se_repetem()
    {
        await GerarAsync();

        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var cpfs = await db.Pacientes.AsNoTracking().Select(p => p.Cpf).ToListAsync(Ct);

        Assert.All(cpfs, cpf => Assert.True(Cpf.EhValido(cpf), $"CPF inválido: {cpf}"));
        Assert.Equal(cpfs.Count, cpfs.Distinct().Count());
    }

    // ---------- Apoio ----------

    private async Task<bool> GerarAsync()
    {
        using var escopo = NovoEscopo();
        var gerador = ActivatorUtilities.CreateInstance<GeradorDeDadosDeExemplo>(escopo.ServiceProvider);
        return await gerador.PopularSeVazioAsync(Ct);
    }

    private async Task<int> ContarConsultasAsync()
    {
        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Consultas.CountAsync(Ct);
    }
}
