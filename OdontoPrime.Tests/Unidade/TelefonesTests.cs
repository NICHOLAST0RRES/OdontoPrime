using OdontoPrime.Domain.Models;

namespace OdontoPrime.Tests;

// Os mesmos casos do TelefonesTest.java do Gestão. Se um lado mudar a regra sozinho, os dois sistemas deixam de se achar.
public class TelefonesTests
{
    [Theory]
    [InlineData("(71) 99999-8888", "5571999998888")]
    [InlineData("71 3333-4444", "557133334444")]
    [InlineData("071 99999-8888", "5571999998888")]
    [InlineData("+55 (71) 99999-8888", "5571999998888")]
    [InlineData("(55) 99999-8888", "5555999998888")]   // DDD 55, do interior do RS
    [InlineData("5571999998888", "5571999998888")]     // como o Gestão manda
    public void Telefone_do_Brasil_vira_55_ddd_e_numero(string bruto, string esperado)
    {
        Assert.Equal(esperado, Telefones.Normalizar(bruto));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("99999-8888")]         // sem DDD
    [InlineData("+1 415 555 0100")]    // sem a regra do "+", viraria 55 + 14155550100
    public void Telefone_que_nao_da_pra_usar_vira_null(string? bruto)
    {
        Assert.Null(Telefones.Normalizar(bruto));
    }

    [Fact]
    public void Paciente_guarda_o_telefone_digitado_e_o_normalizado()
    {
        var paciente = new Paciente("Maria", "52998224725", "(71) 99999-8888", "maria@teste.com", convenioId: 1);

        Assert.Equal("(71) 99999-8888", paciente.Telefone);
        Assert.Equal("5571999998888", paciente.TelefoneNormalizado);
    }

    [Fact]
    public void Trocar_o_telefone_atualiza_o_normalizado()
    {
        var paciente = new Paciente("Maria", "52998224725", "(71) 99999-8888", "maria@teste.com", convenioId: 1);

        paciente.Atualizar("Maria", "(71) 98888-7777", "maria@teste.com", convenioId: 1);

        Assert.Equal("5571988887777", paciente.TelefoneNormalizado);
    }
}
