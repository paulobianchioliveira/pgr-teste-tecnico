using CrDigital.Api.Aplicacao;
using CrDigital.Api.Dominio;

namespace CrDigital.Api.Dados;

/// <summary>Texto SQL e parâmetros nomeados (@nome) de um comando. Pode conter várias instruções separadas por ";".</summary>
public sealed record ComandoSql(string Texto, IReadOnlyDictionary<string, object?> Parametros, int Instrucoes);

/// <summary>
/// SQL de cada rota, montado sem acesso ao banco (testável e inspecionável). Princípios (ver DECISOES.md):
/// - uma ida ao banco por rota (várias instruções no mesmo comando), sem consultas em laço (N+1);
/// - filhos carregados em lote (= ANY(@ids) ou subconsulta pela chave do pai), apoiados por sql/indices.sql;
/// - sempre parametrizado (o legado concatenava valores no SQL); só constantes do código entram no texto.
/// </summary>
public static class ConsultasSql
{
    private const string FormatoData = "'YYYY-MM-DD'";
    private const string FormatoTimestamp = "'YYYY-MM-DD HH24:MI:SS'";

    /// <summary>Medições por dia exibidas em cada snapshot do dashboard (o legado usava LIMIT 8).</summary>
    public const int MedicoesPorDiaNoDashboard = 8;

    /// <summary>Comentários mais recentes exibidos por PIAP na listagem (o legado usava LIMIT 5).</summary>
    public const int ComentariosPorPiap = 5;

    // ------------------------------------------------------------------ /api/reunioes
    private const string SelectReuniao = $"""
        SELECT r.id, r.planta_id, (p.id IS NOT NULL) AS planta_existe, p.nome AS planta_nome, p.codigo AS planta_codigo,
               r.nivel, to_char(r.data_reuniao, {FormatoData}) AS data_reuniao, r.dia_semana,
               to_char(r.inicio, {FormatoTimestamp}) AS inicio, to_char(r.fim, {FormatoTimestamp}) AS fim,
               r.status, r.campo_timer_segundos, r.resumo_texto
        """;

    public static ComandoSql ListarReunioes(FiltroReunioes filtro)
    {
        var condicoes = new List<string>();
        var parametros = new Dictionary<string, object?>();

        if (filtro.PlantaId is { } plantaId)
        {
            condicoes.Add("r.planta_id = @plantaId");
            parametros["plantaId"] = plantaId;
        }
        if (filtro.Nivel is { } nivel)
        {
            condicoes.Add("r.nivel = @nivel");
            parametros["nivel"] = nivel;
        }
        if (filtro.Turno is { } turno)
        {
            var (de, ate) = RegraTurno.Faixa(turno);
            condicoes.Add(de < ate
                ? $"(EXTRACT(HOUR FROM r.inicio) >= {de} AND EXTRACT(HOUR FROM r.inicio) < {ate})"
                : $"(EXTRACT(HOUR FROM r.inicio) >= {de} OR EXTRACT(HOUR FROM r.inicio) < {ate})");
        }
        AplicarPaginacao(filtro.Pagina, "r.id", condicoes, parametros);

        // As contagens por reunião são subconsultas LATERAL: o LIMIT é aplicado antes delas, então só as
        // reuniões da página são agregadas (cada uma por índice: PK de reuniao_usuario, ix_piap_reuniao, ix_plano_acao_reuniao).
        var sql = $"""
            {SelectReuniao},
                   pres.total_participantes, pres.total_presentes, pi.total_piaps, pl.total_planos_abertos
            FROM reuniao r
            LEFT JOIN planta p ON p.id = r.planta_id
            CROSS JOIN LATERAL (
                SELECT count(*)::int AS total_participantes,
                       count(*) FILTER (WHERE ru.presente)::int AS total_presentes
                FROM reuniao_usuario ru WHERE ru.reuniao_id = r.id) pres
            CROSS JOIN LATERAL (
                SELECT count(*)::int AS total_piaps FROM piap WHERE piap.reuniao_id = r.id) pi
            CROSS JOIN LATERAL (
                SELECT count(*)::int AS total_planos_abertos
                FROM plano_acao pa
                WHERE pa.reuniao_id = r.id
                  AND NOT COALESCE(pa.concluido, FALSE)
                  AND UPPER(COALESCE(pa.status, '')) NOT IN ('CONCLUIDO', 'CANCELADO')) pl
            {Where(condicoes)}
            ORDER BY r.id
            LIMIT @limite
            """;
        return new ComandoSql(sql, parametros, 1);
    }

