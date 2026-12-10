using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OdontoPrime.Application;
using OdontoPrime.Autenticacao;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Mpc;

// Ferramentas MCP de pacientes e consultas. Sem regra de negócio aqui: só tradução e escopo.
// O escopo vem sempre da UsuarioDaRequisicao (o token), nunca de um parâmetro em que o modelo confie.
[McpServerToolType]
public class FerramentasDeConsulta(IClinicaDbContext db, RelogioDaClinica relogio, UsuarioDaRequisicao usuario)
{
    private const int PacientesMaximosPorBusca = 10;
    private const int ConsultasMaximasPorResposta = 20;
    private const int DiasDeHistorico = 30;

    [McpServerTool(Name = "buscar_pacientes", ReadOnly = true)]
    [Description("Busca pacientes pelo nome (ou parte dele) ou pelo CPF. Só funcionários da clínica podem usar. " +
                 "Use pra descobrir o pacienteId antes de consultar ou marcar. O CPF vem mascarado.")]
    public async Task<IReadOnlyList<PacienteMcp>> BuscarPacientes(
        [Description("Nome, parte do nome (pelo menos 3 letras) ou CPF, com ou sem pontuação.")]
        string texto)
    {
        usuario.ExigirFuncionario();

        if (string.IsNullOrWhiteSpace(texto) || texto.Trim().Length < 3)
            throw new McpException("Informe pelo menos 3 letras do nome ou o CPF.");

        var cpf = Cpf.Normalizar(texto);
        var nome = texto.Trim().ToLower();

        var pacientes = await db.Pacientes
            .AsNoTracking()
            .Where(p => (cpf.Length == 11 && p.Cpf == cpf) || p.Nome.ToLower().Contains(nome))
            .OrderBy(p => p.Nome)
            .Take(PacientesMaximosPorBusca)
            .ToListAsync();

        return pacientes.Select(p => new PacienteMcp(p.Id, p.Nome, MascararCpf(p.Cpf))).ToList();
    }

    [McpServerTool(Name = "consultas_do_paciente", ReadOnly = true)]
    [Description("Lista as consultas de um paciente: as próximas e, se pedido, as dos últimos 30 dias. " +
                 "Se quem está usando é o próprio paciente, omita pacienteId: o sistema já sabe quem ele é. " +
                 "Funcionários informam o pacienteId, obtido em buscar_pacientes. Horários no fuso da clínica (America/Bahia).")]
    public async Task<ConsultasDoPacienteMcp> ConsultasDoPaciente(
        [Description("Id do paciente. Só funcionários informam; pacientes devem omitir.")]
        Guid? pacienteId = null,
        [Description("true pra incluir também as consultas dos últimos 30 dias.")]
        bool incluirPassadas = false)
    {
        var alvo = usuario.PacienteAlvo(pacienteId);

        var agora = relogio.AgoraUtc();
        var desde = incluirPassadas ? agora.AddDays(-DiasDeHistorico) : agora;

        var consultas = await db.Consultas
            .AsNoTracking()
            .Include(c => c.Profissional)
            .Include(c => c.TipoAtendimento)
            .Include(c => c.StatusConsulta)
            .Where(c => c.PacienteId == alvo && c.Fim >= desde)
            .OrderBy(c => c.DataHora)
            .Take(ConsultasMaximasPorResposta)
            .ToListAsync();

        return new ConsultasDoPacienteMcp(
            DateOnly.FromDateTime(relogio.HojeNaClinica()),
            consultas.Select(ParaMcp).ToList());
    }

    // ---------- Apoio ----------

    private ConsultaMcp ParaMcp(Consulta c) => new(
        c.Id, c.Profissional.Nome, c.TipoAtendimento.Nome, c.StatusConsulta.Nome,
        NoFusoDaClinica(c.DataHora), NoFusoDaClinica(c.Fim), c.Encaixe);

    private DateTimeOffset NoFusoDaClinica(DateTime utc)
        => TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), relogio.Fuso);

    // Só o miolo do CPF: o bastante pra diferenciar dois pacientes, sem expor o documento ao modelo.
    private static string MascararCpf(string cpf) => cpf.Length == 11 ? $"***.{cpf[3..6]}.{cpf[6..9]}-**" : "***";
}

public record PacienteMcp(Guid Id, string Nome, string Cpf);

public record ConsultaMcp(Guid Id, string Dentista, string TipoAtendimento, string Status,
    DateTimeOffset Inicio, DateTimeOffset Fim, bool Encaixe);

public record ConsultasDoPacienteMcp(DateOnly HojeNaClinica, IReadOnlyList<ConsultaMcp> Consultas);
