using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CrDigital.Api.Dominio;

/// <summary>Cores do semáforo de KPI e de plano de ação, como gravadas e devolvidas pela API.</summary>
public static class Semaforo
{
    public const string Verde = "VERDE";
    public const string Amarelo = "AMARELO";
    public const string Vermelho = "VERMELHO";
}

/// <summary>
/// Semáforo dos 4 KPIs (Delay, Speed Loss, Waste, OEE).
/// OEE: maior é melhor (verde a partir de limite_verde, amarelo a partir de limite_amarelo).
/// Demais: menor é melhor (verde até limite_verde, amarelo até limite_amarelo).
/// O legado tinha duas versões desta regra; a do resumo de reunião classificava OEE entre 75 e 85 como VERDE.
/// Aqui há uma regra só, a do dashboard, que é a que bate com docs/use-cases.md (seção 2.2).
/// </summary>
public static class RegraSemaforoKpi
{
    public static bool MaiorEhMelhor(string? nomeIndicador) =>
        string.Equals(nomeIndicador?.Trim(), "OEE", StringComparison.OrdinalIgnoreCase);

    public static string Classificar(string? nomeIndicador, double valorEfetivo, double limiteVerde, double limiteAmarelo)
    {
        if (double.IsNaN(valorEfetivo))
        {
            return Semaforo.Vermelho;
        }

        if (MaiorEhMelhor(nomeIndicador))
        {
            if (valorEfetivo >= limiteVerde) return Semaforo.Verde;
            if (valorEfetivo >= limiteAmarelo) return Semaforo.Amarelo;
            return Semaforo.Vermelho;
        }

        if (valorEfetivo <= limiteVerde) return Semaforo.Verde;
        if (valorEfetivo <= limiteAmarelo) return Semaforo.Amarelo;
        return Semaforo.Vermelho;
    }
}

/// <summary>
/// Leitura de números gravados como texto (override_valor, meta_indicador.valor).
/// Aceita ponto ou vírgula decimal. O legado usava NumberStyles.Any com cultura invariante, que trata a
/// vírgula como separador de milhar: um override "4,49" virava 449.
/// </summary>
public static class ValorNumerico
{
    public static bool TentarLer(string? texto, out double valor)
    {
        valor = 0;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        var limpo = texto.Trim().Replace(" ", string.Empty);
        var ultimaVirgula = limpo.LastIndexOf(',');
        var ultimoPonto = limpo.LastIndexOf('.');

        if (ultimaVirgula >= 0 && ultimoPonto >= 0)
        {
            // Os dois separadores presentes: o último é o decimal ("1.234,5" ou "1,234.5").
            limpo = ultimaVirgula > ultimoPonto
                ? limpo.Replace(".", string.Empty).Replace(',', '.')
                : limpo.Replace(",", string.Empty);
        }
        else if (ultimaVirgula >= 0)
        {
            limpo = limpo.Replace(',', '.');
        }

        if (!double.TryParse(limpo, NumberStyles.Float, CultureInfo.InvariantCulture, out var lido) ||
            double.IsNaN(lido) || double.IsInfinity(lido))
        {
            return false;
        }

        valor = lido;
        return true;
    }

    public static double? LerOuNulo(string? texto) => TentarLer(texto, out var valor) ? valor : null;
}

/// <summary>Valor considerado na apuração: o override de contingência, quando numérico, senão o realizado.</summary>
public static class RegraValorEfetivo
{
    public static (double? Override, double Efetivo) Calcular(double real, string? overrideTexto)
    {
        var ov = ValorNumerico.LerOuNulo(overrideTexto);
        return (ov, ov ?? real);
    }
}

/// <summary>
/// Meta aplicada a uma medição: a de meta_indicador para planta/indicador/dia; se não houver
/// (ou o texto não for numérico), a meta padrão do indicador; sem nenhuma das duas, 0.
/// </summary>
public static class RegraMeta
{
    public const string TipoPeriodoPadrao = "DIA";