    // ------------------------------------------------------------------ /api/dashboard/{plantaId}
    private const string SelectMedicao = $"""
        SELECT to_char(m.periodo, {FormatoData}) AS periodo, m.id AS medicao_id, m.indicador_id,
               (i.id IS NOT NULL) AS indicador_existe, i.nome, i.unidade, i.meta AS meta_padrao,
               i.limite_verde, i.limite_amarelo, m.real, m.acumulado, m.override_valor, m.origem,
               COALESCE(mi.existe, FALSE) AS existe_meta_periodo, mi.valor AS meta_valor, mi.tipo_periodo
        """;

    /// <summary>Definição do indicador e meta do dia (planta da medição/reunião) por JOIN; {0} = expressão da planta.</summary>
    private const string JoinsMedicao = """
        LEFT JOIN indicador i ON i.id = m.indicador_id
        LEFT JOIN LATERAL (
            SELECT TRUE AS existe, x.valor, x.tipo_periodo
            FROM meta_indicador x
            WHERE x.planta_id = {0} AND x.indicador_id = m.indicador_id AND x.periodo = m.periodo
            ORDER BY x.id
            LIMIT 1) mi ON TRUE
        """;

    /// <summary>
    /// Três instruções: planta, snapshots da janela e as medições de todos os dias da janela de uma vez
    /// (o legado fazia 1 consulta de medições + 1 de meta por medição, para cada snapshot).
    /// </summary>
    public static ComandoSql CarregarDashboard(int plantaId, int quantidadeSnapshots)
    {
        var sql = $"""
            SELECT id, nome, codigo FROM planta WHERE id = @plantaId;

            SELECT s.id, s.planta_id, to_char(s.periodo, {FormatoData}) AS periodo, s.delay, s.speed_loss, s.waste, s.oee,
                   s.kpi_json::text AS kpi_json, s.recalculado
            FROM dashboard_snapshot s
            WHERE s.planta_id = @plantaId
            ORDER BY s.periodo DESC, s.id DESC
            LIMIT @limite;

            WITH periodos AS (
                SELECT DISTINCT periodo FROM (
                    SELECT periodo FROM dashboard_snapshot
                    WHERE planta_id = @plantaId
                    ORDER BY periodo DESC, id DESC
                    LIMIT @limite) janela),
            m AS (
                SELECT iv.*, row_number() OVER (PARTITION BY iv.periodo ORDER BY iv.id) AS posicao
                FROM indicador_valor iv
                JOIN periodos p ON p.periodo = iv.periodo
                WHERE iv.planta_id = @plantaId)
            {SelectMedicao}
            FROM m
            {string.Format(JoinsMedicao, "@plantaId")}
            WHERE m.posicao <= @medicoesPorDia
            ORDER BY m.periodo DESC, m.id;
            """;
        return new ComandoSql(sql, new Dictionary<string, object?>
        {
            ["plantaId"] = plantaId,
            ["limite"] = quantidadeSnapshots,
            ["medicoesPorDia"] = MedicoesPorDiaNoDashboard
        }, 3);
    }

    // ------------------------------------------------------------------ /api/piaps
    private const string SelectPiap = $"""
        SELECT p.id, p.planta_id, p.reuniao_id, p.criado_por, (a.id IS NOT NULL) AS autor_existe,
               a.nome AS autor_nome, a.cargo AS autor_cargo, p.problema, p.impacto, p.acao_imediata,
               p.top3, p.go_and_see, p.suporte_solicitado, p.status,
               to_char(p.criado_em, {FormatoTimestamp}) AS criado_em
        FROM piap p
        LEFT JOIN pessoa a ON a.id = p.criado_por
        """;

