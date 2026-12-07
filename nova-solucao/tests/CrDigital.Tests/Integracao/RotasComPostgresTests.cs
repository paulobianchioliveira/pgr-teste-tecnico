using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CrDigital.Api.Aplicacao;
using Npgsql;

namespace CrDigital.Tests.Integracao;

/// <summary>As 6 rotas contra um PostgreSQL de verdade, com a massa de Integracao/Sql/massa.sql.</summary>
[Collection(ColecaoBancoPostgres.Nome)]
[Trait("Categoria", "Integracao")]
public class RotasComPostgresTests(BancoPostgresFixture banco)
{
    private async Task<(HttpStatusCode Status, JsonElement Corpo)> Get(string url)
    {
        Skip.If(banco.ConnectionString is null, banco.MotivoIndisponivel);
        await using var api = banco.CriarApi();
        using var cliente = api.CreateClient();
        var resposta = await cliente.GetAsync(url);
        return (resposta.StatusCode, await resposta.Content.ReadFromJsonAsync<JsonElement>());
    }

    private static long[] Ids(JsonElement lista) => lista.EnumerateArray().Select(i => i.GetProperty("id").GetInt64()).ToArray();

    [SkippableFact]
    public async Task Health_com_banco()
    {
        var (status, corpo) = await Get("/health");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("postgres", corpo.GetProperty("banco").GetString());
    }

    [SkippableFact]
    public async Task Reunioes_com_contagens_em_uma_consulta()
    {
        var (status, corpo) = await Get("/api/reunioes");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(1, corpo.GetProperty("consultas_sql").GetInt32());
        var itens = corpo.GetProperty("itens");
        Assert.Equal([1L, 2, 3, 4], Ids(itens));

        var r1 = itens[0];
        Assert.Equal("Unidade Industrial Alfa (PL-01)", r1.GetProperty("planta_nome").GetString());
        Assert.Equal(3, r1.GetProperty("total_participantes").GetInt32());
        Assert.Equal(2, r1.GetProperty("total_presentes").GetInt32());
        Assert.Equal(2, r1.GetProperty("total_piaps").GetInt32());
        // Só o plano 1: o 2 está CONCLUIDO, o 3 "cancelado" (caixa baixa) e o 4 tem concluido=true.
        Assert.Equal(1, r1.GetProperty("total_planos_abertos").GetInt32());
        Assert.Equal("2026-01-10 07:00:00", r1.GetProperty("inicio").GetString());
        Assert.Equal("2026-01-10", r1.GetProperty("data_reuniao").GetString());

        var r4 = itens[3];
        Assert.Equal("Unidade #0", r4.GetProperty("planta_nome").GetString());
        Assert.Equal("ABERTA", r4.GetProperty("status").GetString());
        Assert.Equal("", r4.GetProperty("inicio").GetString());
    }

    [SkippableTheory]
    [InlineData("?plantaId=2", new long[] { 3 })]
    [InlineData("?nivel=n2", new long[] { 2 })]
    [InlineData("?turno=A", new long[] { 1 })]
    [InlineData("?turno=tarde", new long[] { 2 })]
    [InlineData("?turno=C", new long[] { 3 })]
    [InlineData("?plantaId=1&nivel=N1", new long[] { 1 })]
    [InlineData("?aposId=2", new long[] { 3, 4 })]
    [InlineData("?plantaId=999", new long[0])]
    public async Task Reunioes_filtradas(string query, long[] esperados)
    {
        var (_, corpo) = await Get("/api/reunioes" + query);
        Assert.Equal(esperados, Ids(corpo.GetProperty("itens")));
    }

    [SkippableFact]
    public async Task Reunioes_paginadas_por_cursor()
    {
        var (_, pagina1) = await Get("/api/reunioes?limite=2");
        Assert.Equal([1L, 2], Ids(pagina1.GetProperty("itens")));
        var cursor = pagina1.GetProperty("proximo_apos_id").GetInt64();

        var (_, pagina2) = await Get($"/api/reunioes?limite=2&aposId={cursor}");
        Assert.Equal([3L, 4], Ids(pagina2.GetProperty("itens")));
    }

