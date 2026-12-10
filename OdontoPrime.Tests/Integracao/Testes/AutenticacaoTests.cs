using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OdontoPrime.Api.Dtos.Autenticacao;
using OdontoPrime.Autenticacao;
using OdontoPrime.Data;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

[Collection(ColecaoDeIntegracao.Nome)]
public class AutenticacaoTests (InfraDeTeste infra) : TesteDeIntegracao(infra)
{
     private const string Senha = "senha-da-recepcao";

    [Fact]
    public async Task Sem_token_a_api_responde_401()
    {
        var api = Infra.App.CreateClient();

        var resposta = await api.GetAsync("Paciente", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Login_com_senha_certa_abre_a_api()
    {
        await CriarRecepcaoAsync();
        var anonimo = Infra.App.CreateClient();

        var login = await anonimo.PostAsJsonAsync("Autenticacao/login", new AutenticacaoDtos.LoginRequestDTO("recepcao", Senha), Ct);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = await login.Content.ReadFromJsonAsync<AutenticacaoDtos.TokenResponseDTO>(Ct);

        var resposta = await ClienteCom(token!.Token).GetAsync("Paciente", Ct);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task Senha_errada_e_login_inexistente_recebem_a_mesma_resposta()
    {
        await CriarRecepcaoAsync();
        var anonimo = Infra.App.CreateClient();

        var senhaErrada = await anonimo.PostAsJsonAsync("Autenticacao/login", new AutenticacaoDtos.LoginRequestDTO("recepcao", "errada"), Ct);
        var loginInexistente = await anonimo.PostAsJsonAsync("Autenticacao/login", new AutenticacaoDtos.LoginRequestDTO("ninguem", Senha), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, senhaErrada.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, loginInexistente.StatusCode);
        Assert.Equal(await senhaErrada.Content.ReadAsStringAsync(Ct), await loginInexistente.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Token_de_paciente_nao_abre_as_rotas_da_recepcao()
    {
        var (pacienteId, _) = await CriarPacienteEDentistaAsync();
        var emissao = await ClienteDeFuncionario().PostAsJsonAsync("Autenticacao/token-paciente", new AutenticacaoDtos.TokenPacienteRequestDTO(pacienteId), Ct);
        var tokenDoPaciente = await emissao.Content.ReadFromJsonAsync<AutenticacaoDtos.TokenResponseDTO>(Ct);

        var resposta = await ClienteCom(tokenDoPaciente!.Token).GetAsync("Paciente", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);   // autenticado, mas sem permissão
    }

    [Fact]
    public async Task Token_assinado_com_outra_chave_e_recusado()
    {
        var falsario = new EmissorDeToken(
            Options.Create(new OpcoesDeAutenticacao { ChaveDeAssinatura = "uma-chave-diferente-com-mais-de-32-caracteres" }),
            Relogio);
        var tokenForjado = falsario.ParaFuncionario(Guid.NewGuid(), "Intruso").Token;

        var resposta = await ClienteCom(tokenForjado).GetAsync("Paciente", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Token_de_funcionario_vence_depois_do_turno()
    {
        var api = ClienteDeFuncionario();                 // emitido às 10h, vale até as 18h
        Relogio.Ajustar(NaClinica(10, 9, 18, 1));

        var resposta = await api.GetAsync("Paciente", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Token_de_paciente_so_pra_paciente_que_existe()
    {
        var resposta = await ClienteDeFuncionario().PostAsJsonAsync(
            "Autenticacao/token-paciente", new AutenticacaoDtos.TokenPacienteRequestDTO(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
    }

    // ---------- Apoio ----------

    private async Task CriarRecepcaoAsync()
    {
        using var escopo = NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = escopo.ServiceProvider.GetRequiredService<IPasswordHasher<Usuario>>();

        var usuario = new Usuario("recepcao", "Recepção");
        usuario.DefinirSenhaHash(hasher.HashPassword(usuario, Senha));
        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync(Ct);
    }
}