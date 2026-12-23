namespace OdontoPrime.Domain.Models;

/// <summary>
/// Coloca telefones no formato 55 + DDD + número, só dígitos. É a mesma regra do Telefones.java do Gestão:
/// os dois sistemas precisam chegar ao mesmo texto pra se acharem.
/// </summary>
public static class Telefones
{
    /// <summary>
    /// Telefone como a recepção digitou: pode ter máscara, vir sem o 55 e ter zero antes do DDD.
    /// Com "+" na frente, é tratado como internacional e precisa ser do Brasil. Devolve null se não for do Brasil.
    /// </summary>
    public static string? Normalizar(string? bruto)
    {
        if (string.IsNullOrWhiteSpace(bruto))
            return null;

        var limpo = bruto.Trim();
        var digitos = new string(limpo.Where(char.IsAsciiDigit).ToArray());

        if (!limpo.StartsWith('+'))
        {
            digitos = digitos.TrimStart('0');
            if (digitos.Length is 10 or 11)
                digitos = "55" + digitos;
        }

        var doBrasil = digitos.StartsWith("55", StringComparison.Ordinal) && digitos.Length is 12 or 13;
        return doBrasil ? digitos : null;
    }
}
