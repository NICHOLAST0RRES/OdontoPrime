using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using OdontoPrime.Api.Dtos.Autenticacao;
using OdontoPrime.Autenticacao;
using OdontoPrime.Data;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

// Protege a porta por onde o Gestão pede o token de um paciente: quem pode chamar,
// pra qual paciente o token sai e o que acontece quando o telefone não identifica um paciente só.
[Collection(ColecaoDeIntegracao.Nome)]
public class TokenPorTelefoneTests(InfraDeTeste infra) : TesteDeIntegracao(infra)
{
    private const string Rota = "Autenticacao/token-paciente-por-telefone";
    private const string TelefoneDaMaria = "5571999990000";   // cadastrado como 71999990000

    // ---------- Quem pode chamar ----------

    [Fact]
    public async Task Sem_a_chave_responde_401()
    {
        var resposta = await PedirAsync(Infra.App.CreateClient(), TelefoneDaMaria);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("chave-errada-com-mais-de-trinta-e-dois-caracteres")]
    public async Task Com_a_chave_errada_responde_401(string chave)
    {
        var resposta = await PedirAsync(ClienteComChave(chave), TelefoneDaMaria);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData(AppDeTeste.ChaveDoGestao)]
    public async Task Sem_chave_configurada_a_rota_fica_fechada(string chave)
    {
        await using var semChave = Infra.App.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<OpcoesDeAutenticacao>(opcoes => opcoes.ChaveDoGestao = "")));
        var cliente = semChave.CreateClient();
        cliente.DefaultRequestHeaders.TryAddWithoutValidation(ChaveDoGestaoHandler.Cabecalho, chave);

        var resposta = await PedirAsync(cliente, TelefoneDaMaria);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Token_de_funcionario_nao_abre_esta_rota()
    {
        var resposta = await PedirAsync(ClienteDeFuncionario(), TelefoneDaMaria);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task A_chave_do_gestao_nao_abre_as_outras_rotas()
    {
        var gestao = ClienteDoGestao();

        var pacientes = await gestao.GetAsync("Paciente", Ct);
        var tokenPorId = await gestao.PostAsJsonAsync(
            "Autenticacao/token-paciente", new AutenticacaoDtos.TokenPacienteRequestDTO(Guid.NewGuid()), Ct);
        var mcp = await gestao.PostAsJsonAsync("mcp", new { }, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, pacientes.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, tokenPorId.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, mcp.StatusCode);
    }

    // ---------- Pra quem o token sai ----------

    [Fact]
    public async Task Telefone_de_um_paciente_devolve_o_token_dele()
    {
        var (mariaId, _) = await CriarPacienteEDentistaAsync();
        await CriarSegundoPacienteAsync();   // outro telefone: não atrapalha

        var resposta = await PedirAsync(ClienteDoGestao(), TelefoneDaMaria);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var emitido = await resposta.Content.ReadFromJsonAsync<AutenticacaoDtos.TokenResponseDTO>(Ct);
        var token = new JsonWebTokenHandler().ReadJsonWebToken(emitido!.Token);
        Assert.Equal(mariaId.ToString(), token.GetClaim(TiposDeClaim.PacienteId).Value);
        Assert.Equal(Perfis.Paciente, token.GetClaim(TiposDeClaim.Perfil).Value);
        Assert.Equal(Relogio.GetUtcNow().AddMinutes(60), emitido.ExpiraEm);
    }

    [Fact]
    public async Task O_token_emitido_abre_o_mcp()
    {
        await CriarPacienteEDentistaAsync();
        var resposta = await PedirAsync(ClienteDoGestao(), TelefoneDaMaria);
        var emitido = await resposta.Content.ReadFromJsonAsync<AutenticacaoDtos.TokenResponseDTO>(Ct);

        await using var mcp = await ConectarMcpAsync(ClienteCom(emitido!.Token));

        Assert.NotEmpty(await mcp.ListToolsAsync(cancellationToken: Ct));
    }

    // ---------- Quando o telefone não identifica um paciente ----------

    [Fact]
    public async Task Telefone_de_dois_pacientes_responde_409()
    {
        await CriarPacienteEDentistaAsync();
        await CriarFilhoComOTelefoneDaMariaAsync();

        var resposta = await PedirAsync(ClienteDoGestao(), TelefoneDaMaria);

        Assert.Equal(HttpStatusCode.Conflict, resposta.StatusCode);
    }

    [Fact]
    public async Task Paciente_desativado_nao_conta()
    {
        var (mariaId, _) = await CriarPacienteEDentistaAsync();
        await DesativarAsync(mariaId);

        var resposta = await PedirAsync(ClienteDoGestao(), TelefoneDaMaria);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
    }

    [Fact]
    public async Task Telefone_sem_paciente_responde_404()
    {
        var resposta = await PedirAsync(ClienteDoGestao(), "5571900001111");

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
    }

    [Fact]
    public async Task Telefone_de_fora_do_Brasil_responde_400()
    {
        var resposta = await PedirAsync(ClienteDoGestao(), "+1 415 555 0100");

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    // ---------- Apoio ----------

    private static Task<HttpResponseMessage> PedirAsync(HttpClient cliente, string telefone)
        => cliente.PostAsJsonAsync(Rota, new AutenticacaoDtos.TokenPorTelefoneRequestDTO(telefone), Ct);

    private HttpClient ClienteDoGestao() => ClienteComChave(AppDeTeste.ChaveDoGestao);

    private HttpClient ClienteComChave(string chave)
    {
        var cliente = Infra.App.CreateClient();
        cliente.DefaultRequestHeaders.TryAddWithoutValidation(ChaveDoGestaoHandler.Cabecalho, chave);
        return cliente;
    }

    // Mesmo número, digitado de outro jeito: só o telefone normalizado mostra que é repetido.
    private async Task CriarFilhoComOTelefoneDaMariaAsync()
    {
        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var convenioId = db.Convenios.Select(c => c.Id).First();

        db.Pacientes.Add(new Paciente("Pedro Filho", "11144477735", "(71) 99999-0000", "maria@teste.com", convenioId));
        await db.SaveChangesAsync(Ct);
    }

    private async Task DesativarAsync(Guid pacienteId)
    {
        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        var paciente = db.Pacientes.Single(p => p.Id == pacienteId);
        paciente.Desativar();
        await db.SaveChangesAsync(Ct);
    }
}
