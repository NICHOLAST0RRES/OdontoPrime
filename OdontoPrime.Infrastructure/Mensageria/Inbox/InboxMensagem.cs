namespace OdontoPrime.Infra.Mensageria.Inbox;

// Um evento recebido do Gestão que já foi processado. A chave é o EventoId do próprio evento:
// quando o mesmo evento chega de novo (reenvio do Gestão, redelivery do RabbitMQ), a chave já
// existe e ele é descartado. Gravado na mesma transação da mudança que o evento causou.
public class InboxMensagem
{
    public Guid EventoId { get; private set; }
    public string Tipo { get; private set; } = null!;
    public ResultadoDaResposta Resultado { get; private set; }
    public DateTime ProcessadaEm { get; private set; }

    private InboxMensagem() { } // EF

    public InboxMensagem(Guid eventoId, string tipo, ResultadoDaResposta resultado, DateTime agoraUtc)
    {
        EventoId = eventoId;
        Tipo = tipo;
        Resultado = resultado;
        ProcessadaEm = agoraUtc;
    }

    public void MarcarComo(ResultadoDaResposta resultado) => Resultado = resultado;
}

// O que aconteceu com uma resposta recebida. Repetida nunca é gravada: é a que bate na chave.
public enum ResultadoDaResposta
{
    Aplicada,
    Ignorada,
    Repetida
}
