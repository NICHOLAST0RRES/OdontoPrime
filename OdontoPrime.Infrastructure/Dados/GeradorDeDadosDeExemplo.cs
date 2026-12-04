using Microsoft.EntityFrameworkCore;
using OdontoPrime.Application;
using OdontoPrime.Data;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Infra.Dados;

// Popula um banco vazio com uma clínica de exemplo, pra demonstração no docker compose.
// Tudo é criado pelas classes do domínio: se algum dado violar uma regra, o gerador falha em vez de gravar lixo.
// As datas partem de "agora" no relógio da clínica, então a agenda de exemplo está sempre atual.
// Não grava eventos na outbox: os pacientes são fictícios e ninguém precisa ser notificado.
public class GeradorDeDadosDeExemplo(
    AppDbContext db,
    RelogioDaClinica relogio,
    PoliticaDeLembrete politicaDeLembrete,
    ILogger<GeradorDeDadosDeExemplo> logger)
{
    private const int DiasDeHistorico = 14;
    private const int DiasDeAgenda = 14;
    private const int QuantidadeDePacientes = 30;

    private static readonly TimeSpan Passo = TimeSpan.FromMinutes(PeriodoDeTrabalho.PassoEmMinutos);

    private static readonly string[] Nomes =
    [
        "Ana", "Bruno", "Camila", "Diego", "Eduarda", "Felipe", "Gabriela", "Henrique", "Isabela", "João",
        "Larissa", "Lucas", "Mariana", "Mateus", "Natália", "Otávio", "Paula", "Rafael", "Sabrina", "Thiago",
        "Vanessa", "Vinícius", "Yasmin", "Caio", "Beatriz", "Rodrigo", "Letícia", "Gustavo", "Fernanda", "Marcelo"
    ];

    private static readonly string[] Sobrenomes =
    [
        "Silva", "Santos", "Oliveira", "Souza", "Lima", "Pereira", "Costa", "Almeida",
        "Carvalho", "Ribeiro", "Barbosa", "Rocha", "Nascimento", "Araújo", "Moreira"
    ];

    private static readonly string[] Observacoes =
    [
        "Retorno", "Sensibilidade ao frio", "Prefere horário da manhã", "Primeira consulta", "Trazer exames"
    ];

    // Semente fixa: toda execução gera os mesmos nomes e a mesma distribuição.
    private readonly Random _sorteio = new(2026);

    // Devolve true se gerou os dados, false se o banco já tinha pacientes.
    public async Task<bool> PopularSeVazioAsync(CancellationToken ct = default)
    {
        if (await db.Pacientes.IgnoreQueryFilters().AnyAsync(ct))
        {
            logger.LogInformation("Dados de exemplo: o banco já tem pacientes, nada foi gerado.");
            return false;
        }

        var agora = relogio.AgoraUtc();
        var hoje = DateOnly.FromDateTime(relogio.HojeNaClinica());
        var tipos = await db.TiposAtendimento.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);

        // Uma transação só: ou a clínica de exemplo inteira é gravada, ou nada é.
        await using var transacao = await db.Database.BeginTransactionAsync(ct);

        // Os convênios vão primeiro: o Id vem do banco, e o paciente precisa dele.
        var convenios = new[] { "Particular", "Unimed Odonto", "Amil Dental" }
            .Select(nome => new Convenio { Nome = nome })
            .ToList();
        db.Convenios.AddRange(convenios);
        await db.SaveChangesAsync(ct);

        var pacientes = CriarPacientes(convenios);
        var dentistas = CriarDentistas();
        var bloqueios = CriarBloqueios(dentistas[0], hoje, agora);
        var consultas = CriarConsultas(pacientes, dentistas, bloqueios, tipos, hoje, agora);
        consultas.Add(CriarEncaixe(pacientes, dentistas[2], tipos, hoje, agora));

        db.AddRange(pacientes);
        db.AddRange(dentistas);
        db.AddRange(bloqueios);
        db.AddRange(consultas);
        await db.SaveChangesAsync(ct);

        await transacao.CommitAsync(ct);

        logger.LogInformation(
            "Dados de exemplo criados: {Convenios} convênios, {Pacientes} pacientes, {Dentistas} dentistas, {Consultas} consultas.",
            convenios.Count, pacientes.Count, dentistas.Count, consultas.Count);
        return true;
    }

    // ---------- Cadastros ----------

    private List<Paciente> CriarPacientes(List<Convenio> convenios)
    {
        var cpfsUsados = new HashSet<string>();

        return Nomes.Take(QuantidadeDePacientes).Select(primeiroNome =>
        {
            var nome = $"{primeiroNome} {Sortear(Sobrenomes)}";

            string cpf;
            do { cpf = GerarCpf(); } while (!cpfsUsados.Add(cpf));

            var telefone = $"719{_sorteio.Next(10_000_000, 99_999_999)}";
            var email = $"{SemAcento(nome).ToLowerInvariant().Replace(' ', '.')}@example.com";

            return new Paciente(nome, cpf, telefone, email, Sortear(convenios).Id);
        }).ToList();
    }

    // Três jornadas diferentes, pra agenda e os horários livres terem variedade.
    private static List<Profissional> CriarDentistas() =>
    [
        Dentista("Dra. Ana Ribeiro", "71988880001", "CRO-BA 10234",
            DiasUteis(new TimeOnly(8, 0), new TimeOnly(12, 0))
                .Concat(DiasUteis(new TimeOnly(13, 0), new TimeOnly(18, 0)))),

        Dentista("Dr. Carlos Menezes", "71988880002", "CRO-BA 11876",
            DiasUteis(new TimeOnly(8, 0), new TimeOnly(12, 0))
                .Append(new PeriodoDeTrabalho(DayOfWeek.Saturday, new TimeOnly(8, 0), new TimeOnly(12, 0)))),

        Dentista("Dra. Juliana Prado", "71988880003", "CRO-BA 12450",
            DiasUteis(new TimeOnly(13, 0), new TimeOnly(19, 0)))
    ];

    private static Profissional Dentista(string nome, string telefone, string cro, IEnumerable<PeriodoDeTrabalho> jornada)
    {
        var dentista = new Profissional(nome, telefone, TipoProfissional.DentistaId, cro);
        dentista.DefinirJornada(jornada);
        return dentista;
    }

    // Uma tarde bloqueada daqui a alguns dias: aparece na agenda e some dos horários livres.
    private List<Bloqueio> CriarBloqueios(Profissional dentista, DateOnly hoje, DateTime agora)
    {
        var dia = ProximoDiaUtil(hoje.AddDays(2));
        var inicio = relogio.ParaUtc(dia.ToDateTime(new TimeOnly(13, 0)));
        var fim = relogio.ParaUtc(dia.ToDateTime(new TimeOnly(18, 0)));

        return [new Bloqueio(dentista.Id, inicio, fim, "Congresso de odontologia", agora)];
    }

    // ---------- Consultas ----------

    // Percorre a jornada de cada dentista, dia a dia, ocupando parte dos horários e deixando buracos.
    private List<Consulta> CriarConsultas(
        List<Paciente> pacientes, List<Profissional> dentistas, List<Bloqueio> bloqueios,
        Dictionary<int, TipoAtendimento> tipos, DateOnly hoje, DateTime agora)
    {
        var consultas = new List<Consulta>();

        for (var dia = hoje.AddDays(-DiasDeHistorico); dia <= hoje.AddDays(DiasDeAgenda); dia = dia.AddDays(1))
        foreach (var dentista in dentistas)
        foreach (var periodo in dentista.JornadaEm(dia, relogio.Fuso))
        {
            var inicio = periodo.Inicio;

            while (inicio < periodo.Fim)
            {
                var tipo = SortearTipo(tipos);
                var horario = new Intervalo(inicio, inicio.AddMinutes(tipo.DuracaoPadraoMinutos));

                var cabe = periodo.Contem(horario);
                var livre = !bloqueios.Any(b => b.ProfissionalId == dentista.Id && b.Periodo.Sobrepoe(horario));

                if (cabe && livre && _sorteio.NextDouble() < ChanceDeOcupar(dia, hoje))
                {
                    consultas.Add(CriarConsulta(Sortear(pacientes).Id, dentista.Id, tipo, horario.Inicio, dia, hoje, agora));
                    inicio = horario.Fim;
                }
                else
                {
                    inicio += Passo * _sorteio.Next(2, 5);   // buraco de 30 a 60 minutos
                }
            }
        }

        return consultas;
    }

    private Consulta CriarConsulta(Guid pacienteId, Guid dentistaId, TipoAtendimento tipo,
        DateTime inicio, DateOnly dia, DateOnly hoje, DateTime agora)
    {
        var observacao = _sorteio.NextDouble() < 0.2 ? Sortear(Observacoes) : null;

        if (inicio > agora)
        {
            var futura = new Consulta(pacienteId, dentistaId, tipo, null, inicio, observacao,
                agora, politicaDeLembrete.CalcularLembrarEm(inicio, agora));

            if (_sorteio.NextDouble() < 0.05)
                futura.Cancelar(agora);

            return futura;
        }

        // No passado: o construtor recusa datas passadas, então a consulta "nasce" no dia em que teria sido marcada.
        var marcadaEm = inicio.AddDays(-_sorteio.Next(1, 15));
        var consulta = new Consulta(pacienteId, dentistaId, tipo, null, inicio, observacao, marcadaEm, lembrarEm: null);

        // Começou hoje: fica sem desfecho e aparece em "Aguardando registro".
        if (dia == hoje)
            return consulta;

        var desfecho = _sorteio.NextDouble();
        if (desfecho < 0.10)
            consulta.MarcarFalta(consulta.Fim);
        else if (desfecho < 0.20)
            consulta.Cancelar(marcadaEm.AddHours(2));
        else
            consulta.MarcarComoRealizada(consulta.Fim);

        return consulta;
    }

    // Uma urgência às 19h, depois do fim da jornada da Dra. Juliana: só entra como encaixe.
    private Consulta CriarEncaixe(List<Paciente> pacientes, Profissional dentista,
        Dictionary<int, TipoAtendimento> tipos, DateOnly hoje, DateTime agora)
    {
        var dia = ProximoDiaUtil(hoje.AddDays(1));
        var inicio = relogio.ParaUtc(dia.ToDateTime(new TimeOnly(19, 0)));

        var encaixe = new Consulta(Sortear(pacientes).Id, dentista.Id, tipos[TipoAtendimento.UrgenciaId], null,
            inicio, "Dor aguda no dente 26", agora, politicaDeLembrete.CalcularLembrarEm(inicio, agora));
        encaixe.MarcarComoEncaixe("Paciente com dor e sem outro horário disponível");

        return encaixe;
    }

    // Passado mais cheio que o futuro: a agenda vai esvaziando, como numa clínica de verdade.
    private static double ChanceDeOcupar(DateOnly dia, DateOnly hoje)
    {
        var diasAFrente = dia.DayNumber - hoje.DayNumber;
        return diasAFrente <= 0 ? 0.35 : Math.Max(0.10, 0.35 - 0.02 * diasAFrente);
    }

    // Avaliação e limpeza são as mais comuns; canal e urgência, as mais raras.
    private TipoAtendimento SortearTipo(Dictionary<int, TipoAtendimento> tipos)
    {
        var sorteio = _sorteio.NextDouble();
        var id = sorteio switch
        {
            < 0.35 => TipoAtendimento.AvaliacaoId,
            < 0.65 => TipoAtendimento.LimpezaId,
            < 0.85 => TipoAtendimento.RestauracaoId,
            < 0.95 => TipoAtendimento.CanalId,
            _ => TipoAtendimento.UrgenciaId
        };
        return tipos[id];
    }

    // ---------- Apoio ----------

    private T Sortear<T>(IReadOnlyList<T> itens) => itens[_sorteio.Next(itens.Count)];

    private static IEnumerable<PeriodoDeTrabalho> DiasUteis(TimeOnly inicio, TimeOnly fim) =>
        new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
            .Select(dia => new PeriodoDeTrabalho(dia, inicio, fim));

    private static DateOnly ProximoDiaUtil(DateOnly aPartirDe)
    {
        var dia = aPartirDe;
        while (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            dia = dia.AddDays(1);
        return dia;
    }

    // CPF fictício, mas com os dígitos verificadores certos: passa na validação do domínio.
    private string GerarCpf()
    {
        var digitos = new int[11];
        for (var i = 0; i < 9; i++)
            digitos[i] = _sorteio.Next(10);

        digitos[9] = DigitoVerificador(digitos, 9);
        digitos[10] = DigitoVerificador(digitos, 10);

        var cpf = string.Concat(digitos);
        return Cpf.EhValido(cpf) ? cpf : GerarCpf();   // descarta o raro caso de todos os dígitos iguais
    }

    private static int DigitoVerificador(int[] digitos, int quantidade)
    {
        var soma = 0;
        for (var i = 0; i < quantidade; i++)
            soma += digitos[i] * (quantidade + 1 - i);

        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    private static string SemAcento(string texto) =>
        string.Concat(texto.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                        != System.Globalization.UnicodeCategory.NonSpacingMark));
}
