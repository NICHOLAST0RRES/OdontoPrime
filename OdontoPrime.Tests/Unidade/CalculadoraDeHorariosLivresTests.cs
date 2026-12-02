using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

public class CalculadoraDeHorariosLivresTests
{
    // I("08:00", "12:00") = 08:00–12:00 num dia fixo.
    private static Intervalo I(string inicio, string fim)
    {
        var dia = new DateTime(2026, 10, 12, 0, 0, 0, DateTimeKind.Utc);
        return new Intervalo(dia + TimeSpan.Parse(inicio), dia + TimeSpan.Parse(fim));
    }
    

    // ---------- trechos livres ----------

    [Fact]
    public void Ocupado_no_meio_divide_o_trecho()
    {
        var livres = CalculadoraDeHorariosLivres.TrechosLivres([I("08:00", "12:00")], [I("10:00", "11:00")]);

        Assert.Equal([I("08:00", "10:00"), I("11:00", "12:00")], livres);
    }

    [Fact]
    public void Exemplo_do_plano_deixa_tres_trechos()
    {
        var livres = CalculadoraDeHorariosLivres.TrechosLivres(
            [I("08:00", "12:00")],
            [I("08:30", "09:00"), I("10:00", "11:00")]);   // consulta e bloqueio

        Assert.Equal([I("08:00", "08:30"), I("09:00", "10:00"), I("11:00", "12:00")], livres);
    }

    [Fact]
    public void Ocupado_fora_da_jornada_nao_muda_nada()
    {
        var livres = CalculadoraDeHorariosLivres.TrechosLivres([I("08:00", "12:00")], [I("13:00", "14:00")]);

        Assert.Equal([I("08:00", "12:00")], livres);
    }

    [Fact]
    public void Dia_todo_ocupado_nao_sobra_nada()
    {
        var livres = CalculadoraDeHorariosLivres.TrechosLivres([I("08:00", "12:00")], [I("07:00", "13:00")]);

        Assert.Empty(livres);
    }

    [Fact]
    public void Manha_e_tarde_sao_tratadas_separadas()
    {
        var livres = CalculadoraDeHorariosLivres.TrechosLivres(
            [I("14:00", "18:00"), I("08:00", "12:00")],   // de propósito fora de ordem
            [I("15:00", "16:00")]);

        Assert.Equal([I("08:00", "12:00"), I("14:00", "15:00"), I("16:00", "18:00")], livres);
    }
    
    
    
    // ----------  horários de início ----------

    private static DateTime H(string horario) => new DateTime(2026, 10, 12, 0, 0, 0, DateTimeKind.Utc) + TimeSpan.Parse(horario);

    private static readonly TimeSpan MeiaHora = TimeSpan.FromMinutes(30);

    [Fact]
    public void Exemplo_do_plano_gera_os_horarios_da_manha()
    {
        var livres = CalculadoraDeHorariosLivres.TrechosLivres(
            [I("08:00", "12:00")],
            [I("08:30", "09:00"), I("10:00", "11:00")]);

        var horarios = CalculadoraDeHorariosLivres.HorariosDeInicio(livres, MeiaHora);

        Assert.Equal(
            [H("08:00"), H("09:00"), H("09:15"), H("09:30"), H("11:00"), H("11:15"), H("11:30")],
            horarios);
    }

    [Fact]
    public void Consulta_que_termina_no_fim_do_trecho_entra()
    {
        var horarios = CalculadoraDeHorariosLivres.HorariosDeInicio([I("11:00", "12:00")], TimeSpan.FromHours(1));

        Assert.Equal([H("11:00")], horarios);
    }

    [Fact]
    public void Trecho_menor_que_a_duracao_nao_gera_horario()
    {
        var horarios = CalculadoraDeHorariosLivres.HorariosDeInicio([I("08:00", "08:30")], TimeSpan.FromMinutes(45));

        Assert.Empty(horarios);
    }

    [Fact]
    public void Inicio_quebrado_arredonda_para_a_grade()
    {
        var horarios = CalculadoraDeHorariosLivres.HorariosDeInicio([I("10:07", "11:00")], MeiaHora);

        Assert.Equal([H("10:15"), H("10:30")], horarios);   // 10:45 terminaria 11:15
    }
    
    
  //   cálculo completo, com antecedência
  
  
  private static IReadOnlyList<DateTime> CalcularExemplo(string aPartirDe)
      => CalculadoraDeHorariosLivres.Calcular(
          [I("08:00", "12:00")],
          [I("08:30", "09:00"), I("10:00", "11:00")],
          MeiaHora,
          H(aPartirDe));
   

    [Fact]
    public void So_oferece_horarios_a_partir_da_antecedencia()
    {
        Assert.Equal([H("09:15"), H("09:30"), H("11:00"), H("11:15"), H("11:30")], CalcularExemplo("09:10"));
    }

    [Fact]
    public void Horario_igual_a_antecedencia_entra()
    {
        Assert.Equal(H("09:15"), CalcularExemplo("09:15")[0]);
    }

    [Fact]
    public void Depois_do_fim_da_jornada_nao_sobra_nada()
    {
        Assert.Empty(CalcularExemplo("12:00"));
    }
}
