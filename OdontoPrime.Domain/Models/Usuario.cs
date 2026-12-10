namespace OdontoPrime.Domain.Models;

public class Usuario
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public string Login { get; private set; } = null!;
    public string Nome { get; private set; } = null!;
    public string SenhaHash { get; private set; } = null!;

    private Usuario() { }   // EF

    public Usuario(string login, string nome)
    {
        if (string.IsNullOrWhiteSpace(login)) throw new ArgumentException("Login é obrigatório.", nameof(login));
        if (string.IsNullOrWhiteSpace(nome)) throw new ArgumentException("Nome é obrigatório.", nameof(nome));

        Login = login.Trim().ToLowerInvariant();
        Nome = nome.Trim();
    }

    // Quem calcula o hash é a camada web (PasswordHasher); o domínio só guarda o resultado.
    public void DefinirSenhaHash(string senhaHash)
    {
        if (string.IsNullOrWhiteSpace(senhaHash)) throw new ArgumentException("Hash da senha é obrigatório.", nameof(senhaHash));
        SenhaHash = senhaHash;
    }
}