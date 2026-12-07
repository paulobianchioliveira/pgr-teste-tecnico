using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using CrDigital.Api.Dados;
using CrDigital.Api.Infra;
using CrDigital.Tests.Apoio;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace CrDigital.Tests.Api;

/// <summary>API de ponta a ponta (roteamento, validação, serialização, erros) com o banco substituído por um falso.</summary>
public class ApiTests : IDisposable
{
    private readonly RepositorioFalso _repo = new();
    private readonly VerificadorBancoFalso _verificador = new();
    private readonly WebApplicationFactory<Program> _fabrica;
    private readonly HttpClient _cliente;

    public ApiTests()
    {
        _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("CRDIGITAL_APLICAR_INDICES", "false");
            b.ConfigureTestServices(s =>
            {
                s.RemoveAll<IHostedService>();
                s.RemoveAll<ICrDigitalRepositorio>();
                s.AddSingleton<ICrDigitalRepositorio>(_repo);
                s.RemoveAll<IVerificadorBanco>();
                s.AddSingleton<IVerificadorBanco>(_verificador);
            });
        });
        _cliente = _fabrica.CreateClient();
    }

    public void Dispose()
    {
        _cliente.Dispose();
        _fabrica.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task<(HttpStatusCode Status, JsonElement Corpo)> Get(string url)
    {
        var resposta = await _cliente.GetAsync(url);
        var corpo = await resposta.Content.ReadFromJsonAsync<JsonElement>();
        return (resposta.StatusCode, corpo);
    }

    [Fact]
    public async Task Health_ok()
    {
        var (status, corpo) = await Get("/health");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("ok", corpo.GetProperty("status").GetString());
        Assert.Equal("cr-digital", corpo.GetProperty("servico").GetString());
    }

    [Fact]
    public async Task Health_com_banco_fora_eh_503()
    {
        _verificador.Falha = new NpgsqlException("connection refused", new SocketException());
        var (status, corpo) = await Get("/health");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("offline", corpo.GetProperty("banco").GetString());
    }

    [Fact]
    public async Task Reunioes_em_snake_case_com_metadados()
    {
        _repo.Reunioes.Add(new LinhaReuniao { Id = 1, PlantaId = 1, PlantaExiste = true, PlantaNome = "Unidade Industrial Alfa", PlantaCodigo = "PL-01", Nivel = "N1", TotalPlanosAbertos = 2 });

        var (status, corpo) = await Get("/api/reunioes?plantaId=1&nivel=n1&turno=A");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(1, corpo.GetProperty("total").GetInt32());
        Assert.Equal(1, corpo.GetProperty("consultas_sql").GetInt32());
        Assert.True(corpo.TryGetProperty("tempo_ms", out _));
        var item = corpo.GetProperty("itens")[0];
        Assert.Equal("Unidade Industrial Alfa (PL-01)", item.GetProperty("planta_nome").GetString());
        Assert.Equal(2, item.GetProperty("total_planos_abertos").GetInt32());
        Assert.Equal(1, _repo.UltimoFiltroReunioes?.PlantaId);
        Assert.Equal("N1", _repo.UltimoFiltroReunioes?.Nivel);
    }

    [Fact]
    public async Task Json_mantem_acentos_legiveis()
    {
        _repo.Reunioes.Add(new LinhaReuniao { Id = 1, ResumoTexto = "Síntese da reunião" });
        var texto = await _cliente.GetStringAsync("/api/reunioes");
        Assert.Contains("Síntese da reunião", texto);
    }

    [Theory]
    [InlineData("/api/reunioes?plantaId=abc", "plantaId inválido")]
    [InlineData("/api/reunioes?nivel=N9", "nivel inválido")]
    [InlineData("/api/reunioes?limite=500", "limite inválido")]
    [InlineData("/api/piaps?status=ABERTO'--", "Filtro de status inválido")]
    [InlineData("/api/escalonamentos?nivelOrigem=N0", "nivelOrigem inválido")]
    [InlineData("/api/escalonamentos?nivelDestino=x", "nivelDestino inválido")]
    [InlineData("/api/dashboard/abc", "ID de planta inválido")]
    [InlineData("/api/reunioes/1x/resumo", "ID de reunião inválido")]
    public async Task Parametro_invalido_eh_400_com_mensagem(string url, string mensagem)
    {
        var (status, corpo) = await Get(url);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal(mensagem, corpo.GetProperty("erro").GetString());
    }

    [Fact]
    public async Task Resumo_de_reuniao_inexistente_eh_404_descritivo()
    {
        var (status, corpo) = await Get("/api/reunioes/123456/resumo");
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("Reunião não encontrada", corpo.GetProperty("erro").GetString());
        Assert.Equal(123456, corpo.GetProperty("id").GetInt64());
    }

    [Fact]
    public async Task Dashboard_de_planta_inexistente_eh_404()
    {
        var (status, corpo) = await Get("/api/dashboard/42");
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("Planta não encontrada", corpo.GetProperty("erro").GetString());
    }

    [Fact]
    public async Task Dashboard_repassa_a_janela_de_dias()
    {
        _repo.Dashboard = new DadosDashboard(new LinhaPlanta { Id = 3, Nome = "Gama", Codigo = "PL-03" }, [], []);
        var (status, corpo) = await Get("/api/dashboard/3?dias=5");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("PL-03", corpo.GetProperty("planta").GetProperty("codigo").GetString());
        Assert.Equal((3, 5), _repo.UltimoDashboard);
    }

    [Fact]
    public async Task Rota_desconhecida_eh_404_json()
    {
        var (status, corpo) = await Get("/api/nao-existe");
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("Rota não encontrada", corpo.GetProperty("erro").GetString());
        Assert.Equal("/api/nao-existe", corpo.GetProperty("caminho").GetString());
    }

    [Fact]
    public async Task Metodo_diferente_de_get_eh_405()
    {
        var resposta = await _cliente.PostAsync("/api/reunioes", null);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, resposta.StatusCode);
        var corpo = await resposta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("POST", corpo.GetProperty("metodo_recebido").GetString());
    }

    [Fact]
    public async Task Erro_inesperado_eh_500_sem_vazar_detalhes()
    {
        _repo.Falha = new InvalidOperationException("senha=pgr_dev_password host=db-interno");

        var resposta = await _cliente.GetAsync("/api/piaps");
        var texto = await resposta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, resposta.StatusCode);
        Assert.Contains("Erro interno", texto);
        Assert.Contains("rastreio", texto);
        Assert.DoesNotContain("pgr_dev_password", texto);
    }

    [Fact]
    public async Task Banco_indisponivel_durante_consulta_eh_503()
    {
        _repo.Falha = new NpgsqlException("Failed to connect", new SocketException((int)SocketError.ConnectionRefused));

        var (status, corpo) = await Get("/api/escalonamentos");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("Banco de dados indisponível", corpo.GetProperty("erro").GetString());
    }

    [Fact]
    public void Classificacao_de_falha_de_banco()
    {
        Assert.True(TratamentoErros.EhBancoIndisponivel(new TimeoutException()));
        Assert.True(TratamentoErros.EhBancoIndisponivel(new InvalidOperationException("x", new NpgsqlException("y", new TimeoutException()))));
        Assert.False(TratamentoErros.EhBancoIndisponivel(new InvalidOperationException()));
        Assert.False(TratamentoErros.EhBancoIndisponivel(null));
    }
}
