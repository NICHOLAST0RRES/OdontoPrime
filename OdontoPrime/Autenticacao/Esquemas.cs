namespace OdontoPrime.Autenticacao;

// Nomes usados pela autenticação das telas. A API continua no JWT (esquema padrão);
// as telas usam um cookie próprio, que guarda o JWT da recepção logada.
public static class Esquemas
{
    public const string Telas = "Telas";
    public const string PoliticaDaRecepcao = "Recepcao";
    public const string NomeDoTokenNoCookie = "access_token";
    
    // Quem pode usar o servidor MCP: qualquer usuário da clínica com token JWT.
    public const string PoliticaDoMcp = "UsuarioDaClinica";

    // O Gestão se identifica por uma chave própria, que só abre a rota do token por telefone.
    public const string ChaveDoGestao = "ChaveDoGestao";
    public const string PoliticaDoGestao = "Gestao";
}
