using CrDigital.Api.Aplicacao;
using CrDigital.Api.Dominio;

namespace CrDigital.Tests.Unidade;

public class ValidadorParametrosTests
{
    [Fact]
    public void Reunioes_sem_filtros_usa_padroes_do_legado()
    {
        var erro = ValidadorParametros.LerFiltroReunioes(null, null, null, null, null, out var filtro);
        Assert.Null(erro);
        Assert.Equal(new FiltroReunioes(null, null, null, new Paginacao(12, null)), filtro);
    }

    [Fact]
    public void Reunioes_com_todos_os_filtros()
    {
        var erro = ValidadorParametros.LerFiltroReunioes(" 3 ", "n2", "c", "50", "120", out var filtro);
        Assert.Null(erro);
        Assert.Equal(new FiltroReunioes(3, "N2", Turno.Noite, new Paginacao(50, 120)), filtro);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("1;DROP TABLE reuniao")]
    [InlineData("99999999999")]
    public void PlantaId_invalido(string plantaId)
    {
        var erro = ValidadorParametros.LerFiltroReunioes(plantaId, null, null, null, null, out _);
        Assert.NotNull(erro);
        Assert.Equal("plantaId inválido", erro.Corpo["erro"]);
        Assert.Equal(plantaId, erro.Corpo["valor_recebido"]);
    }

    [Fact]
    public void Nivel_invalido_lista_os_aceitos()
    {
        var erro = ValidadorParametros.LerFiltroReunioes(null, "N9", null, null, null, out _);
        Assert.NotNull(erro);
        Assert.Equal("nivel inválido", erro.Corpo["erro"]);
        Assert.Equal(NivelHierarquico.Aceitos, erro.Corpo["valores_aceitos"]);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("dez")]
    public void Limite_fora_da_faixa(string limite)
    {
        var erro = ValidadorParametros.LerPaginacao(limite, null, 12, out _);
        Assert.NotNull(erro);
        Assert.Equal("limite inválido", erro.Corpo["erro"]);
    }

    [Fact]
    public void AposId_invalido()
    {
        var erro = ValidadorParametros.LerPaginacao(null, "x", 12, out _);
        Assert.Equal("aposId inválido", erro?.Corpo["erro"]);
    }

    [Theory]
    [InlineData("aberto", "ABERTO")]
    [InlineData(" em_analise ", "EM_ANALISE")]
    public void Status_de_piap_normalizado(string status, string esperado)
    {
        Assert.Null(ValidadorParametros.LerFiltroPiaps(status, null, null, null, out var filtro));
        Assert.Equal(esperado, filtro.Status);
    }

    [Theory]
    [InlineData("ABERTO'--")]
    [InlineData("EM ANALISE")]
    public void Status_de_piap_invalido(string status) =>
        Assert.Equal("Filtro de status inválido", ValidadorParametros.LerFiltroPiaps(status, null, null, null, out _)?.Corpo["erro"]);

    [Theory]
    [InlineData("true", true)]
    [InlineData("sim", true)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("nao", false)]
    [InlineData("0", false)]
    [InlineData("talvez", null)]
    [InlineData(null, null)]
    public void Top3(string? texto, bool? esperado)
    {
        Assert.Null(ValidadorParametros.LerFiltroPiaps(null, texto, null, null, out var filtro));
        Assert.Equal(esperado, filtro.Top3);
    }

    [Fact]
    public void Escalonamentos_validam_origem_e_destino()
    {
        Assert.Equal("nivelOrigem inválido",
            ValidadorParametros.LerFiltroEscalonamentos("N7", null, null, null, out _)?.Corpo["erro"]);
        Assert.Equal("nivelDestino inválido",
            ValidadorParametros.LerFiltroEscalonamentos(null, "X", null, null, out _)?.Corpo["erro"]);

        Assert.Null(ValidadorParametros.LerFiltroEscalonamentos("n1", "n2", null, null, out var filtro));
        Assert.Equal(new FiltroEscalonamentos("N1", "N2", new Paginacao(15, null)), filtro);
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData("1", 1)]
    [InlineData("30", 30)]
    [InlineData("31", 10)]
    [InlineData("0", 10)]
    [InlineData("x", 10)]
    public void Dias_do_dashboard(string? dias, int esperado) =>
        Assert.Equal(esperado, ValidadorParametros.LerDiasDashboard(dias));

    [Theory]
    [InlineData("42", true, 42)]
    [InlineData(" 7 ", true, 7)]
    [InlineData("4.2", false, 0)]
    [InlineData("", false, 0)]
    [InlineData("2147483648", false, 0)]
    public void Id_inteiro(string texto, bool valido, int esperado)
    {
        Assert.Equal(valido, ValidadorParametros.TentarLerIdInt(texto, out var id));
        Assert.Equal(esperado, id);
    }
}