    private const string SelectEscalonamento = $"""
        SELECT e.id, e.piap_id, e.nivel_origem, e.nivel_destino, e.campo_escalonado_id, e.motivo,
               to_char(e.criado_em, {FormatoTimestamp}) AS criado_em
        FROM escalonamento e
        """;

    public static ComandoSql ListarPiaps(FiltroPiaps filtro)
    {
        var condicoes = new List<string>();
        var parametros = new Dictionary<string, object?>();

        if (filtro.Status is { } status)
        {
            condicoes.Add("UPPER(p.status) = @status");
            parametros["status"] = status;
        }
        if (filtro.Top3 is { } top3)
        {
            condicoes.Add("p.top3 = @top3");
            parametros["top3"] = top3;
        }
        AplicarPaginacao(filtro.Pagina, "p.id", condicoes, parametros);

        var sql = $"""
            {SelectPiap}
            {Where(condicoes)}
            ORDER BY p.id
            LIMIT @limite
            """;
        return new ComandoSql(sql, parametros, 1);
    }

    /// <summary>Escalonamentos e os comentários mais recentes de todos os PIAPs da página, em um comando.</summary>
    public static ComandoSql CarregarFilhosDosPiaps(long[] piapIds)
    {
        var sql = $"""
            {SelectEscalonamento}
            WHERE e.piap_id = ANY(@ids)
            ORDER BY e.piap_id, e.id;

            SELECT c.id, c.entidade_id, a.nome AS autor, c.texto, to_char(c.criado_em, {FormatoTimestamp}) AS criado_em
            FROM (
                SELECT c.*, row_number() OVER (PARTITION BY c.entidade_id ORDER BY c.criado_em DESC NULLS LAST, c.id DESC) AS posicao
                FROM comentario c
                WHERE c.entidade_tipo = 'PIAP' AND c.entidade_id = ANY(@ids)) c
            LEFT JOIN pessoa a ON a.id = c.pessoa_id
            WHERE c.posicao <= @comentariosPorPiap
            ORDER BY c.entidade_id, c.posicao;
            """;
        return new ComandoSql(sql, new Dictionary<string, object?>
        {
            ["ids"] = piapIds,
            ["comentariosPorPiap"] = ComentariosPorPiap
        }, 2);
    }

    // ------------------------------------------------------------------ /api/escalonamentos
    public static ComandoSql ListarEscalonamentos(FiltroEscalonamentos filtro)
    {
        var condicoes = new List<string>();
        var parametros = new Dictionary<string, object?>();

        if (filtro.NivelOrigem is { } origem)
        {
            condicoes.Add("e.nivel_origem = @nivelOrigem");
            parametros["nivelOrigem"] = origem;
        }
        if (filtro.NivelDestino is { } destino)
        {
            condicoes.Add("e.nivel_destino = @nivelDestino");
            parametros["nivelDestino"] = destino;
        }
        AplicarPaginacao(filtro.Pagina, "e.id", condicoes, parametros);

        // Escalonamento anterior da cadeia (campo_escalonado_id) e resumo do PIAP por JOIN, sem consulta por item.
        var sql = $"""
            SELECT e.id, e.piap_id, e.nivel_origem, e.nivel_destino, e.campo_escalonado_id, e.motivo,
                   to_char(e.criado_em, {FormatoTimestamp}) AS criado_em,
                   ant.id AS anterior_id, ant.nivel_origem AS anterior_nivel_origem, ant.nivel_destino AS anterior_nivel_destino,
                   (p.id IS NOT NULL) AS piap_existe, p.problema AS piap_problema, p.status AS piap_status,
                   p.planta_id AS piap_planta_id
            FROM escalonamento e
            LEFT JOIN escalonamento ant ON ant.id = e.campo_escalonado_id
            LEFT JOIN piap p ON p.id = e.piap_id
            {Where(condicoes)}
            ORDER BY e.id
            LIMIT @limite
            """;
        return new ComandoSql(sql, parametros, 1);
    }

