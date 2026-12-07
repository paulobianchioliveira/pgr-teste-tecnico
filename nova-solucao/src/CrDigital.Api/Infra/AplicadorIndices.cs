using Npgsql;

namespace CrDigital.Api.Infra;

/// <summary>
/// Aplica sql/indices.sql (idempotente) na subida. Falha não derruba a API: as rotas continuam funcionando,
/// só mais lentas, e o erro fica no log. Desligável com CRDIGITAL_APLICAR_INDICES=false
/// (por exemplo, quando os índices são aplicados por migração/DBA).
/// </summary>
public sealed class AplicadorIndices(NpgsqlDataSource dataSource, ILogger<AplicadorIndices> log) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var recurso = typeof(AplicadorIndices).Assembly.GetManifestResourceStream("indices.sql")
                ?? throw new InvalidOperationException("Recurso indices.sql não encontrado no assembly.");
            using var leitor = new StreamReader(recurso);
            var sql = await leitor.ReadToEndAsync(cancellationToken);

            await using var comando = dataSource.CreateCommand(sql);
            comando.CommandTimeout = 300;
            await comando.ExecuteNonQueryAsync(cancellationToken);
            log.LogInformation("Índices | aplicados (sql/indices.sql)");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Índices | não aplicados; a API segue sem eles");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
