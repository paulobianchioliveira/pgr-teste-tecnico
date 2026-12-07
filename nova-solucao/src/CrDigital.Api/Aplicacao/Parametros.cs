using System.Text.RegularExpressions;
using CrDigital.Api.Dominio;

namespace CrDigital.Api.Aplicacao;

public sealed record Paginacao(int Limite, long? AposId);

public sealed record FiltroReunioes(int? PlantaId, string? Nivel, Turno? Turno, Paginacao Pagina);

public sealed record FiltroPiaps(string? Status, bool? Top3, Paginacao Pagina);

public sealed record FiltroEscalonamentos(string? NivelOrigem, string? NivelDestino, Paginacao Pagina);

/// <summary>Erro de entrada: HTTP 400 com o corpo JSON a devolver.</summary>
public sealed record ErroValidacao(IReadOnlyDictionary<string, object?> Corpo)
{
    public static ErroValidacao Com(string mensagem, params (string Chave, object? Valor)[] extras)
    {
        var corpo = new Dictionary<string, object?> { ["erro"] = mensagem };
        foreach (var (chave, valor) in extras)
        {
            corpo[chave] = valor;
        }
        return new ErroValidacao(corpo);
    }
}

/// <summary>
/// Leitura e validação dos parâmetros de rota e de query. Mensagens iguais às do legado, para não quebrar
/// clientes que já tratam esses erros. Nada aqui toca o banco.
/// </summary>
public static partial class ValidadorParametros
{
    public const int LimiteMaximo = 100;
    public const int LimitePadraoReunioes = 12;
    public const int LimitePadraoPiaps = 12;
    public const int LimitePadraoEscalonamentos = 15;
    public const int DiasPadraoDashboard = 10;
    public const int DiasMaximoDashboard = 30;

    [GeneratedRegex("^[0-9]+$")]
    private static partial Regex SoDigitos();

    [GeneratedRegex("^[A-Z0-9_]+$")]
    private static partial Regex StatusValido();

    public static bool TentarLerIdInt(string? texto, out int id)
    {
        id = 0;
        var limpo = texto?.Trim();
        return !string.IsNullOrEmpty(limpo) && SoDigitos().IsMatch(limpo) && int.TryParse(limpo, out id);
    }

    public static bool TentarLerIdLong(string? texto, out long id)
    {
        id = 0;
        var limpo = texto?.Trim();
        return !string.IsNullOrEmpty(limpo) && SoDigitos().IsMatch(limpo) && long.TryParse(limpo, out id);
    }

    public static ErroValidacao? LerPaginacao(string? limite, string? aposId, int limitePadrao, out Paginacao pagina)
    {
        pagina = new Paginacao(limitePadrao, null);
        var valorLimite = limitePadrao;

        if (!string.IsNullOrWhiteSpace(limite))
        {
            if (!TentarLerIdInt(limite, out valorLimite) || valorLimite < 1 || valorLimite > LimiteMaximo)
            {
                return ErroValidacao.Com("limite inválido", ("faixa_aceita", $"1-{LimiteMaximo}"));
            }
        }

        long? cursor = null;
        if (!string.IsNullOrWhiteSpace(aposId))
        {
            if (!TentarLerIdLong(aposId, out var lido))
            {
                return ErroValidacao.Com("aposId inválido", ("valor_recebido", aposId));
            }
            cursor = lido;
        }

        pagina = new Paginacao(valorLimite, cursor);
        return null;
    }

    public static ErroValidacao? LerFiltroReunioes(
        string? plantaId, string? nivel, string? turno, string? limite, string? aposId, out FiltroReunioes filtro)
    {
        filtro = new FiltroReunioes(null, null, null, new Paginacao(LimitePadraoReunioes, null));

        int? planta = null;
        if (!string.IsNullOrWhiteSpace(plantaId))
        {
            if (!TentarLerIdInt(plantaId, out var p))
            {
                return ErroValidacao.Com("plantaId inválido", ("valor_recebido", plantaId));
            }
            planta = p;
        }

        string? nivelNormalizado = null;
        if (!string.IsNullOrWhiteSpace(nivel))
        {
            if (!NivelHierarquico.TentarNormalizar(nivel, out var n))
            {
                return ErroValidacao.Com("nivel inválido", ("valores_aceitos", NivelHierarquico.Aceitos));
            }
            nivelNormalizado = n;
        }

        var erroPagina = LerPaginacao(limite, aposId, LimitePadraoReunioes, out var pagina);
        if (erroPagina is not null) return erroPagina;

        filtro = new FiltroReunioes(planta, nivelNormalizado, RegraTurno.Ler(turno), pagina);
        return null;
    }

    public static ErroValidacao? LerFiltroPiaps(
        string? status, string? top3, string? limite, string? aposId, out FiltroPiaps filtro)
    {
        filtro = new FiltroPiaps(null, null, new Paginacao(LimitePadraoPiaps, null));

        string? statusNormalizado = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            statusNormalizado = status.Trim().ToUpperInvariant();
            if (!StatusValido().IsMatch(statusNormalizado))
            {
                return ErroValidacao.Com("Filtro de status inválido");
            }
        }

        // Valor desconhecido de top3 é ignorado, como no legado.
        bool? apenasTop3 = (top3 ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "true" or "1" or "sim" => true,
            "false" or "0" or "nao" or "não" => false,
            _ => null
        };

        var erroPagina = LerPaginacao(limite, aposId, LimitePadraoPiaps, out var pagina);
        if (erroPagina is not null) return erroPagina;

        filtro = new FiltroPiaps(statusNormalizado, apenasTop3, pagina);
        return null;
    }

    public static ErroValidacao? LerFiltroEscalonamentos(
        string? nivelOrigem, string? nivelDestino, string? limite, string? aposId, out FiltroEscalonamentos filtro)
    {
        filtro = new FiltroEscalonamentos(null, null, new Paginacao(LimitePadraoEscalonamentos, null));

        string? origem = null;
        if (!string.IsNullOrWhiteSpace(nivelOrigem))
        {
            if (!NivelHierarquico.TentarNormalizar(nivelOrigem, out var o))
            {
                return ErroValidacao.Com("nivelOrigem inválido");
            }
            origem = o;
        }

        string? destino = null;
        if (!string.IsNullOrWhiteSpace(nivelDestino))
        {
            if (!NivelHierarquico.TentarNormalizar(nivelDestino, out var d))
            {
                return ErroValidacao.Com("nivelDestino inválido");
            }
            destino = d;
        }

        var erroPagina = LerPaginacao(limite, aposId, LimitePadraoEscalonamentos, out var pagina);
        if (erroPagina is not null) return erroPagina;

        filtro = new FiltroEscalonamentos(origem, destino, pagina);
        return null;
    }

    /// <summary>Janela do dashboard em snapshots: 1 a 30; fora disso (ou inválida) usa o padrão, como no legado.</summary>
    public static int LerDiasDashboard(string? dias) =>
        TentarLerIdInt(dias, out var valor) && valor is >= 1 and <= DiasMaximoDashboard ? valor : DiasPadraoDashboard;
}