    // ------------------------------------------------------------------ /api/reunioes/{id}/resumo
    /// <summary>
    /// Nove instruções, uma ida ao banco. Cada bloco filtra pela reunião (ou pelos PIAPs/planos dela) e
    /// resolve pessoa, pilar, indicador e meta por JOIN. O legado fazia uma consulta por participante,
    /// por pilar, por indicador (+ meta), por plano (+ dono + comentários), por PIAP e por comentário.
    /// </summary>
    public static ComandoSql CarregarResumoReuniao(long reuniaoId)
    {
        var sql = $"""
            {SelectReuniao}
            FROM reuniao r
            LEFT JOIN planta p ON p.id = r.planta_id
            WHERE r.id = @id;

            SELECT ru.pessoa_id, (pe.id IS NOT NULL) AS pessoa_existe, pe.nome, pe.email, pe.cargo, ru.presente, ru.papel
            FROM reuniao_usuario ru
            LEFT JOIN pessoa pe ON pe.id = ru.pessoa_id
            WHERE ru.reuniao_id = @id
            ORDER BY ru.pessoa_id;

            SELECT rp.pilar_id, (pl.id IS NOT NULL) AS pilar_existe, pl.descricao, pl.ordem, rp.timer_segundos, rp.observacao
            FROM reuniao_pilar rp
            LEFT JOIN pilar pl ON pl.id = rp.pilar_id
            WHERE rp.reuniao_id = @id
            ORDER BY pl.ordem NULLS LAST, rp.pilar_id;

            {SelectMedicao}
            FROM indicador_valor m
            JOIN reuniao r ON r.id = m.reuniao_id
            {string.Format(JoinsMedicao, "r.planta_id")}
            WHERE m.reuniao_id = @id
            ORDER BY m.id;

            SELECT pa.id, pa.dono_id, (d.id IS NOT NULL) AS dono_existe, d.nome AS dono_nome, d.cargo AS dono_cargo,
                   pa.descricao, to_char(pa.prazo, {FormatoData}) AS prazo, pa.status, pa.semaforo, pa.concluido
            FROM plano_acao pa
            LEFT JOIN pessoa d ON d.id = pa.dono_id
            WHERE pa.reuniao_id = @id
            ORDER BY pa.id;

            SELECT c.id, c.entidade_id, NULL::text AS autor, c.texto, to_char(c.criado_em, {FormatoTimestamp}) AS criado_em
            FROM comentario c
            WHERE c.entidade_tipo = 'PLANO'
              AND c.entidade_id IN (SELECT id FROM plano_acao WHERE reuniao_id = @id)
            ORDER BY c.entidade_id, c.criado_em, c.id;

            {SelectPiap}
            WHERE p.reuniao_id = @id
            ORDER BY p.id;

            {SelectEscalonamento}
            WHERE e.piap_id IN (SELECT id FROM piap WHERE reuniao_id = @id)
            ORDER BY e.piap_id, e.id;

            SELECT c.id, c.entidade_id, a.nome AS autor, c.texto, to_char(c.criado_em, {FormatoTimestamp}) AS criado_em
            FROM comentario c
            LEFT JOIN pessoa a ON a.id = c.pessoa_id
            WHERE c.entidade_tipo = 'REUNIAO' AND c.entidade_id = @id
            ORDER BY c.criado_em, c.id;
            """;
        return new ComandoSql(sql, new Dictionary<string, object?> { ["id"] = reuniaoId }, 9);
    }

    // ------------------------------------------------------------------ apoio
    private static void AplicarPaginacao(Paginacao pagina, string colunaId, List<string> condicoes, Dictionary<string, object?> parametros)
    {
        if (pagina.AposId is { } aposId)
        {
            condicoes.Add($"{colunaId} > @aposId");
            parametros["aposId"] = aposId;
        }
        parametros["limite"] = pagina.Limite;
    }

    private static string Where(List<string> condicoes) =>
        condicoes.Count == 0 ? string.Empty : "WHERE " + string.Join(" AND ", condicoes);
}