    [SkippableFact]
    public async Task Dashboard_com_kpis_metas_overrides_e_tendencia()
    {
        var (status, corpo) = await Get("/api/dashboard/1");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(3, corpo.GetProperty("consultas_sql").GetInt32());
        var snapshots = corpo.GetProperty("snapshots");
        Assert.Equal([3L, 2, 1], Ids(snapshots));

        Assert.Equal("MELHORA", snapshots[0].GetProperty("tendencia").GetString()); // campo "trend"
        Assert.Equal("QUEDA", snapshots[1].GetProperty("tendencia").GetString());   // fallback: 90 -> 78
        Assert.True(snapshots[0].GetProperty("recalculado").GetBoolean());

        var kpis = snapshots[0].GetProperty("kpis");
        Assert.Equal(2, kpis.GetArrayLength());

        var delay = kpis[0];
        Assert.Equal("Delay", delay.GetProperty("nome").GetString());
        Assert.Equal(7.5, delay.GetProperty("meta").GetDouble());
        Assert.Equal("MES", delay.GetProperty("tipo_periodo").GetString());
        Assert.Equal("AMARELO", delay.GetProperty("semaforo").GetString());

        var oee = kpis[1];
        Assert.Equal(70, oee.GetProperty("real").GetDouble());
        Assert.Equal(80.5, oee.GetProperty("override_valor").GetDouble());
        Assert.Equal(80.5, oee.GetProperty("valor_efetivo").GetDouble());
        Assert.Equal(85, oee.GetProperty("meta").GetDouble());
        Assert.Equal("AMARELO", oee.GetProperty("semaforo").GetString());

        var delayDia9 = snapshots[1].GetProperty("kpis")[0];
        Assert.Equal("VERMELHO", delayDia9.GetProperty("semaforo").GetString());
        Assert.Equal(0, snapshots[2].GetProperty("kpis").GetArrayLength());
    }

