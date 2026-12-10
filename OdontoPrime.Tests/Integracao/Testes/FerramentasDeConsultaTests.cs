using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OdontoPrime.Data;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

// Função: testar as ferramentas MCP de consulta com dois pacientes (Maria e João) e tokens diferentes.
// Protege: paciente vendo ou pedindo consultas de outro, funcionário sem dizer de qual paciente,
// paciente listando outros pacientes e CPF completo chegando ao modelo.
// Relógio padrão: sexta, 09/10, 10h. As consultas são na segunda, 12/10.
[Collection(ColecaoDeIntegracao.Nome)]
public class FerramentasDeConsultaTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    [Fact]
    public async Task Paciente_ve_so_as_proprias_consultas()
    {
        var (maria, _, consultaDaMaria, consultaDoJoao) = await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await cliente.CallToolAsync("consultas_do_paciente", new Dictionary<string, object?>(), cancellationToken: Ct);

        var texto = Texto(resultado);
        Assert.True(resultado.IsError is null or false, texto);
        Assert.Contains(consultaDaMaria.ToString(), texto);
        Assert.DoesNotContain(consultaDoJoao.ToString(), texto);
    }

    [Fact]
    public async Task Paciente_que_informa_o_id_de_outro_e_recusado()
    {
        var (maria, joao, _, consultaDoJoao) = await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await cliente.CallToolAsync("consultas_do_paciente",
            new Dictionary<string, object?> { ["pacienteId"] = joao.ToString() }, cancellationToken: Ct);

        Assert.True(resultado.IsError);
        Assert.Contains("suas próprias consultas", Texto(resultado));
        Assert.DoesNotContain(consultaDoJoao.ToString(), Texto(resultado));
    }

    [Fact]
    public async Task Funcionario_precisa_informar_o_paciente()
    {
        await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDeFuncionario());

        var resultado = await cliente.CallToolAsync("consultas_do_paciente", new Dictionary<string, object?>(), cancellationToken: Ct);

        Assert.True(resultado.IsError);
        Assert.Contains("Informe o pacienteId", Texto(resultado));
    }

    [Fact]
    public async Task Funcionario_ve_as_consultas_de_qualquer_paciente()
    {
        var (_, joao, _, consultaDoJoao) = await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDeFuncionario());

        var resultado = await cliente.CallToolAsync("consultas_do_paciente",
            new Dictionary<string, object?> { ["pacienteId"] = joao.ToString() }, cancellationToken: Ct);

        Assert.Contains(consultaDoJoao.ToString(), Texto(resultado));
    }

    [Fact]
    public async Task Paciente_nao_busca_outros_pacientes()
    {
        var (maria, _, _, _) = await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDePaciente(maria));

        var resultado = await cliente.CallToolAsync("buscar_pacientes",
            new Dictionary<string, object?> { ["texto"] = "João" }, cancellationToken: Ct);

        Assert.True(resultado.IsError);
        Assert.DoesNotContain("João Outro", Texto(resultado));
    }

    [Fact]
    public async Task Busca_de_paciente_devolve_cpf_mascarado()
    {
        await PrepararAsync();
        await using var cliente = await ConectarMcpAsync(ClienteDeFuncionario());

        var resultado = await cliente.CallToolAsync("buscar_pacientes",
            new Dictionary<string, object?> { ["texto"] = "maria" }, cancellationToken: Ct);

        var texto = Texto(resultado);
        Assert.Contains("Maria Teste", texto);
        Assert.DoesNotContain("52998224725", texto);   // CPF completo da Maria nunca chega ao modelo
    }

    // ---------- Apoio ----------

    // Maria (da base) e João, cada um com uma consulta na segunda, no mesmo dentista.
    private async Task<(Guid Maria, Guid Joao, Guid ConsultaDaMaria, Guid ConsultaDoJoao)> PrepararAsync()
    {
        var (maria, dentista) = await CriarPacienteEDentistaAsync();
        var joao = await CriarJoaoAsync();

        var consultaDaMaria = await AgendarAsync(maria, dentista, NaClinica(10, 12, 9));
        var consultaDoJoao = await AgendarAsync(joao, dentista, NaClinica(10, 12, 11));

        return (maria, joao, consultaDaMaria, consultaDoJoao);
    }

    private async Task<Guid> CriarJoaoAsync()
    {
        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var convenioId = await db.Convenios.Select(c => c.Id).FirstAsync(Ct);

        var joao = new Paciente("João Outro", "11144477735", "71999991111", "joao@teste.com", convenioId);
        db.Pacientes.Add(joao);
        await db.SaveChangesAsync(Ct);
        return joao.Id;
    }
}