    public static (double Meta, string TipoPeriodo) Resolver(
        bool existeMetaDoPeriodo, string? valorMetaPeriodo, string? tipoPeriodo, double? metaPadraoIndicador)
    {
        if (!existeMetaDoPeriodo)
        {
            return (metaPadraoIndicador ?? 0, TipoPeriodoPadrao);
        }

        var meta = ValorNumerico.TentarLer(valorMetaPeriodo, out var lida) ? lida : metaPadraoIndicador ?? 0;
        var tipo = string.IsNullOrWhiteSpace(tipoPeriodo) ? TipoPeriodoPadrao : tipoPeriodo;
        return (meta, tipo);
    }
}

/// <summary>
/// Tendência de um snapshot do dashboard: campo "tendencia" (ou "trend") do kpi_json.
/// Se o JSON não puder ser lido, compara o OEE com o do snapshot anterior (no tempo), com tolerância de 0,5 p.p.
/// </summary>
public static class RegraTendencia
{
    public const string Estavel = "ESTAVEL";
    public const string Melhora = "MELHORA";
    public const string Queda = "QUEDA";
    public const double ToleranciaOee = 0.5;

    public static string Determinar(string? kpiJson, double oee, double? oeePeriodoAnterior)
    {
        if (string.IsNullOrWhiteSpace(kpiJson))
        {
            return Estavel;
        }

        try
        {
            using var doc = JsonDocument.Parse(kpiJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Estavel;
            }

            if (doc.RootElement.TryGetProperty("tendencia", out var tendencia))
            {
                return TextoOuEstavel(tendencia);
            }

            if (doc.RootElement.TryGetProperty("trend", out var trend))
            {
                return TextoOuEstavel(trend);
            }

            return Estavel;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return PorVariacaoDeOee(oee, oeePeriodoAnterior);
        }
    }

    public static string PorVariacaoDeOee(double oee, double? oeePeriodoAnterior)
    {
        if (oeePeriodoAnterior is not { } anterior) return Estavel;
        if (oee > anterior + ToleranciaOee) return Melhora;
        if (oee < anterior - ToleranciaOee) return Queda;
        return Estavel;
    }

    private static string TextoOuEstavel(JsonElement elemento)
    {
        // Um valor que não é texto é tratado como JSON ilegível (mesmo efeito do legado: GetString lança).
        var texto = elemento.GetString();
        return string.IsNullOrWhiteSpace(texto) ? Estavel : texto;
    }
}

/// <summary>Plano de ação em aberto: não concluído e com status diferente de CONCLUIDO/CANCELADO.</summary>
public static class RegraPlanoAcao
{
    public static bool EstaAberto(bool concluido, string? status)
    {
        if (concluido) return false;
        var st = (status ?? string.Empty).Trim().ToUpperInvariant();
        return st != "CONCLUIDO" && st != "CANCELADO";
    }
}

/// <summary>Níveis hierárquicos N1 a N5.</summary>
public static partial class NivelHierarquico
{
    public static readonly string[] Aceitos = ["N1", "N2", "N3", "N4", "N5"];

    [GeneratedRegex("^N[1-5]$")]
    private static partial Regex Formato();

    public static bool TentarNormalizar(string? texto, out string nivel)
    {
        nivel = (texto ?? string.Empty).Trim().ToUpperInvariant();
        return Formato().IsMatch(nivel);
    }

    public static int Ordem(string? nivel) => TentarNormalizar(nivel, out var n) ? n[1] - '0' : 0;
}

/// <summary>Turnos (filtro herdado do legado): A/MANHA 06–14h, B/TARDE 14–22h, C/NOITE 22–06h.</summary>
public enum Turno
{
    Manha,
    Tarde,
    Noite
}

public static class RegraTurno
{
    /// <summary>Valor desconhecido é ignorado (sem filtro), como no legado.</summary>
    public static Turno? Ler(string? texto) => (texto ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "A" or "MANHA" or "MANHÃ" => Turno.Manha,
        "B" or "TARDE" => Turno.Tarde,
        "C" or "NOITE" => Turno.Noite,
        _ => null
    };

    public static (int HoraInicial, int HoraFinal) Faixa(Turno turno) => turno switch
    {
        Turno.Manha => (6, 14),
        Turno.Tarde => (14, 22),
        _ => (22, 6)
    };
}
