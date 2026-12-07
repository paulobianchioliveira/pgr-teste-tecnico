using System.Diagnostics;
using CrDigital.Api.Contratos;
using CrDigital.Api.Dados;
using CrDigital.Api.Dominio;

namespace CrDigital.Api.Aplicacao;

/// <summary>
/// Monta as respostas a partir das linhas do repositório, aplicando as regras de domínio
/// (semáforo, override, meta, tendência) e os valores padrão de exibição do legado.
/// Sem estado estático: o legado guardava caches e "históricos" globais em memória, sem limite claro e sem uso na resposta.
/// </summary>
public sealed class CrDigitalServico(ICrDigitalRepositorio repositorio)
{
    public async Task<ListaPaginada<ReuniaoListagem>> ListarReunioesAsync(FiltroReunioes filtro, CancellationToken ct)
    {
        var cronometro = Stopwatch.StartNew();
        var linhas = await repositorio.ListarReunioesAsync(filtro, ct);

        var itens = linhas.Select(r => new ReuniaoListagem(
            r.Id,
            r.PlantaId ?? 0,
            NomePlanta(r),
            r.Nivel ?? "N1",
            r.DataReuniao ?? "",
            r.DiaSemana ?? "",
            r.Inicio ?? "",
            r.Fim ?? "",
            r.Status ?? "ABERTA",
            r.CampoTimerSegundos ?? 0,
            r.ResumoTexto ?? "",
            r.TotalParticipantes,
            r.TotalPresentes,
            r.TotalPiaps,
            r.TotalPlanosAbertos)).ToList();

        return Paginar(itens, filtro.Pagina, i => i.Id, cronometro);
    }

    public async Task<Dashboard?> MontarDashboardAsync(int plantaId, int quantidadeSnapshots, CancellationToken ct)
    {
        var cronometro = Stopwatch.StartNew();
        var dados = await repositorio.CarregarDashboardAsync(plantaId, quantidadeSnapshots, ct);
        if (dados is null)
        {
            return null;
        }

        var medicoesPorPeriodo = dados.Medicoes
            .GroupBy(m => m.Periodo ?? "")
            .ToDictionary(g => g.Key, g => (IReadOnlyList<KpiDashboard>)g.Select(MontarKpiDashboard).ToList());

        var snapshots = new List<SnapshotDashboard>(dados.Snapshots.Count);
        for (var i = 0; i < dados.Snapshots.Count; i++)
        {
            var s = dados.Snapshots[i];
            // Snapshots vêm do mais recente ao mais antigo: o "anterior no tempo" é o próximo da lista.
            double? oeeAnterior = i + 1 < dados.Snapshots.Count ? dados.Snapshots[i + 1].Oee ?? 0 : null;
            var oee = s.Oee ?? 0;
            var periodo = s.Periodo ?? "";

            snapshots.Add(new SnapshotDashboard(
                s.Id,
                s.PlantaId ?? 0,
                periodo,
                s.Delay ?? 0,
                s.SpeedLoss ?? 0,
                s.Waste ?? 0,
                oee,
                RegraTendencia.Determinar(s.KpiJson, oee, oeeAnterior),
                s.Recalculado ?? false,
                medicoesPorPeriodo.GetValueOrDefault(periodo) ?? []));
        }

        return new Dashboard(
            new PlantaResumo(dados.Planta.Id, dados.Planta.Nome ?? "Planta", dados.Planta.Codigo ?? "N/A"),
            cronometro.ElapsedMilliseconds,
            repositorio.ConsultasExecutadas,
            snapshots);
    }

