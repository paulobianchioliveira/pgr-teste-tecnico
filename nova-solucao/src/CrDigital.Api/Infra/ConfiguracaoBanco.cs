using Npgsql;

namespace CrDigital.Api.Infra;

/// <summary>
/// Monta a connection string a partir das mesmas variáveis de ambiente do legado (PGR_DB_*), com os mesmos padrões.
/// ConnectionStrings:CrDigital (ou ConnectionStrings__CrDigital), se informada, tem precedência.
/// </summary>
public static class ConfiguracaoBanco
{
    public static string MontarConnectionString(IConfiguration configuracao)
    {
        var explicita = configuracao.GetConnectionString("CrDigital");
        if (!string.IsNullOrWhiteSpace(explicita))
        {
            return explicita;
        }

        string Ler(string chave, string padrao)
        {
            var valor = configuracao[chave];
            return string.IsNullOrWhiteSpace(valor) ? padrao : valor.Trim();
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = Ler("PGR_DB_HOST", "localhost"),
            Port = int.TryParse(Ler("PGR_DB_PORT", "55432"), out var porta) ? porta : 55432,
            Database = Ler("PGR_DB_NAME", "pgr_teste"),
            Username = Ler("PGR_DB_USER", "pgr_dev"),
            Password = Ler("PGR_DB_PASSWORD", "pgr_dev_password"),
            // Pool ligado (o legado desligava e abria uma conexão TCP + autenticação por consulta).
            Pooling = true,
            MinPoolSize = 2,
            MaxPoolSize = 50,
            Timeout = 10,
            CommandTimeout = 30,
            ApplicationName = "cr-digital-api"
        };
        return builder.ConnectionString;
    }

    public static bool AplicarIndicesNaSubida(IConfiguration configuracao) =>
        !string.Equals(configuracao["CRDIGITAL_APLICAR_INDICES"], "false", StringComparison.OrdinalIgnoreCase);
}
