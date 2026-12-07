namespace CrDigital.Api.Dados;

// Linhas como chegam do banco (Dapper, colunas snake_case -> propriedades). Colunas que podem vir nulas são
// anuláveis: os valores padrão de exibição são decididos no serviço, não no SQL, para poderem ser testados sem banco.
// Datas já vêm formatadas pelo PostgreSQL (to_char), no mesmo formato do legado.

public sealed class LinhaReuniao
{
    public long Id { get; init; }
    public int? PlantaId { get; init; }
    public bool PlantaExiste { get; init; }
    public string? PlantaNome { get; init; }
    public string? PlantaCodigo { get; init; }
    public string? Nivel { get; init; }
    public string? DataReuniao { get; init; }
    public string? DiaSemana { get; init; }
    public string? Inicio { get; init; }
    public string? Fim { get; init; }
    public string? Status { get; init; }
    public int? CampoTimerSegundos { get; init; }
    public string? ResumoTexto { get; init; }
    public int TotalParticipantes { get; init; }
    public int TotalPresentes { get; init; }
    public int TotalPiaps { get; init; }
    public int TotalPlanosAbertos { get; init; }
}

public sealed class LinhaPlanta
{
    public int Id { get; init; }
    public string? Nome { get; init; }
    public string? Codigo { get; init; }
}

public sealed class LinhaSnapshot
{
    public long Id { get; init; }
    public int? PlantaId { get; init; }
    public string? Periodo { get; init; }
    public double? Delay { get; init; }
    public double? SpeedLoss { get; init; }
    public double? Waste { get; init; }
    public double? Oee { get; init; }
    public string? KpiJson { get; init; }
    public bool? Recalculado { get; init; }
}

/// <summary>Medição de indicador com a definição do indicador e a meta do período já resolvidas por JOIN.</summary>
public sealed class LinhaMedicao
{
    public string? Periodo { get; init; }
    public long MedicaoId { get; init; }
    public int? IndicadorId { get; init; }
    public bool IndicadorExiste { get; init; }
    public string? Nome { get; init; }
    public string? Unidade { get; init; }
    public double? MetaPadrao { get; init; }
    public double? LimiteVerde { get; init; }
    public double? LimiteAmarelo { get; init; }
    public double? Real { get; init; }
    public double? Acumulado { get; init; }
    public string? OverrideValor { get; init; }
    public string? Origem { get; init; }
    public bool ExisteMetaPeriodo { get; init; }
    public string? MetaValor { get; init; }
    public string? TipoPeriodo { get; init; }
}

public sealed class LinhaPiap
{
    public long Id { get; init; }
    public int? PlantaId { get; init; }
    public long? ReuniaoId { get; init; }
    public int? CriadoPor { get; init; }
    public bool AutorExiste { get; init; }
    public string? AutorNome { get; init; }
    public string? AutorCargo { get; init; }
    public string? Problema { get; init; }
    public string? Impacto { get; init; }
    public string? AcaoImediata { get; init; }
    public bool? Top3 { get; init; }
    public bool? GoAndSee { get; init; }
    public bool? SuporteSolicitado { get; init; }
    public string? Status { get; init; }
    public string? CriadoEm { get; init; }
}

public sealed class LinhaEscalonamento
{
    public long Id { get; init; }
    public long? PiapId { get; init; }
    public string? NivelOrigem { get; init; }
    public string? NivelDestino { get; init; }
    public long? CampoEscalonadoId { get; init; }
    public string? Motivo { get; init; }
    public string? CriadoEm { get; init; }

    // Preenchidos só na listagem /api/escalonamentos (JOINs com o escalonamento anterior e o PIAP)
    public long? AnteriorId { get; init; }
    public string? AnteriorNivelOrigem { get; init; }
    public string? AnteriorNivelDestino { get; init; }
    public bool PiapExiste { get; init; }
    public string? PiapProblema { get; init; }
    public string? PiapStatus { get; init; }
    public int? PiapPlantaId { get; init; }
}

public sealed class LinhaComentario
{
    public long Id { get; init; }
    public long? EntidadeId { get; init; }
    public string? Autor { get; init; }
    public string? Texto { get; init; }
    public string? CriadoEm { get; init; }
}

public sealed class LinhaParticipante
{
    public int PessoaId { get; init; }
    public bool PessoaExiste { get; init; }
    public string? Nome { get; init; }
    public string? Email { get; init; }
    public string? Cargo { get; init; }
    public bool? Presente { get; init; }
    public string? Papel { get; init; }
}

public sealed class LinhaPilar
{
    public int PilarId { get; init; }
    public bool PilarExiste { get; init; }
    public string? Descricao { get; init; }
    public int? Ordem { get; init; }
    public int? TimerSegundos { get; init; }
    public string? Observacao { get; init; }
}

public sealed class LinhaPlano
{
    public long Id { get; init; }
    public int? DonoId { get; init; }
    public bool DonoExiste { get; init; }
    public string? DonoNome { get; init; }
    public string? DonoCargo { get; init; }
    public string? Descricao { get; init; }
    public string? Prazo { get; init; }
    public string? Status { get; init; }
    public string? Semaforo { get; init; }
    public bool? Concluido { get; init; }
}

public sealed record DadosDashboard(
    LinhaPlanta Planta,
    IReadOnlyList<LinhaSnapshot> Snapshots,
    IReadOnlyList<LinhaMedicao> Medicoes);

public sealed record DadosPiaps(
    IReadOnlyList<LinhaPiap> Piaps,
    IReadOnlyList<LinhaEscalonamento> Escalonamentos,
    IReadOnlyList<LinhaComentario> Comentarios);

public sealed record DadosResumoReuniao(
    LinhaReuniao Reuniao,
    IReadOnlyList<LinhaParticipante> Participantes,
    IReadOnlyList<LinhaPilar> Pilares,
    IReadOnlyList<LinhaMedicao> Indicadores,
    IReadOnlyList<LinhaPlano> Planos,
    IReadOnlyList<LinhaComentario> ComentariosPlanos,
    IReadOnlyList<LinhaPiap> Piaps,
    IReadOnlyList<LinhaEscalonamento> Escalonamentos,
    IReadOnlyList<LinhaComentario> ComentariosReuniao);
