using System.Security.Claims;
using ModelContextProtocol;

namespace OdontoPrime.Autenticacao;

// Quem está chamando, lido do token da requisição atual.
// As ferramentas perguntam aqui "quem é" e "de qual paciente pode tratar": nunca a um parâmetro que o modelo preenche.
public class UsuarioDaRequisicao(IHttpContextAccessor acessor)
{
    private ClaimsPrincipal Usuario =>
        acessor.HttpContext?.User ?? throw new InvalidOperationException("Fora de uma requisição HTTP: não dá pra saber quem está chamando.");

    public bool EhFuncionario => Usuario.IsInRole(Perfis.Funcionario);

    // Preenchido só quando quem chama é um paciente.
    public Guid? PacienteId =>
        Usuario.IsInRole(Perfis.Paciente) && Guid.TryParse(Usuario.FindFirstValue(TiposDeClaim.PacienteId), out var id)
            ? id
            : null;

    // Paciente: sempre ele mesmo, e um Id diferente é recusado. Funcionário: precisa informar.
    public Guid PacienteAlvo(Guid? informado)
    {
        if (PacienteId is { } proprio)
        {
            if (informado is not null && informado != proprio)
                throw new McpException("Você só pode consultar e alterar as suas próprias consultas.");

            return proprio;
        }

        if (EhFuncionario)
            return informado ?? throw new McpException("Informe o pacienteId. Use buscar_pacientes pra encontrar o paciente.");

        throw new McpException("Acesso negado.");
    }

    public void ExigirFuncionario()
    {
        if (!EhFuncionario)
            throw new McpException("Essa ferramenta é só pra funcionários da clínica.");
    }
}
