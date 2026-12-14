namespace OdontoPrime.Application;

public class OpcoesDaClinica
{
    public const string Secao = "Clinica";

    public string FusoHorario { get; set; } = "America/Bahia";
    
    public int AntecedenciaMinimaEmHoras { get; set; } = 2;
    public int DiasMaximosDaBusca { get; set; } = 31;
}