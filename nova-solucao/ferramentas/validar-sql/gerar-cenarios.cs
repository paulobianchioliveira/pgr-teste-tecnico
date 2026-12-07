#:project ../../src/CrDigital.Api/CrDigital.Api.csproj
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true
using System.Text.Json;
using CrDigital.Api.Aplicacao;
using CrDigital.Api.Dados;
using CrDigital.Api.Dominio;

// Gera o SQL de cada cenário (o mesmo texto que o repositório executa, vindo de ConsultasSql), com os parâmetros
// em literal, para ser executado no PGlite pelo script validar.mjs. Só para validação local sem Docker:
// a API sempre executa com parâmetros. Uso: ver ferramentas/validar-sql/README.md.
static Paginacao P(int limite = 12, long? apos = null) => new(limite, apos);

var cenarios = new List<(string Nome, ComandoSql Cmd)>
{
    ("reunioes", ConsultasSql.ListarReunioes(new(null, null, null, P()))),
    ("reunioes_planta2", ConsultasSql.ListarReunioes(new(2, null, null, P()))),
    ("reunioes_nivelN2", ConsultasSql.ListarReunioes(new(null, "N2", null, P()))),
    ("reunioes_turnoA", ConsultasSql.ListarReunioes(new(null, null, Turno.Manha, P()))),
    ("reunioes_turnoB", ConsultasSql.ListarReunioes(new(null, null, Turno.Tarde, P()))),
    ("reunioes_turnoC", ConsultasSql.ListarReunioes(new(null, null, Turno.Noite, P()))),
    ("reunioes_apos2", ConsultasSql.ListarReunioes(new(null, null, null, P(12, 2)))),
    ("reunioes_limite2", ConsultasSql.ListarReunioes(new(1, "N1", null, P(2)))),
    ("dashboard1", ConsultasSql.CarregarDashboard(1, 10)),
    ("dashboard1_dias1", ConsultasSql.CarregarDashboard(1, 1)),
    ("dashboard999", ConsultasSql.CarregarDashboard(999, 10)),
    ("piaps", ConsultasSql.ListarPiaps(new(null, null, P()))),
    ("piaps_top3", ConsultasSql.ListarPiaps(new(null, true, P()))),
    ("piaps_nao_top3", ConsultasSql.ListarPiaps(new(null, false, P()))),
    ("piaps_concluido", ConsultasSql.ListarPiaps(new("CONCLUIDO", null, P()))),
    ("piaps_pagina", ConsultasSql.ListarPiaps(new(null, null, P(1, 1)))),
    ("piaps_filhos", ConsultasSql.CarregarFilhosDosPiaps([1, 2, 3])),
    ("escalonamentos", ConsultasSql.ListarEscalonamentos(new(null, null, P(15)))),
    ("escalonamentos_N2_N4", ConsultasSql.ListarEscalonamentos(new("N2", "N4", P(15)))),
    ("resumo1", ConsultasSql.CarregarResumoReuniao(1)),
    ("resumo999", ConsultasSql.CarregarResumoReuniao(999)),
};

string Literal(object? v) => v switch
{
    null => "NULL",
    bool b => b ? "TRUE" : "FALSE",
    string s => "'" + s.Replace("'", "''") + "'",
    long[] arr => "ARRAY[" + string.Join(",", arr) + "]::bigint[]",
    IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
    _ => throw new InvalidOperationException(v.GetType().Name)
};

var saida = cenarios.Select(c => new
{
    nome = c.Nome,
    instrucoes = c.Cmd.Instrucoes,
    sql = System.Text.RegularExpressions.Regex.Replace(c.Cmd.Texto, @"@(\w+)", m =>
        c.Cmd.Parametros.TryGetValue(m.Groups[1].Value, out var v) ? Literal(v) : throw new InvalidOperationException("param " + m.Value))
});

File.WriteAllText(args[0], JsonSerializer.Serialize(saida, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"{cenarios.Count} cenários gravados em {args[0]}");
