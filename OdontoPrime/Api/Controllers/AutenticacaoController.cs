using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using OdontoPrime.Api.Dtos.Autenticacao;
using OdontoPrime.Autenticacao;
using Microsoft.AspNetCore.Authorization;
using OdontoPrime.Autenticacao;

namespace OdontoPrime.Api.Controllers;

[ApiController]
[Route("[controller]")]
public class AutenticacaoController (AutenticacaoService servico) : ControllerBase
{
    // POST /Autenticacao/login — a única rota aberta da API.
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(AutenticacaoDtos.LoginRequestDTO dto)
    {
        var token = await servico.EntrarAsync(dto.Login, dto.Senha);

        // Mesma resposta pra login inexistente e senha errada.
        return token is null
            ? Unauthorized("Login ou senha inválidos.")
            : Ok(new AutenticacaoDtos.TokenResponseDTO(token.Token, token.ExpiraEm));
    }

    // POST /Autenticacao/token-paciente — só quem já é confiável emite token de paciente.
    [HttpPost("token-paciente")]
    [Authorize(Roles = Perfis.Funcionario)]
    public async Task<IActionResult> TokenDePaciente(AutenticacaoDtos.TokenPacienteRequestDTO dto)
    {
        var resultado = await servico.TokenParaPacienteAsync(dto.PacienteId);

        return resultado.Sucesso
            ? Ok(new AutenticacaoDtos.TokenResponseDTO(resultado.Valor!.Token, resultado.Valor.ExpiraEm))
            : NotFound(resultado.Erro);
    }
}