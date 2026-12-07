using CrDigital.Api.Dominio;

namespace CrDigital.Tests.Unidade;

public class RegraSemaforoKpiTests
{
    // Limites do cadastro: Delay verde<=4, amarelo<=8 ; OEE verde>=85, amarelo>=75
    [Theory]
    [InlineData(3.9, "VERDE")]
    [InlineData(4.0, "VERDE")]
    [InlineData(4.01, "AMARELO")]
    [InlineData(8.0, "AMARELO")]
    [InlineData(8.01, "VERMELHO")]
    public void Delay_menor_eh_melhor(double valor, string esperado) =>
        Assert.Equal(esperado, RegraSemaforoKpi.Classificar("Delay", valor, 4, 8));

    [Theory]
    [InlineData(90, "VERDE")]
    [InlineData(85, "VERDE")]
    [InlineData(84.99, "AMARELO")]
    [InlineData(75, "AMARELO")]
    [InlineData(74.99, "VERMELHO")]
    public void Oee_maior_eh_melhor(double valor, string esperado) =>
        Assert.Equal(esperado, RegraSemaforoKpi.Classificar("OEE", valor, 85, 75));

    [Fact]
    public void Oee_na_faixa_de_alerta_eh_amarelo_no_resumo_e_no_dashboard()
    {
        // O resumo de reunião do legado devolvia VERDE para OEE 80 (regra invertida); a regra única devolve AMARELO.
        Assert.Equal(Semaforo.Amarelo, RegraSemaforoKpi.Classificar("OEE", 80, 85, 75));
    }

    [Theory]
    [InlineData("oee")]
    [InlineData(" OEE ")]
    public void Nome_do_oee_nao_depende_de_caixa_nem_espaco(string nome) =>
        Assert.True(RegraSemaforoKpi.MaiorEhMelhor(nome));

    [Fact]
    public void Valor_nao_numerico_eh_vermelho() =>
        Assert.Equal(Semaforo.Vermelho, RegraSemaforoKpi.Classificar("Waste", double.NaN, 2.5, 5));
}

public class ValorNumericoTests
{
    [Theory]
    [InlineData("4.49", 4.49)]
    [InlineData("4,49", 4.49)]
    [InlineData(" 7,5 ", 7.5)]
    [InlineData("1.234,5", 1234.5)]
    [InlineData("1,234.5", 1234.5)]
    [InlineData("-2", -2)]
    [InlineData("10", 10)]
    public void Le_ponto_ou_virgula_decimal(string texto, double esperado)
    {
        Assert.True(ValorNumerico.TentarLer(texto, out var valor));
        Assert.Equal(esperado, valor, 6);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("4,4,9x")]
    public void Texto_invalido_nao_eh_numero(string? texto)
    {
        Assert.False(ValorNumerico.TentarLer(texto, out var valor));
        Assert.Equal(0, valor);
    }

    [Fact]
    public void Virgula_decimal_nao_vira_separador_de_milhar()
    {
        // Bug do legado: NumberStyles.Any + cultura invariante lia "4,49" como 449.
        Assert.Equal(4.49, ValorNumerico.LerOuNulo("4,49"));
    }
}

