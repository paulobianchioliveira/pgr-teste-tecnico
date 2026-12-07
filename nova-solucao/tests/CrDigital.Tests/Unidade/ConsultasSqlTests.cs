using CrDigital.Api.Aplicacao;
using CrDigital.Api.Dados;
using CrDigital.Api.Dominio;

namespace CrDigital.Tests.Unidade;

/// <summary>Montagem do SQL sem banco: parâmetros (nunca valores no texto) e número de instruções por ida ao banco.</summary>
public class ConsultasSqlTests
{
    private static readonly Paginacao Pagina = new(12, null);

    [Fact]
    public void Filtros_viram_parametros_e_nao_texto()
    {
        var comando = ConsultasSql.ListarReunioes(new FiltroReunioes(7, "N3", null, new Paginacao(20, 500)));

        Assert.Equal(7, comando.Parametros["plantaId"]);
        Assert.Equal("N3", comando.Parametros["nivel"]);
        Assert.Equal(500L, comando.Parametros["aposId"]);
        Assert.Equal(20, comando.Parametros["limite"]);
        Assert.Contains("r.planta_id = @plantaId", comando.Texto);
        Assert.Contains("r.id > @aposId", comando.Texto);
        Assert.DoesNotContain("'N3'", comando.Texto);
    }

    [Fact]
    public void Sem_filtros_nao_ha_where()
    {
        var comando = ConsultasSql.ListarReunioes(new FiltroReunioes(null, null, null, Pagina));
        Assert.DoesNotContain("WHERE r.", comando.Texto);
        Assert.Equal(["limite"], comando.Parametros.Keys);
    }

    [Fact]
    public void Turno_da_noite_usa_ou_entre_as_faixas()
    {
        var noite = ConsultasSql.ListarReunioes(new FiltroReunioes(null, null, Turno.Noite, Pagina)).Texto;
        var manha = ConsultasSql.ListarReunioes(new FiltroReunioes(null, null, Turno.Manha, Pagina)).Texto;
        Assert.Contains(">= 22 OR EXTRACT(HOUR FROM r.inicio) < 6", noite);
        Assert.Contains(">= 6 AND EXTRACT(HOUR FROM r.inicio) < 14", manha);
    }

    [Fact]
    public void Status_do_piap_eh_parametro()
    {
        var comando = ConsultasSql.ListarPiaps(new FiltroPiaps("ABERTO", true, Pagina));
        Assert.Equal("ABERTO", comando.Parametros["status"]);
        Assert.Equal(true, comando.Parametros["top3"]);
        Assert.DoesNotContain("'ABERTO'", comando.Texto);
    }

    [Fact]
    public void Filhos_dos_piaps_em_lote()
    {
        var comando = ConsultasSql.CarregarFilhosDosPiaps([1, 2, 3]);
        Assert.Equal(new long[] { 1, 2, 3 }, comando.Parametros["ids"]);
        Assert.Equal(ConsultasSql.ComentariosPorPiap, comando.Parametros["comentariosPorPiap"]);
        Assert.Equal(2, comando.Instrucoes);
    }

    [Fact]
    public void Numero_de_instrucoes_por_rota()
    {
        Assert.Equal(1, ConsultasSql.ListarReunioes(new FiltroReunioes(null, null, null, Pagina)).Instrucoes);
        Assert.Equal(1, ConsultasSql.ListarPiaps(new FiltroPiaps(null, null, Pagina)).Instrucoes);
        Assert.Equal(1, ConsultasSql.ListarEscalonamentos(new FiltroEscalonamentos(null, null, Pagina)).Instrucoes);
        Assert.Equal(3, ConsultasSql.CarregarDashboard(1, 10).Instrucoes);
        Assert.Equal(9, ConsultasSql.CarregarResumoReuniao(1).Instrucoes);
    }

    [Fact]
    public void Instrucoes_declaradas_batem_com_o_texto()
    {
        static int Contar(string sql) => sql.Split(';').Count(parte => !string.IsNullOrWhiteSpace(parte));

        Assert.Equal(3, Contar(ConsultasSql.CarregarDashboard(1, 10).Texto));
        Assert.Equal(9, Contar(ConsultasSql.CarregarResumoReuniao(1).Texto));
        Assert.Equal(2, Contar(ConsultasSql.CarregarFilhosDosPiaps([1]).Texto));
    }
}
