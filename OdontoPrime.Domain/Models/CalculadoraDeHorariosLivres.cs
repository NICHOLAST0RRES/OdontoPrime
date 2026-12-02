namespace OdontoPrime.Domain.Models;

public static class CalculadoraDeHorariosLivres
{
    public static IReadOnlyList<Intervalo> TrechosLivres(
        IReadOnlyList<Intervalo> jornadaDoDia,
        IReadOnlyList<Intervalo> ocupados)
    {
        var livres = jornadaDoDia.ToList();

        foreach (var ocupado in ocupados)
        {
            // Recorta o ocupado de cada trecho. Um trecho pode virar zero, um ou dois pedaços.
            livres = livres.SelectMany(trecho => trecho.Subtrair(ocupado)).ToList();
        }

        return livres.OrderBy(trecho => trecho.Inicio).ToList();
    }
    
    // Os horários andam de 15 em 15 minutos, como a duração dos atendimentos.
    public static readonly TimeSpan Passo = TimeSpan.FromMinutes(15);

// diz se um consulta cabe no horario disponivel 
    public static IReadOnlyList<DateTime> HorariosDeInicio(IReadOnlyList<Intervalo> trechosLivres, TimeSpan duracao)
    {
        var horarios = new List<DateTime>();

        foreach (var trecho in trechosLivres)
        {
            // Começa no primeiro horário da grade dentro do trecho
            // e anda de 15 em 15 enquanto a consulta inteira couber.
            for (var inicio = ArredondarParaCima(trecho.Inicio); inicio + duracao <= trecho.Fim; inicio += Passo)
            {
                horarios.Add(inicio);
            }
        }

        return horarios;
    }

// 10:07 vira 10:15. 10:15 continua 10:15.
    private static DateTime ArredondarParaCima(DateTime instante)
    {
        var resto = instante.Ticks % Passo.Ticks;
        return resto == 0 ? instante : instante.AddTicks(Passo.Ticks - resto);
    }
    
    //calcula os horarios disponiveis, excluindo 2h depois da hora atual pra evitar problemas
    public static IReadOnlyList<DateTime> Calcular(
        IReadOnlyList<Intervalo> jornadaDoDia,
        IReadOnlyList<Intervalo> ocupados,
        TimeSpan duracao,
        DateTime aPartirDe)
    {
        var livres = TrechosLivres(jornadaDoDia, ocupados);

        return HorariosDeInicio(livres, duracao)
            .Where(inicio => inicio >= aPartirDe)
            .ToList();
    }
}