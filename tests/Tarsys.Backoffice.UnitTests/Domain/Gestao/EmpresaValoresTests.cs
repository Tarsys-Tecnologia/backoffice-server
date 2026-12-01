using AwesomeAssertions;
using Tarsys.Backoffice.Domain.Abstractions;
using Tarsys.Backoffice.Domain.Gestao.Empresas;

namespace Tarsys.Backoffice.UnitTests.Domain.Gestao;

/// <summary>Spec 002: código, documento (CPF e CNPJ numérico/alfanumérico) e fuso (data-model.md, research R5/R6).</summary>
public sealed class EmpresaValoresTests
{
    [Theory]
    [InlineData("exemplo", "EXEMPLO")]
    [InlineData("Loja123", "LOJA123")]
    [InlineData("ABC", "ABC")]
    public void CodigoEmpresa_Valido_NormalizaParaMaiusculas(string entrada, string esperado) =>
        CodigoEmpresa.Criar(entrada).Value.Valor.Should().Be(esperado);

    [Theory]
    [InlineData("ab")]
    [InlineData("codigo-com-hifen")]
    [InlineData("acentuação")]
    [InlineData("com espaco")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTU")]
    [InlineData("")]
    public void CodigoEmpresa_Invalido_Validacao(string entrada) =>
        CodigoEmpresa.Criar(entrada).Error!.Code.Should().Be(Error.Codigos.Validacao);

    [Theory]
    [InlineData("52998224725")]      // CPF
    [InlineData("11222333000181")]   // CNPJ numérico
    [InlineData("12ABC34501DE35")]   // CNPJ alfanumérico (exemplo da Receita)
    public void Documento_Valido_Aceita(string documento) =>
        Documento.Validar(documento).Should().BeNull();

    [Theory]
    [InlineData("52998224724")]      // CPF com DV errado
    [InlineData("11111111111")]      // CPF com dígitos repetidos
    [InlineData("11222333000182")]   // CNPJ com DV errado
    [InlineData("12ABC34501DE36")]   // CNPJ alfanumérico com DV errado
    [InlineData("12abc34501de35")]   // CNPJ alfanumérico em minúsculas
    [InlineData("529.982.247-25")]   // com pontuação
    [InlineData("123")]
    public void Documento_Invalido_Validacao(string documento) =>
        Documento.Validar(documento)!.Code.Should().Be(Error.Codigos.Validacao);

    [Theory]
    [InlineData("America/Araguaina")]
    [InlineData("America/Sao_Paulo")]
    [InlineData("UTC")]
    public void FusoHorario_Iana_Aceita(string fuso) =>
        FusoHorario.Validar(fuso).Should().BeNull();

    [Theory]
    [InlineData("E. South America Standard Time")]
    [InlineData("America/Nao_Existe")]
    [InlineData("")]
    public void FusoHorario_InvalidoOuWindows_Validacao(string fuso) =>
        FusoHorario.Validar(fuso)!.Code.Should().Be(Error.Codigos.Validacao);
}
