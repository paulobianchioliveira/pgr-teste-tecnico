using CrDigital.Api.Dados;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CrDigital.Tests.Integracao;

/// <summary>
/// PostgreSQL 16 real com o esquema original do teste (sql/schema.sql), os índices da solução e a massa de
/// Integracao/Sql/massa.sql. Origem do servidor, nesta ordem:
/// 1. CRDIGITAL_TESTE_PG (connection string de um servidor já existente; cria e remove um banco temporário);
/// 2. Testcontainers (precisa de Docker).
/// Sem nenhum dos dois, os testes de integração são pulados (Skip) com o motivo, e os demais rodam normalmente.
/// </summary>
public sealed class BancoPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _connectionStringAdmin;
    private string? _bancoTemporario;

    public string? ConnectionString { get; private set; }
    public string? MotivoIndisponivel { get; private set; }

    public async Task InitializeAsync()
    {
        try
        {
            var servidorExistente = Environment.GetEnvironmentVariable("CRDIGITAL_TESTE_PG");
            if (!string.IsNullOrWhiteSpace(servidorExistente))
            {
                ConnectionString = await CriarBancoTemporarioAsync(servidorExistente);
            }
            else
            {
                _container = new PostgreSqlBuilder("postgres:16-alpine").Build();
                await _container.StartAsync();
                ConnectionString = _container.GetConnectionString();
            }

            await PrepararBancoAsync(ConnectionString);
        }
        catch (Exception ex)
        {
            MotivoIndisponivel =
                "PostgreSQL para integração indisponível (sem Docker e sem CRDIGITAL_TESTE_PG): " + ex.GetBaseException().Message;
            ConnectionString = null;
        }
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }

        if (_connectionStringAdmin is not null && _bancoTemporario is not null)
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(_connectionStringAdmin);
            await admin.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_bancoTemporario}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    public WebApplicationFactory<Program> CriarApi() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("ConnectionStrings:CrDigital", ConnectionString);
            // Índices já aplicados pela fixture; a API não precisa reaplicar a cada fábrica.
            b.UseSetting("CRDIGITAL_APLICAR_INDICES", "false");
        });

    /// <summary>Repositório direto (sem HTTP), para conferir contagem de instruções e o SQL em si.</summary>
    public CrDigitalRepositorio CriarRepositorio() =>
        new(NpgsqlDataSource.Create(ConnectionString ?? throw new InvalidOperationException(MotivoIndisponivel)));

    private async Task<string> CriarBancoTemporarioAsync(string servidor)
    {
        _connectionStringAdmin = servidor;
        _bancoTemporario = "crdigital_teste_" + Guid.NewGuid().ToString("N")[..12];

        await using var admin = new NpgsqlConnection(servidor);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{_bancoTemporario}\"", admin);
        await create.ExecuteNonQueryAsync();

        return new NpgsqlConnectionStringBuilder(servidor) { Database = _bancoTemporario }.ConnectionString;
    }

    private static async Task PrepararBancoAsync(string connectionString)
    {
        var pasta = Path.Combine(AppContext.BaseDirectory, "Integracao", "Sql");
        await using var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync();

        foreach (var arquivo in new[] { "schema.sql", "massa.sql", "indices.sql" })
        {
            var sql = await File.ReadAllTextAsync(Path.Combine(pasta, arquivo));
            await using var comando = new NpgsqlCommand(sql, conexao);
            await comando.ExecuteNonQueryAsync();
        }
    }
}

[CollectionDefinition(Nome)]
public sealed class ColecaoBancoPostgres : ICollectionFixture<BancoPostgresFixture>
{
    public const string Nome = "PostgreSQL";
}
