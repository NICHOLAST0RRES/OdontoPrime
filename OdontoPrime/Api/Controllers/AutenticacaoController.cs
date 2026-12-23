using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using OdontoPrime.Api.Dtos.Autenticacao;
using OdontoPrime.Application;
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

    // POST /Autenticacao/token-paciente-por-telefone — só o Gestão, com a chave dele.
    [HttpPost("token-paciente-por-telefone")]
    [Authorize(Policy = Esquemas.PoliticaDoGestao)]
    public async Task<IActionResult> TokenDePacientePorTelefone(AutenticacaoDtos.TokenPorTelefoneRequestDTO dto)
    {
        var resultado = await servico.TokenParaPacientePorTelefoneAsync(dto.Telefone, User.Identity!.Name!);

        if (resultado.Sucesso)
            return Ok(new AutenticacaoDtos.TokenResponseDTO(resultado.Valor!.Token, resultado.Valor.ExpiraEm));

        return resultado.TipoErro switch
        {
            TipoError.NaoEncontrado => NotFound(resultado.Erro),
            TipoError.Conflito => Conflict(resultado.Erro),
            _ => BadRequest(resultado.Erro)
        };
    }
}