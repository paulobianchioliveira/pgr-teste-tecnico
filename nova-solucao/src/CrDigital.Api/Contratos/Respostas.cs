namespace CrDigital.Api.Contratos;

// Contratos JSON da API. Os nomes viram snake_case na serialização (JsonNamingPolicy.SnakeCaseLower),
// reproduzindo as chaves do legado. Campos novos são só acréscimos (ver DECISOES.md).

public sealed record ListaPaginada<T>(
    int Total,
    long TempoMs,
    int ConsultasSql,
    long? ProximoAposId,
    IReadOnlyList<T> Itens);

// ---------- GET /api/reunioes ----------
public sealed record ReuniaoListagem(
    long Id,
    int PlantaId,
    string PlantaNome,
    string Nivel,
    string DataReuniao,
    string DiaSemana,
    string Inicio,
    string Fim,
    string Status,
    int CampoTimerSegundos,
    string ResumoTexto,
    int TotalParticipantes,
    int TotalPresentes,
    int TotalPiaps,
    int TotalPlanosAbertos);

// ---------- GET /api/dashboard/{plantaId} ----------
public sealed record PlantaResumo(int Id, string Nome, string Codigo);

public sealed record Dashboard(
    PlantaResumo Planta,
    long TempoMs,
    int ConsultasSql,
    IReadOnlyList<SnapshotDashboard> Snapshots);

public sealed record SnapshotDashboard(
    long Id,
    int PlantaId,
    string Periodo,
    double Delay,
    double SpeedLoss,
    double Waste,
    double Oee,
    string Tendencia,
    bool Recalculado,
    IReadOnlyList<KpiDashboard> Kpis);

public sealed record KpiDashboard(
    long MedicaoId,
    int IndicadorId,
    string Nome,
    string Unidade,
    double Real,
    double Acumulado,
    double? OverrideValor,
    double ValorEfetivo,
    double Meta,
    string TipoPeriodo,
    string Origem,
    string Semaforo);

// ---------- GET /api/piaps ----------
public sealed record PessoaResumo(int Id, string? Nome, string? Cargo);

public sealed record PiapListagem(
    long Id,
    int PlantaId,
    long ReuniaoId,
    PessoaResumo? CriadoPor,
    string Problema,
    string Impacto,
    string AcaoImediata,
    bool Top3,
    bool GoAndSee,
    bool SuporteSolicitado,
    string Status,
    string CriadoEm,
    IReadOnlyList<EscalonamentoDoPiap> Escalonamentos,
    IReadOnlyList<ComentarioComAutor> Comentarios);

public sealed record EscalonamentoDoPiap(
    long Id,
    string NivelOrigem,
    string NivelDestino,
    long? CampoEscalonadoId,
    string Motivo,
    string CriadoEm);

public sealed record ComentarioComAutor(long Id, string Autor, string? Texto, string CriadoEm);

// ---------- GET /api/escalonamentos ----------
public sealed record EscalonamentoAnterior(long Id, string? NivelOrigem, string? NivelDestino);

public sealed record PiapDoEscalonamento(string? Problema, string? Status, int PlantaId);

public sealed record EscalonamentoListagem(
    long Id,
    long PiapId,
    string NivelOrigem,
    string NivelDestino,
    long? CampoEscalonadoId,
    EscalonamentoAnterior? EscalonamentoAnterior,
    string Motivo,
    string CriadoEm,
    PiapDoEscalonamento? PiapResumo);

// ---------- GET /api/reunioes/{id}/resumo ----------
public sealed record ResumoReuniao(
    long TempoMs,
    int ConsultasSql,
    ReuniaoCadastro Reuniao,
    int TempoTotalPilaresSegundos,
    IReadOnlyList<ParticipanteReuniao> Participantes,
    IReadOnlyList<PilarReuniao> Pilares,
    IReadOnlyList<IndicadorReuniao> Indicadores,
    IReadOnlyList<PlanoAcaoReuniao> PlanosAcao,
    IReadOnlyList<PiapReuniao> Piaps,
    IReadOnlyList<ComentarioComAutor> Comentarios);

public sealed record PlantaNomeCodigo(string? Nome, string? Codigo);

public sealed record ReuniaoCadastro(
    long Id,
    int PlantaId,
    PlantaNomeCodigo? Planta,
    string Nivel,
    string DataReuniao,
    string DiaSemana,
    string Inicio,
    string Fim,
    string Status,
    int CampoTimerSegundos,
    string ResumoTexto);

public sealed record ParticipanteReuniao(int PessoaId, string Nome, string? Email, string? Cargo, bool Presente, string Papel);

public sealed record PilarReuniao(int PilarId, string Descricao, int Ordem, int TimerSegundos, string Observacao);

public sealed record IndicadorReuniao(
    long Id,
    int IndicadorId,
    string Nome,
    string Unidade,
    string Periodo,
    double Real,
    double Acumulado,
    double? OverrideValor,
    double ValorEfetivo,
    double Meta,
    string TipoPeriodo,
    string Origem,
    string Semaforo);

public sealed record ComentarioSimples(string? Texto, string CriadoEm);

public sealed record PlanoAcaoReuniao(
    long Id,
    PessoaResumo? Dono,
    string Descricao,
    string Prazo,
    string Status,
    string Semaforo,
    bool Concluido,
    IReadOnlyList<ComentarioSimples> Comentarios);

public sealed record EscalonamentoResumo(long Id, string NivelOrigem, string NivelDestino, long? CampoEscalonadoId, string Motivo);

public sealed record PiapReuniao(
    long Id,
    int CriadoPorId,
    string? Problema,
    string? Impacto,
    string? AcaoImediata,
    bool Top3,
    bool GoAndSee,
    bool SuporteSolicitado,
    string? Status,
    string CriadoEm,
    IReadOnlyList<EscalonamentoResumo> Escalonamentos);