    public async Task<ListaPaginada<PiapListagem>> ListarPiapsAsync(FiltroPiaps filtro, CancellationToken ct)
    {
        var cronometro = Stopwatch.StartNew();
        var dados = await repositorio.ListarPiapsAsync(filtro, ct);

        var escalonamentosPorPiap = dados.Escalonamentos.ToLookup(e => e.PiapId ?? 0);
        var comentariosPorPiap = dados.Comentarios.ToLookup(c => c.EntidadeId ?? 0);

        var itens = dados.Piaps.Select(p => new PiapListagem(
            p.Id,
            p.PlantaId ?? 0,
            p.ReuniaoId ?? 0,
            p.AutorExiste ? new PessoaResumo(p.CriadoPor ?? 0, p.AutorNome, p.AutorCargo) : null,
            p.Problema ?? "",
            p.Impacto ?? "",
            p.AcaoImediata ?? "",
            p.Top3 ?? false,
            p.GoAndSee ?? false,
            p.SuporteSolicitado ?? false,
            p.Status ?? "",
            p.CriadoEm ?? "",
            escalonamentosPorPiap[p.Id].Select(e => new EscalonamentoDoPiap(
                e.Id, e.NivelOrigem ?? "", e.NivelDestino ?? "", e.CampoEscalonadoId, e.Motivo ?? "", e.CriadoEm ?? "")).ToList(),
            comentariosPorPiap[p.Id].Select(MontarComentarioComAutor).ToList())).ToList();

        return Paginar(itens, filtro.Pagina, i => i.Id, cronometro);
    }

    public async Task<ListaPaginada<EscalonamentoListagem>> ListarEscalonamentosAsync(FiltroEscalonamentos filtro, CancellationToken ct)
    {
        var cronometro = Stopwatch.StartNew();
        var linhas = await repositorio.ListarEscalonamentosAsync(filtro, ct);

        var itens = linhas.Select(e => new EscalonamentoListagem(
            e.Id,
            e.PiapId ?? 0,
            e.NivelOrigem ?? "",
            e.NivelDestino ?? "",
            e.CampoEscalonadoId,
            e.AnteriorId is { } anteriorId ? new EscalonamentoAnterior(anteriorId, e.AnteriorNivelOrigem, e.AnteriorNivelDestino) : null,
            e.Motivo ?? "",
            e.CriadoEm ?? "",
            e.PiapExiste ? new PiapDoEscalonamento(e.PiapProblema, e.PiapStatus, e.PiapPlantaId ?? 0) : null)).ToList();

        return Paginar(itens, filtro.Pagina, i => i.Id, cronometro);
    }

    public async Task<ResumoReuniao?> MontarResumoReuniaoAsync(long reuniaoId, CancellationToken ct)
    {
        var cronometro = Stopwatch.StartNew();
        var dados = await repositorio.CarregarResumoReuniaoAsync(reuniaoId, ct);
        if (dados is null)
        {
            return null;
        }

        var r = dados.Reuniao;
        var reuniao = new ReuniaoCadastro(
            r.Id,
            r.PlantaId ?? 0,
            r.PlantaExiste ? new PlantaNomeCodigo(r.PlantaNome, r.PlantaCodigo) : null,
            r.Nivel ?? "N1",
            r.DataReuniao ?? "",
            r.DiaSemana ?? "",
            r.Inicio ?? "",
            r.Fim ?? "",
            r.Status ?? "",
            r.CampoTimerSegundos ?? 0,
            r.ResumoTexto ?? "");

        var participantes = dados.Participantes.Select(p => new ParticipanteReuniao(
            p.PessoaId,
            p.PessoaExiste ? p.Nome ?? "Desconhecido" : "Desconhecido",
            p.Email,
            p.Cargo,
            p.Presente ?? false,
            p.Papel ?? "PARTICIPANTE")).ToList();

        var pilares = dados.Pilares.Select(p => new PilarReuniao(
            p.PilarId,
            p.PilarExiste ? p.Descricao ?? "Pilar" : "Pilar",
            p.Ordem ?? 0,
            p.TimerSegundos ?? 0,
            p.Observacao ?? "")).ToList();

        var indicadores = dados.Indicadores.Select(MontarIndicadorReuniao).ToList();

        var comentariosPorPlano = dados.ComentariosPlanos.ToLookup(c => c.EntidadeId ?? 0);
        var planos = dados.Planos.Select(p => new PlanoAcaoReuniao(
            p.Id,
            p.DonoExiste ? new PessoaResumo(p.DonoId ?? 0, p.DonoNome, p.DonoCargo) : null,
            p.Descricao ?? "",
            p.Prazo ?? "",
            p.Status ?? "",
            p.Semaforo ?? "",
            p.Concluido ?? false,
            comentariosPorPlano[p.Id].Select(c => new ComentarioSimples(c.Texto, c.CriadoEm ?? "")).ToList())).ToList();

        var escalonamentosPorPiap = dados.Escalonamentos.ToLookup(e => e.PiapId ?? 0);
        var piaps = dados.Piaps.Select(p => new PiapReuniao(
            p.Id,
            p.CriadoPor ?? 0,
            p.Problema,
            p.Impacto,
            p.AcaoImediata,
            p.Top3 ?? false,
            p.GoAndSee ?? false,
            p.SuporteSolicitado ?? false,
            p.Status,
            p.CriadoEm ?? "",
            escalonamentosPorPiap[p.Id].Select(e => new EscalonamentoResumo(
                e.Id, e.NivelOrigem ?? "", e.NivelDestino ?? "", e.CampoEscalonadoId, e.Motivo ?? "")).ToList())).ToList();

        return new ResumoReuniao(
            cronometro.ElapsedMilliseconds,
            repositorio.ConsultasExecutadas,
            reuniao,
            pilares.Sum(p => p.TimerSegundos),
            participantes,
            pilares,
            indicadores,
            planos,
            piaps,
            dados.ComentariosReuniao.Select(MontarComentarioComAutor).ToList());
    }

