using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using CrDigital.Api.Aplicacao;
using CrDigital.Api.Dados;
using CrDigital.Api.Endpoints;
using CrDigital.Api.Infra;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Porta: PORT (ou --port), padrão 3300, como no legado.
var porta = builder.Configuration["PORT"];
builder.WebHost.UseUrls($"http://*:{(string.IsNullOrWhiteSpace(porta) ? "3300" : porta.Trim())}");

builder.Services.ConfigureHttpJsonOptions(opcoes =>
{
    opcoes.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    // Acentos legíveis no JSON ("Reunião" em vez de "Reunião"); caracteres de HTML continuam escapados.
    opcoes.SerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All);
});

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(ConfiguracaoBanco.MontarConnectionString(builder.Configuration)));
builder.Services.AddScoped<ICrDigitalRepositorio, CrDigitalRepositorio>();
builder.Services.AddSingleton<IVerificadorBanco, VerificadorBanco>();
builder.Services.AddScoped<CrDigitalServico>();

if (ConfiguracaoBanco.AplicarIndicesNaSubida(builder.Configuration))
{
    builder.Services.AddHostedService<AplicadorIndices>();
}

var app = builder.Build();

app.UsarTratamentoErros();
app.MapearCrDigital();
app.MapearRotaNaoEncontrada();

app.Run();

public partial class Program;
