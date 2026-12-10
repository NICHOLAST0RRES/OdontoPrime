using Clinica.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OdontoPrime.Data;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

// Função: testar agendar, reagendar e cancelar pelo MCP, com dois pacientes (Maria e João) e tokens diferentes.
// Protege: paciente marcando em nome de outro, remarcando ou cancelando a consulta de outro,
// recepção sem conseguir cancelar, modelo travado num conflito, encaixe pelo MCP e consulta em cima da hora.
// Relógio padrão: sexta, 09/10, 10h. O dentista atende todo dia das 07h às 22h. As consultas são na segunda, 12/10.
[Collection(ColecaoDeIntegracao.Nome)]
public class FerramentasDeEscritaTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    private const string SegundaAsNove = "2026-10-12T09:00:00-03:00";

    [Fact]
    public async Task Paciente_agenda_pra_si_mesmo()
    {
        var (maria, _, dentista) = await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await ChamarAsync(cliente, "agendar", new()
        {
            ["dentistaId"] = dentista.ToString(),
            ["inicio"] = SegundaAsNove,
            ["tipoAtendimento"] = 1
        });

        Assert.True(resultado.IsError is null or false, Texto(resultado));
        var consulta = Assert.Single(await ConsultasAsync());
        Assert.Equal(maria, consulta.PacienteId);
        Assert.Equal(NaClinica(10, 12, 9).UtcDateTime, consulta.DataHora);
        Assert.Equal(nameof(ConsultaAgendada), Assert.Single(await OutboxAsync()).Tipo);   // o worker é avisado, como pela tela
    }

    [Fact]
    public async Task Paciente_nao_agenda_pra_outro()
    {
        var (maria, joao, dentista) = await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await ChamarAsync(cliente, "agendar", new()
        {
            ["dentistaId"] = dentista.ToString(),
            ["inicio"] = SegundaAsNove,
            ["tipoAtendimento"] = 1,
            ["pacienteId"] = joao.ToString()
        });

        Assert.True(resultado.IsError);
        Assert.Contains("suas próprias consultas", Texto(resultado));
        Assert.Empty(await ConsultasAsync());
    }

    [Fact]
    public async Task Paciente_nao_cancela_consulta_de_outro()
    {
        var (maria, joao, dentista) = await PrepararAsync();
        var consultaDoJoao = await AgendarAsync(joao, dentista, NaClinica(10, 12, 9));
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await ChamarAsync(cliente, "cancelar", new() { ["consultaId"] = consultaDoJoao.ToString() });

        Assert.True(resultado.IsError);
        Assert.Contains("Consulta não encontrada", Texto(resultado));   // nem confirma que a consulta existe
        Assert.Equal(StatusConsulta.AgendadaId, (await ConsultaAsync(consultaDoJoao)).StatusConsultaId);
    }

    [Fact]
    public async Task Paciente_nao_reagenda_consulta_de_outro()
    {
        var (maria, joao, dentista) = await PrepararAsync();
        var consultaDoJoao = await AgendarAsync(joao, dentista, NaClinica(10, 12, 9));
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await ChamarAsync(cliente, "reagendar", new()
        {
            ["consultaId"] = consultaDoJoao.ToString(),
            ["novoInicio"] = "2026-10-13T09:00:00-03:00"
        });

        Assert.True(resultado.IsError);
        Assert.Contains("Consulta não encontrada", Texto(resultado));
        Assert.Equal(NaClinica(10, 12, 9).UtcDateTime, (await ConsultaAsync(consultaDoJoao)).DataHora);
    }

    [Fact]
    public async Task Funcionario_cancela_consulta_de_qualquer_paciente()
    {
        var (_, joao, dentista) = await PrepararAsync();
        var consultaDoJoao = await AgendarAsync(joao, dentista, NaClinica(10, 12, 9));
        await using var cliente = await ConectarMcpAsync(ClienteDeFuncionario());

        var resultado = await ChamarAsync(cliente, "cancelar", new() { ["consultaId"] = consultaDoJoao.ToString() });

        Assert.True(resultado.IsError is null or false, Texto(resultado));
        Assert.Equal(StatusConsulta.CanceladaId, (await ConsultaAsync(consultaDoJoao)).StatusConsultaId);
    }

    [Fact]
    public async Task Horario_ocupado_orienta_a_buscar_outro()
    {
        var (maria, joao, dentista) = await PrepararAsync();
        await AgendarAsync(joao, dentista, NaClinica(10, 12, 9));
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await ChamarAsync(cliente, "agendar", new()
        {
            ["dentistaId"] = dentista.ToString(),
            ["inicio"] = SegundaAsNove,
            ["tipoAtendimento"] = 1
        });

        Assert.True(resultado.IsError);
        Assert.Contains("buscar_horarios_livres", Texto(resultado));   // o modelo sabe o que fazer em seguida
        Assert.Single(await ConsultasAsync());
    }

    [Fact]
    public async Task Fora_da_jornada_e_recusado_sem_virar_encaixe()
    {
        var (maria, _, dentista) = await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await ChamarAsync(cliente, "agendar", new()
        {
            ["dentistaId"] = dentista.ToString(),
            ["inicio"] = "2026-10-12T22:30:00-03:00",   // a jornada termina às 22h
            ["tipoAtendimento"] = 1
        });

        Assert.True(resultado.IsError);
        Assert.Contains("fora do atendimento", Texto(resultado));
        Assert.Empty(await ConsultasAsync());
    }

    [Fact]
    public async Task Antecedencia_minima_e_respeitada()
    {
        var (maria, _, dentista) = await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await ChamarAsync(cliente, "agendar", new()
        {
            ["dentistaId"] = dentista.ToString(),
            ["inicio"] = "2026-10-09T11:00:00-03:00",   // agora são 10h: só 1h de antecedência
            ["tipoAtendimento"] = 1
        });

        Assert.True(resultado.IsError);
        Assert.Contains("antecedência", Texto(resultado));
        Assert.Empty(await ConsultasAsync());
    }

    // ---------- Apoio ----------

    private async Task<(Guid Maria, Guid Joao, Guid Dentista)> PrepararAsync()
    {
        var (maria, dentista) = await CriarPacienteEDentistaAsync();
        var joao = await CriarSegundoPacienteAsync();
        return (maria, joao, dentista);
    }

    private async Task<CallToolResult> ChamarAsync(McpClient cliente, string ferramenta, Dictionary<string, object?> argumentos)
        => await cliente.CallToolAsync(ferramenta, argumentos, cancellationToken: Ct);

    private async Task<List<Consulta>> ConsultasAsync()
    {
        using var escopo = NovoEscopo();
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Consultas.AsNoTracking().ToListAsync(Ct);
    }
}
