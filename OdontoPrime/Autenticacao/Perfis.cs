namespace OdontoPrime.Autenticacao;

public class Perfis
{
    public const string Funcionario = "funcionario";
    public const string Paciente = "paciente";
    public const string Servico = "servico";
}

public static class TiposDeClaim
{
    public const string Perfil = "perfil";
    public const string Nome = "name";
    public const string PacienteId = "paciente_id";
}