public class RegraValorEfetivoTests
{
    [Fact]
    public void Override_numerico_substitui_o_realizado_e_preserva_o_original()
    {
        var (ov, efetivo) = RegraValorEfetivo.Calcular(7.05, "4.49");
        Assert.Equal(4.49, ov);
        Assert.Equal(4.49, efetivo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sem leitura")]
    public void Sem_override_valido_vale_o_realizado(string? overrideTexto)
    {
        var (ov, efetivo) = RegraValorEfetivo.Calcular(7.05, overrideTexto);
        Assert.Null(ov);
        Assert.Equal(7.05, efetivo);
    }
}

public class RegraMetaTests
{
    [Fact]
    public void Meta_do_periodo_prevalece_sobre_a_do_indicador()
    {
        var (meta, tipo) = RegraMeta.Resolver(true, "7,5", "MES", 8);
        Assert.Equal(7.5, meta);
        Assert.Equal("MES", tipo);
    }

    [Fact]
    public void Meta_do_periodo_ilegivel_cai_na_meta_do_indicador()
    {
        var (meta, tipo) = RegraMeta.Resolver(true, "n/d", null, 8);
        Assert.Equal(8, meta);
        Assert.Equal("DIA", tipo);
    }

    [Fact]
    public void Sem_meta_do_periodo_usa_a_do_indicador_e_tipo_dia()
    {
        var (meta, tipo) = RegraMeta.Resolver(false, null, "ANO", 85);
        Assert.Equal(85, meta);
        Assert.Equal("DIA", tipo);
    }

    [Fact]
    public void Sem_nenhuma_meta_vale_zero() =>
        Assert.Equal(0, RegraMeta.Resolver(false, null, null, null).Meta);
}

public class RegraTendenciaTests
{
    [Theory]
    [InlineData("""{"tendencia":"MELHORA"}""", "MELHORA")]
    [InlineData("""{"trend":"QUEDA"}""", "QUEDA")]
    [InlineData("""{"tendencia":"QUEDA","trend":"MELHORA"}""", "QUEDA")]
    [InlineData("""{"tendencia":""}""", "ESTAVEL")]
    [InlineData("""{"oee":80}""", "ESTAVEL")]
    [InlineData("""[1,2]""", "ESTAVEL")]
    [InlineData(null, "ESTAVEL")]
    [InlineData("", "ESTAVEL")]
    public void Le_tendencia_do_kpi_json(string? json, string esperado) =>
        Assert.Equal(esperado, RegraTendencia.Determinar(json, 80, 70));

    [Theory]
    [InlineData(81.0, 80.0, "MELHORA")]
    [InlineData(79.0, 80.0, "QUEDA")]
    [InlineData(80.5, 80.0, "ESTAVEL")]
    [InlineData(79.5, 80.0, "ESTAVEL")]
    public void Json_ilegivel_compara_oee_com_o_periodo_anterior(double oee, double anterior, string esperado)
    {
        Assert.Equal(esperado, RegraTendencia.Determinar("{quebrado", oee, anterior));
        // Valor que não é texto também conta como ilegível
        Assert.Equal(esperado, RegraTendencia.Determinar("""{"tendencia":5}""", oee, anterior));
    }

    [Fact]
    public void Json_ilegivel_sem_periodo_anterior_eh_estavel() =>
        Assert.Equal("ESTAVEL", RegraTendencia.Determinar("{quebrado", 90, null));
}

public class RegraPlanoAcaoTests
{
    [Theory]
    [InlineData(false, "NAO_INICIADO", true)]
    [InlineData(false, "EM_ANDAMENTO", true)]
    [InlineData(false, null, true)]
    [InlineData(false, "CONCLUIDO", false)]
    [InlineData(false, "cancelado", false)]
    [InlineData(true, "EM_ANDAMENTO", false)]
    public void Plano_em_aberto(bool concluido, string? status, bool esperado) =>
        Assert.Equal(esperado, RegraPlanoAcao.EstaAberto(concluido, status));
}

public class NivelETurnoTests
{
    [Theory]
    [InlineData("N1", "N1")]
    [InlineData(" n5 ", "N5")]
    public void Nivel_valido_eh_normalizado(string texto, string esperado)
    {
        Assert.True(NivelHierarquico.TentarNormalizar(texto, out var nivel));
        Assert.Equal(esperado, nivel);
    }

    [Theory]
    [InlineData("N0")]
    [InlineData("N6")]
    [InlineData("N12")]
    [InlineData("1")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("N1' OR 1=1 --")]
    public void Nivel_invalido_eh_recusado(string? texto) =>
        Assert.False(NivelHierarquico.TentarNormalizar(texto, out _));

    [Fact]
    public void Ordem_do_nivel()
    {
        Assert.Equal(3, NivelHierarquico.Ordem("n3"));
        Assert.Equal(0, NivelHierarquico.Ordem("X"));
    }

    [Theory]
    [InlineData("A", Turno.Manha)]
    [InlineData("manha", Turno.Manha)]
    [InlineData("B", Turno.Tarde)]
    [InlineData("tarde", Turno.Tarde)]
    [InlineData("C", Turno.Noite)]
    [InlineData("NOITE", Turno.Noite)]
    public void Turno_reconhecido(string texto, Turno esperado) => Assert.Equal(esperado, RegraTurno.Ler(texto));

    [Theory]
    [InlineData("D")]
    [InlineData("")]
    [InlineData(null)]
    public void Turno_desconhecido_eh_ignorado(string? texto) => Assert.Null(RegraTurno.Ler(texto));

    [Fact]
    public void Turno_da_noite_atravessa_a_meia_noite() => Assert.Equal((22, 6), RegraTurno.Faixa(Turno.Noite));
}
