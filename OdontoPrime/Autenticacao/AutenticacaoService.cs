using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OdontoPrime.Application;
using OdontoPrime.Domain.Models;

namespace OdontoPrime.Autenticacao;

public class AutenticacaoService(IClinicaDbContext db, IPasswordHasher<Usuario> hasher, EmissorDeToken emissor,
    ILogger<AutenticacaoService> logger)
{
    // Devolve null tanto pra login inexistente quanto pra senha errada: quem chama não consegue distinguir.
    public async Task<TokenEmitido?> EntrarAsync(string login, string senha)
    {
        var loginNormalizado = login.Trim().ToLowerInvariant();
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Login == loginNormalizado);
        if (usuario is null)
            return null;

        var verificacao = hasher.VerifyHashedPassword(usuario, usuario.SenhaHash, senha);
        if (verificacao == PasswordVerificationResult.Failed)
            return null;

        // O algoritmo de hash ficou mais forte desde que a senha foi gravada: regrava com o atual.
        if (verificacao == PasswordVerificationResult.SuccessRehashNeeded)
        {
            usuario.DefinirSenhaHash(hasher.HashPassword(usuario, senha));
            await db.SaveChangesAsync();
        }

        return emissor.ParaFuncionario(usuario.Id, usuario.Nome);
    }

    public async Task<Result<TokenEmitido>> TokenParaPacienteAsync(Guid pacienteId)
    {
        var existe = await db.Pacientes.AnyAsync(p => p.Id == pacienteId);

        return existe
            ? Result<TokenEmitido>.Ok(emissor.ParaPaciente(pacienteId))
            : Result<TokenEmitido>.Falha("Paciente não encontrado.", TipoError.NaoEncontrado);
    }

    // O Gestão só conhece o telefone. Só emite quando ele identifica um único paciente.
    public async Task<Result<TokenEmitido>> TokenParaPacientePorTelefoneAsync(string telefone, string solicitante)
    {
        var normalizado = Telefones.Normalizar(telefone);
        if (normalizado is null)
            return Result<TokenEmitido>.Falha("Telefone inválido.", TipoError.Invalido);

        // Take(2): basta saber se há nenhum, um ou mais de um. Paciente desativado já fica de fora pelo filtro global.
        var ids = await db.Pacientes
            .Where(p => p.TelefoneNormalizado == normalizado)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .Take(2)
            .ToListAsync();

        if (ids.Count == 0)
            return Result<TokenEmitido>.Falha("Nenhum paciente com esse telefone.", TipoError.NaoEncontrado);
        if (ids.Count > 1)
            return Result<TokenEmitido>.Falha("Telefone de mais de um paciente.", TipoError.Conflito);

        // Nunca o telefone nem o token no log: só pra qual paciente foi e quem pediu.
        logger.LogInformation("Token do paciente {PacienteId} emitido para {Solicitante}", ids[0], solicitante);
        return Result<TokenEmitido>.Ok(emissor.ParaPaciente(ids[0]));
    }

    // Banco sem nenhum usuário + senha configurada: cria a "recepcao".
    // A senha é conferida primeiro: sem ela, nem consulta o banco (nos testes, a tabela ainda nem existe nesse momento).
    public async Task<bool> GarantirUsuarioInicialAsync(string? senha)
    {
        if (string.IsNullOrWhiteSpace(senha) || await db.Usuarios.AnyAsync())
            return false;

        var usuario = new Usuario("recepcao", "Recepção");
        usuario.DefinirSenhaHash(hasher.HashPassword(usuario, senha));
        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync();
        return true;
    }
}