    // ------------------------------------------------------------------ montagem compartilhada

    internal static string NomePlanta(LinhaReuniao r) =>
        r.PlantaExiste ? $"{r.PlantaNome ?? "Planta"} ({r.PlantaCodigo ?? "N/A"})" : $"Unidade #{r.PlantaId ?? 0}";

    internal static KpiDashboard MontarKpiDashboard(LinhaMedicao m)
    {
        var apuracao = Apurar(m);
        return new KpiDashboard(
            m.MedicaoId,
            m.IndicadorId ?? 0,
            apuracao.Nome,
            apuracao.Unidade,
            apuracao.Real,
            m.Acumulado ?? 0,
            apuracao.Override,
            apuracao.Efetivo,
            apuracao.Meta,
            apuracao.TipoPeriodo,
            m.Origem ?? "SISTEMA",
            apuracao.Semaforo);
    }

    internal static IndicadorReuniao MontarIndicadorReuniao(LinhaMedicao m)
    {
        var apuracao = Apurar(m);
        return new IndicadorReuniao(
            m.MedicaoId,
            m.IndicadorId ?? 0,
            apuracao.Nome,
            apuracao.Unidade,
            m.Periodo ?? "",
            apuracao.Real,
            m.Acumulado ?? 0,
            apuracao.Override,
            apuracao.Efetivo,
            apuracao.Meta,
            apuracao.TipoPeriodo,
            m.Origem ?? "SISTEMA",
            apuracao.Semaforo);
    }

    private sealed record Apuracao(
        string Nome, string Unidade, double Real, double? Override, double Efetivo, double Meta, string TipoPeriodo, string Semaforo);

    /// <summary>Uma única apuração para dashboard e resumo de reunião (no legado eram duas, com regras diferentes).</summary>
    private static Apuracao Apurar(LinhaMedicao m)
    {
        var real = m.Real ?? 0;
        var (ov, efetivo) = RegraValorEfetivo.Calcular(real, m.OverrideValor);
        var (meta, tipoPeriodo) = RegraMeta.Resolver(
            m.ExisteMetaPeriodo, m.MetaValor, m.TipoPeriodo, m.IndicadorExiste ? m.MetaPadrao ?? 0 : null);

        if (!m.IndicadorExiste)
        {
            // Indicador sem cadastro: sem limites para classificar; mantém o comportamento do legado.
            return new Apuracao("Desconhecido", "%", real, ov, efetivo, meta, tipoPeriodo, Semaforo.Verde);
        }

        var nome = m.Nome ?? "Desconhecido";
        var semaforo = RegraSemaforoKpi.Classificar(nome, efetivo, m.LimiteVerde ?? 0, m.LimiteAmarelo ?? 0);
        return new Apuracao(nome, m.Unidade ?? "%", real, ov, efetivo, meta, tipoPeriodo, semaforo);
    }

    private static ComentarioComAutor MontarComentarioComAutor(LinhaComentario c) =>
        new(c.Id, c.Autor ?? "N/A", c.Texto, c.CriadoEm ?? "");

    private ListaPaginada<T> Paginar<T>(List<T> itens, Paginacao pagina, Func<T, long> id, Stopwatch cronometro) =>
        new(
            itens.Count,
            cronometro.ElapsedMilliseconds,
            repositorio.ConsultasExecutadas,
            itens.Count == pagina.Limite && itens.Count > 0 ? id(itens[^1]) : null,
            itens);
}
