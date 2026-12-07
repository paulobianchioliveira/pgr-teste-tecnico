using CrDigital.Api.Aplicacao;
using Dapper;
using Npgsql;

namespace CrDigital.Api.Dados;

/// <summary>
/// Executa os comandos de <see cref="ConsultasSql"/> com Dapper sobre o pool do NpgsqlDataSource
/// (o legado abria uma conexão nova, sem pool, a cada consulta). Uma conexão por requisição.
/// </summary>
public sealed class CrDigitalRepositorio(NpgsqlDataSource dataSource) : ICrDigitalRepositorio
{
    static CrDigitalRepositorio() => DefaultTypeMap.MatchNamesWithUnderscores = true;

    public int ConsultasExecutadas { get; private set; }

    public async Task<IReadOnlyList<LinhaReuniao>> ListarReunioesAsync(FiltroReunioes filtro, CancellationToken ct)
    {
        await using var conexao = await dataSource.OpenConnectionAsync(ct);
        return (await ConsultarAsync<LinhaReuniao>(conexao, ConsultasSql.ListarReunioes(filtro), ct)).AsList();
    }

    public async Task<DadosDashboard?> CarregarDashboardAsync(int plantaId, int quantidadeSnapshots, CancellationToken ct)
    {
        await using var conexao = await dataSource.OpenConnectionAsync(ct);
        await using var leitor = await ConsultarVariosAsync(conexao, ConsultasSql.CarregarDashboard(plantaId, quantidadeSnapshots), ct);

        var planta = await leitor.ReadSingleOrDefaultAsync<LinhaPlanta>();
        var snapshots = (await leitor.ReadAsync<LinhaSnapshot>()).AsList();
        var medicoes = (await leitor.ReadAsync<LinhaMedicao>()).AsList();

        return planta is null ? null : new DadosDashboard(planta, snapshots, medicoes);
    }

    public async Task<DadosPiaps> ListarPiapsAsync(FiltroPiaps filtro, CancellationToken ct)
    {
        await using var conexao = await dataSource.OpenConnectionAsync(ct);
        var piaps = (await ConsultarAsync<LinhaPiap>(conexao, ConsultasSql.ListarPiaps(filtro), ct)).AsList();
        if (piaps.Count == 0)
        {
            return new DadosPiaps(piaps, [], []);
        }

        // Segunda (e última) ida ao banco: filhos de todos os PIAPs da página.
        await using var leitor = await ConsultarVariosAsync(
            conexao, ConsultasSql.CarregarFilhosDosPiaps(piaps.Select(p => p.Id).ToArray()), ct);
        var escalonamentos = (await leitor.ReadAsync<LinhaEscalonamento>()).AsList();
        var comentarios = (await leitor.ReadAsync<LinhaComentario>()).AsList();
        return new DadosPiaps(piaps, escalonamentos, comentarios);
    }

    public async Task<IReadOnlyList<LinhaEscalonamento>> ListarEscalonamentosAsync(FiltroEscalonamentos filtro, CancellationToken ct)
    {
        await using var conexao = await dataSource.OpenConnectionAsync(ct);
        return (await ConsultarAsync<LinhaEscalonamento>(conexao, ConsultasSql.ListarEscalonamentos(filtro), ct)).AsList();
    }

    public async Task<DadosResumoReuniao?> CarregarResumoReuniaoAsync(long reuniaoId, CancellationToken ct)
    {
        await using var conexao = await dataSource.OpenConnectionAsync(ct);
        await using var leitor = await ConsultarVariosAsync(conexao, ConsultasSql.CarregarResumoReuniao(reuniaoId), ct);

        var reuniao = await leitor.ReadSingleOrDefaultAsync<LinhaReuniao>();
        var participantes = (await leitor.ReadAsync<LinhaParticipante>()).AsList();
        var pilares = (await leitor.ReadAsync<LinhaPilar>()).AsList();
        var indicadores = (await leitor.ReadAsync<LinhaMedicao>()).AsList();
        var planos = (await leitor.ReadAsync<LinhaPlano>()).AsList();
        var comentariosPlanos = (await leitor.ReadAsync<LinhaComentario>()).AsList();
        var piaps = (await leitor.ReadAsync<LinhaPiap>()).AsList();
        var escalonamentos = (await leitor.ReadAsync<LinhaEscalonamento>()).AsList();
        var comentariosReuniao = (await leitor.ReadAsync<LinhaComentario>()).AsList();

        return reuniao is null
            ? null
            : new DadosResumoReuniao(reuniao, participantes, pilares, indicadores, planos, comentariosPlanos, piaps,
                escalonamentos, comentariosReuniao);
    }

    private Task<IEnumerable<T>> ConsultarAsync<T>(NpgsqlConnection conexao, ComandoSql comando, CancellationToken ct)
    {
        ConsultasExecutadas += comando.Instrucoes;
        return conexao.QueryAsync<T>(Definir(comando, ct));
    }

    private Task<SqlMapper.GridReader> ConsultarVariosAsync(NpgsqlConnection conexao, ComandoSql comando, CancellationToken ct)
    {
        ConsultasExecutadas += comando.Instrucoes;
        return conexao.QueryMultipleAsync(Definir(comando, ct));
    }

    private static CommandDefinition Definir(ComandoSql comando, CancellationToken ct) =>
        new(comando.Texto, new DynamicParameters(comando.Parametros), cancellationToken: ct);
}

public sealed class VerificadorBanco(NpgsqlDataSource dataSource) : IVerificadorBanco
{
    public async Task<bool> EstaDisponivelAsync(CancellationToken ct)
    {
        await using var comando = dataSource.CreateCommand("SELECT 1");
        return await comando.ExecuteScalarAsync(ct) is 1;
    }
}
