using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.IdentityModel.JsonWebTokens;
using static OdontoPrime.Api.Dtos.Autenticacao.AutenticacaoDtos;   // os DTOs estão aninhados nessa classe
using OdontoPrime.Autenticacao;

namespace OdontoPrime.Pages;

// Tela de login da recepção. Troca login e senha por um token na própria API
// e guarda esse token dentro do cookie das telas. Também atende o "Sair".
public class LoginModel(IHttpClientFactory httpClientFactory) : PageModel
{
    [BindProperty]
    public LoginInput Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public string? Erro { get; private set; }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
            return Page();

        var api = httpClientFactory.CreateClient("Api");
        var resposta = await api.PostAsJsonAsync("Autenticacao/login", new LoginRequestDTO(Input.Login, Input.Senha));

        if (!resposta.IsSuccessStatusCode)
        {
            Erro = "Login ou senha inválidos.";
            return Page();
        }

        var token = (await resposta.Content.ReadFromJsonAsync<TokenResponseDTO>())!;

        // Nome e perfil vêm do próprio token, que a API acabou de assinar.
        var jwt = new JsonWebToken(token.Token);
        var identidade = new ClaimsIdentity(
            [
                new Claim(TiposDeClaim.Nome, jwt.GetClaim(TiposDeClaim.Nome).Value),
                new Claim(TiposDeClaim.Perfil, jwt.GetClaim(TiposDeClaim.Perfil).Value)
            ],
            Esquemas.Telas, TiposDeClaim.Nome, TiposDeClaim.Perfil);

        // O cookie vence junto com o token: não existe sessão de tela com token vencido por dentro.
        var propriedades = new AuthenticationProperties { ExpiresUtc = token.ExpiraEm, IsPersistent = false };
        propriedades.StoreTokens([new AuthenticationToken { Name = Esquemas.NomeDoTokenNoCookie, Value = token.Token }]);

        await HttpContext.SignInAsync(Esquemas.Telas, new ClaimsPrincipal(identidade), propriedades);

        // Só volta pra endereços do próprio site: evita usar o login pra redirecionar pra fora.
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
    }

    public async Task<IActionResult> OnPostSairAsync()
    {
        await HttpContext.SignOutAsync(Esquemas.Telas);
        return RedirectToPage("/Login");
    }
}

public class LoginInput
{
    [Required(ErrorMessage = "Informe o login.")]
    public string Login { get; set; } = "";

    [Required(ErrorMessage = "Informe a senha.")]
    [DataType(DataType.Password)]
    public string Senha { get; set; } = "";
}
