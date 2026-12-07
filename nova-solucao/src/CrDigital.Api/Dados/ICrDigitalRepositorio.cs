using CrDigital.Api.Aplicacao;

namespace CrDigital.Api.Dados;

/// <summary>Leitura do banco do CR Digital. Uma instância por requisição (conta as consultas executadas).</summary>
public interface ICrDigitalRepositorio
{
    /// <summary>Instruções SQL executadas por esta instância (devolvido em "consultas_sql").</summary>
    int ConsultasExecutadas { get; }

    Task<IReadOnlyList<LinhaReuniao>> ListarReunioesAsync(FiltroReunioes filtro, CancellationToken ct);

    /// <summary>Null quando a planta não existe.</summary>
    Task<DadosDashboard?> CarregarDashboardAsync(int plantaId, int quantidadeSnapshots, CancellationToken ct);

    Task<DadosPiaps> ListarPiapsAsync(FiltroPiaps filtro, CancellationToken ct);

    Task<IReadOnlyList<LinhaEscalonamento>> ListarEscalonamentosAsync(FiltroEscalonamentos filtro, CancellationToken ct);

    /// <summary>Null quando a reunião não existe.</summary>
    Task<DadosResumoReuniao?> CarregarResumoReuniaoAsync(long reuniaoId, CancellationToken ct);
}

public interface IVerificadorBanco
{
    Task<bool> EstaDisponivelAsync(CancellationToken ct);
}
