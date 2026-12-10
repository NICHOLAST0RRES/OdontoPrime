using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OdontoPrime.Application;
using OdontoPrime.Autenticacao;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Mpc;

// Ferramentas MCP de pacientes e consultas. Sem regra de negócio aqui: só tradução e escopo.
// A escrita passa pelo ConsultaService, o mesmo da tela: outbox, trava por dentista e exclusion constraint continuam valendo.
// O escopo vem sempre da UsuarioDaRequisicao (o token), nunca de um parâmetro em que o modelo confie.
[McpServerToolType]
public class FerramentasDeConsulta(
    IClinicaDbContext db,
    ConsultaService servicoDeConsultas,
    RelogioDaClinica relogio,
    IOptions<OpcoesDaClinica> opcoes,
    UsuarioDaRequisicao usuario)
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

    // ---------- Escrita ----------

    [McpServerTool(Name = "agendar", Destructive = false, Idempotent = false)]
    [Description("Marca uma consulta. Use um horário devolvido por buscar_horarios_livres, copiando o campo inicio exatamente como veio (com o -03:00). " +
                 "Se quem está usando é o próprio paciente, omita pacienteId. Funcionários informam o pacienteId, obtido em buscar_pacientes. " +
                 "Confirme com a pessoa o dentista, o dia e o horário antes de chamar.")]
    public async Task<ConsultaMcp> Agendar(
        [Description("Id do dentista, de listar_dentistas ou de buscar_horarios_livres.")]
        Guid dentistaId,
        [Description("Início da consulta, exatamente como veio de buscar_horarios_livres. Exemplo: 2026-10-12T09:00:00-03:00.")]
        DateTimeOffset inicio,
        [Description("Tipo de atendimento: 1 = Avaliação, 2 = Limpeza, 3 = Restauração, 4 = Canal, 5 = Urgência.")]
        int tipoAtendimento,
        [Description("Id do paciente. Só funcionários informam; pacientes devem omitir.")]
        Guid? pacienteId = null,
        [Description("Observação opcional, como o motivo da consulta.")]
        string? observacao = null)
    {
        var alvo = usuario.PacienteAlvo(pacienteId);
        ExigirAntecedencia(inicio);

        // Sem motivo de encaixe: fora da jornada, a marcação é recusada. Encaixe é decisão da recepção, pela tela.
        var resultado = await servicoDeConsultas.AgendarAsync(alvo, dentistaId, inicio.UtcDateTime, tipoAtendimento,
            duracaoMinutos: null, observacao, motivoEncaixe: null);

        if (!resultado.Sucesso)
            throw ErroParaOModelo(resultado);

        return await ConsultaGravadaAsync(resultado.Valor!.Id);
    }

    [McpServerTool(Name = "reagendar", Destructive = true, Idempotent = false)]
    [Description("Muda o horário de uma consulta marcada, mantendo o dentista e o tipo de atendimento. " +
                 "Antes, busque um horário em buscar_horarios_livres com o dentistaId da consulta e copie o inicio exatamente como veio. " +
                 "Confirme com a pessoa antes de chamar.")]
    public async Task<ConsultaMcp> Reagendar(
        [Description("Id da consulta, de consultas_do_paciente.")]
        Guid consultaId,
        [Description("Novo início, exatamente como veio de buscar_horarios_livres. Exemplo: 2026-10-13T10:00:00-03:00.")]
        DateTimeOffset novoInicio)
    {
        await ExigirConsultaVisivelAsync(consultaId);
        ExigirAntecedencia(novoInicio);

        var resultado = await servicoDeConsultas.ReagendarAsync(consultaId, novoInicio.UtcDateTime);

        if (!resultado.Sucesso)
            throw ErroParaOModelo(resultado);

        return await ConsultaGravadaAsync(consultaId);
    }

    [McpServerTool(Name = "cancelar", Destructive = true, Idempotent = false)]
    [Description("Cancela uma consulta marcada. Não dá pra desfazer: confirme com a pessoa antes de chamar.")]
    public async Task<ConsultaMcp> Cancelar(
        [Description("Id da consulta, de consultas_do_paciente.")]
        Guid consultaId)
    {
        await ExigirConsultaVisivelAsync(consultaId);

        var resultado = await servicoDeConsultas.CancelarAsync(consultaId);

        if (!resultado.Sucesso)
            throw ErroParaOModelo(resultado);

        return await ConsultaGravadaAsync(consultaId);
    }

    // ---------- Apoio ----------

    // Paciente só enxerga as próprias consultas. A de outro responde igual a uma que não existe:
    // "sem permissão" confirmaria que ela existe.
    private async Task ExigirConsultaVisivelAsync(Guid consultaId)
    {
        var dono = await db.Consultas
            .AsNoTracking()
            .Where(c => c.Id == consultaId)
            .Select(c => (Guid?)c.PacienteId)
            .FirstOrDefaultAsync();

        var visivel = dono is not null && (usuario.EhFuncionario || dono == usuario.PacienteId);

        if (!visivel)
            throw new McpException("Consulta não encontrada.");
    }

    // A mesma antecedência da lista de horários livres: o serviço só recusa o passado.
    private void ExigirAntecedencia(DateTimeOffset inicio)
    {
        var horas = opcoes.Value.AntecedenciaMinimaEmHoras;

        if (inicio.UtcDateTime < relogio.AgoraUtc().AddHours(horas))
            throw new McpException($"Consultas precisam ser marcadas com pelo menos {horas} horas de antecedência. " +
                                   "Busque outro horário em buscar_horarios_livres.");
    }

    // O erro do domínio vira uma instrução que o modelo consegue seguir sozinho.
    private static McpException ErroParaOModelo(Result resultado) => resultado.TipoErro switch
    {
        TipoError.Conflito => new McpException(
            $"{resultado.Erro} Esse horário não está disponível: busque outro em buscar_horarios_livres."),
        TipoError.ForaDaJornada => new McpException(
            "Esse horário está fora do atendimento do dentista. Escolha um horário devolvido por buscar_horarios_livres."),
        _ => new McpException(resultado.Erro ?? "Não foi possível concluir a operação.")
    };

    // Devolve o que realmente ficou gravado, pro modelo confirmar à pessoa.
    private async Task<ConsultaMcp> ConsultaGravadaAsync(Guid consultaId)
    {
        var consulta = await db.Consultas
            .AsNoTracking()
            .Include(c => c.Profissional)
            .Include(c => c.TipoAtendimento)
            .Include(c => c.StatusConsulta)
            .FirstAsync(c => c.Id == consultaId);

        return ParaMcp(consulta);
    }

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