    [SkippableFact]
    public async Task Dashboard_respeita_a_janela_e_planta_inexistente_eh_404()
    {
        var (_, corpo) = await Get("/api/dashboard/1?dias=1");
        Assert.Equal([3L], Ids(corpo.GetProperty("snapshots")));

        var (status, _) = await Get("/api/dashboard/999");
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [SkippableFact]
    public async Task Piaps_com_autor_cadeia_e_cinco_comentarios_mais_recentes()
    {
        var (status, corpo) = await Get("/api/piaps");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(3, corpo.GetProperty("consultas_sql").GetInt32());
        var piap1 = corpo.GetProperty("itens")[0];

        Assert.Equal("Ana Facilitadora", piap1.GetProperty("criado_por").GetProperty("nome").GetString());
        Assert.True(piap1.GetProperty("top3").GetBoolean());
        Assert.True(piap1.GetProperty("go_and_see").GetBoolean());

        var escalonamentos = piap1.GetProperty("escalonamentos");
        Assert.Equal([1L, 2], Ids(escalonamentos));
        Assert.Equal(1, escalonamentos[1].GetProperty("campo_escalonado_id").GetInt64());
        Assert.Equal(JsonValueKind.Null, escalonamentos[0].GetProperty("campo_escalonado_id").ValueKind);

        var comentarios = piap1.GetProperty("comentarios");
        Assert.Equal([7L, 6, 5, 4, 3], Ids(comentarios));
        Assert.Equal("N/A", comentarios[0].GetProperty("autor").GetString()); // pessoa_id nulo
        Assert.Equal("Carla Técnica", comentarios[1].GetProperty("autor").GetString());
    }

    [SkippableTheory]
    [InlineData("?top3=true", new long[] { 1 })]
    [InlineData("?top3=false", new long[] { 2, 3 })]
    [InlineData("?status=concluido", new long[] { 2 })]
    [InlineData("?status=em_analise", new long[] { 3 })]
    [InlineData("?limite=1&aposId=1", new long[] { 2 })]
    public async Task Piaps_filtrados(string query, long[] esperados)
    {
        var (_, corpo) = await Get("/api/piaps" + query);
        Assert.Equal(esperados, Ids(corpo.GetProperty("itens")));
    }

    [SkippableFact]
    public async Task Escalonamentos_com_anterior_da_cadeia_e_resumo_do_piap()
    {
        var (status, corpo) = await Get("/api/escalonamentos");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(1, corpo.GetProperty("consultas_sql").GetInt32());
        var itens = corpo.GetProperty("itens");
        Assert.Equal([1L, 2, 3], Ids(itens));

        Assert.Equal(JsonValueKind.Null, itens[0].GetProperty("escalonamento_anterior").ValueKind);
        var anterior = itens[1].GetProperty("escalonamento_anterior");
        Assert.Equal(1, anterior.GetProperty("id").GetInt64());
        Assert.Equal("N1", anterior.GetProperty("nivel_origem").GetString());
        Assert.Equal("Vazamento na linha 2", itens[1].GetProperty("piap_resumo").GetProperty("problema").GetString());

        var (_, filtrado) = await Get("/api/escalonamentos?nivelOrigem=n2&nivelDestino=N4");
        Assert.Equal([3L], Ids(filtrado.GetProperty("itens")));
    }

    [SkippableFact]
    public async Task Resumo_completo_da_reuniao_em_uma_ida_ao_banco()
    {
        var (status, corpo) = await Get("/api/reunioes/1/resumo");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(9, corpo.GetProperty("consultas_sql").GetInt32());
        Assert.Equal("PL-01", corpo.GetProperty("reuniao").GetProperty("planta").GetProperty("codigo").GetString());
        Assert.Equal(150, corpo.GetProperty("tempo_total_pilares_segundos").GetInt32());

        var participantes = corpo.GetProperty("participantes");
        Assert.Equal(3, participantes.GetArrayLength());
        Assert.Equal("PARTICIPANTE", participantes[2].GetProperty("papel").GetString());
        Assert.False(participantes[1].GetProperty("presente").GetBoolean());

        var pilares = corpo.GetProperty("pilares");
        Assert.Equal("Qualidade", pilares[0].GetProperty("descricao").GetString()); // ordem 1
        Assert.Equal("Segurança", pilares[1].GetProperty("descricao").GetString()); // ordem 2

        var indicadores = corpo.GetProperty("indicadores");
        Assert.Equal(2, indicadores.GetArrayLength());
        Assert.Equal("AMARELO", indicadores[1].GetProperty("semaforo").GetString()); // OEE 80,5
        Assert.Equal(7.5, indicadores[0].GetProperty("meta").GetDouble());

        var planos = corpo.GetProperty("planos_acao");
        Assert.Equal([1L, 2, 3, 4], Ids(planos));
        Assert.Equal(2, planos[0].GetProperty("comentarios").GetArrayLength());
        Assert.Equal("Ana Facilitadora", planos[0].GetProperty("dono").GetProperty("nome").GetString());
        Assert.Equal(JsonValueKind.Null, planos[2].GetProperty("dono").ValueKind);

        var piaps = corpo.GetProperty("piaps");
        Assert.Equal([1L, 2], Ids(piaps));
        Assert.Equal(2, piaps[0].GetProperty("escalonamentos").GetArrayLength());

        var comentarios = corpo.GetProperty("comentarios");
        Assert.Equal("Bruno Operador", comentarios.EnumerateArray().Single().GetProperty("autor").GetString());
    }

    [SkippableFact]
    public async Task Resumo_de_reuniao_inexistente_eh_404()
    {
        var (status, corpo) = await Get("/api/reunioes/999999/resumo");
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("Reunião não encontrada", corpo.GetProperty("erro").GetString());
    }

    [SkippableFact]
    public async Task Indices_existem_e_sao_usados_na_busca_por_reuniao()
    {
        Skip.If(banco.ConnectionString is null, banco.MotivoIndisponivel);
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();

        await using (var indices = new NpgsqlCommand(
            "SELECT count(*) FROM pg_indexes WHERE indexname LIKE 'ix\\_%' AND schemaname = 'public'", conexao))
        {
            Assert.Equal(9L, await indices.ExecuteScalarAsync());
        }

        // Com tabela pequena o planejador prefere varredura; desligando seq scan, confirma que o índice serve à consulta.
        await using var plano = new NpgsqlCommand(
            "SET enable_seqscan = off; EXPLAIN SELECT count(*) FROM piap WHERE reuniao_id = 1", conexao);
        var linhas = new List<string>();
        await using var leitor = await plano.ExecuteReaderAsync();
        while (await leitor.ReadAsync()) linhas.Add(leitor.GetString(0));
        Assert.Contains(linhas, l => l.Contains("ix_piap_reuniao"));
    }

    [SkippableFact]
    public async Task Repositorio_conta_as_instrucoes_executadas()
    {
        Skip.If(banco.ConnectionString is null, banco.MotivoIndisponivel);
        var repo = banco.CriarRepositorio();
        await repo.ListarReunioesAsync(new FiltroReunioes(null, null, null, new Paginacao(12, null)), default);
        await repo.CarregarResumoReuniaoAsync(1, default);
        Assert.Equal(10, repo.ConsultasExecutadas);
    }
}
