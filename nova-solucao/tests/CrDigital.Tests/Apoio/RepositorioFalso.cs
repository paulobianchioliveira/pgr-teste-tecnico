using CrDigital.Api.Aplicacao;
using CrDigital.Api.Dados;

namespace CrDigital.Tests.Apoio;

/// <summary>Repositório em memória para testar serviço e API sem banco. Também pode simular falhas.</summary>
public sealed class RepositorioFalso : ICrDigitalRepositorio
{
    public List<LinhaReuniao> Reunioes { get; } = [];
    public DadosDashboard? Dashboard { get; set; }
    public DadosPiaps Piaps { get; set; } = new([], [], []);
    public List<LinhaEscalonamento> Escalonamentos { get; } = [];
    public DadosResumoReuniao? Resumo { get; set; }
    public Exception? Falha { get; set; }

    public FiltroReunioes? UltimoFiltroReunioes { get; private set; }
    public (int PlantaId, int Snapshots)? UltimoDashboard { get; private set; }

    public int ConsultasExecutadas { get; private set; }

    public Task<IReadOnlyList<LinhaReuniao>> ListarReunioesAsync(FiltroReunioes filtro, CancellationToken ct)
    {
        Executar(1);
        UltimoFiltroReunioes = filtro;
        return Task.FromResult<IReadOnlyList<LinhaReuniao>>(Reunioes.Take(filtro.Pagina.Limite).ToList());
    }

    public Task<DadosDashboard?> CarregarDashboardAsync(int plantaId, int quantidadeSnapshots, CancellationToken ct)
    {
        Executar(3);
        UltimoDashboard = (plantaId, quantidadeSnapshots);
        return Task.FromResult(Dashboard?.Planta.Id == plantaId ? Dashboard : null);
    }

    public Task<DadosPiaps> ListarPiapsAsync(FiltroPiaps filtro, CancellationToken ct)
    {
        Executar(3);
        return Task.FromResult(Piaps);
    }

    public Task<IReadOnlyList<LinhaEscalonamento>> ListarEscalonamentosAsync(FiltroEscalonamentos filtro, CancellationToken ct)
    {
        Executar(1);
        return Task.FromResult<IReadOnlyList<LinhaEscalonamento>>(Escalonamentos);
    }

    public Task<DadosResumoReuniao?> CarregarResumoReuniaoAsync(long reuniaoId, CancellationToken ct)
    {
        Executar(9);
        return Task.FromResult(Resumo?.Reuniao.Id == reuniaoId ? Resumo : null);
    }

    private void Executar(int instrucoes)
    {
        if (Falha is not null) throw Falha;
        ConsultasExecutadas += instrucoes;
    }
}

public sealed class VerificadorBancoFalso : IVerificadorBanco
{
    public bool Disponivel { get; set; } = true;
    public Exception? Falha { get; set; }

    public Task<bool> EstaDisponivelAsync(CancellationToken ct) =>
        Falha is not null ? Task.FromException<bool>(Falha) : Task.FromResult(Disponivel);
}
