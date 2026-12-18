namespace OdontoPrime.Application;
public static class RoutingKeys
{
        // Publicados pelo Atendimento, pela outbox.
        public const string ConsultaAgendada = "consulta.agendada";
        public const string ConsultaCancelada = "consulta.cancelada";
        public const string ConsultaReagendada = "consulta.reagendada";

        // Publicados pelo Gestão, quando o paciente responde ao lembrete. O Atendimento consome.
        public const string PresencaConfirmada = "presenca.confirmada";
        public const string RemarcacaoSolicitada = "remarcacao.solicitada";
        public const string CancelamentoSolicitado = "cancelamento.solicitado";
}
