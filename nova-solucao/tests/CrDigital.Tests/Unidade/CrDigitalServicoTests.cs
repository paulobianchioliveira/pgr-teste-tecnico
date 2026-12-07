using CrDigital.Api.Aplicacao;
using CrDigital.Api.Dados;
using CrDigital.Tests.Apoio;

namespace CrDigital.Tests.Unidade;

public class CrDigitalServicoTests
{
    private readonly RepositorioFalso _repo = new();
    private CrDigitalServico Servico => new(_repo);

    private static LinhaMedicao Medicao(long id, string periodo, string nome, double real, string? ov = null,
        double verde = 4, double amarelo = 8, bool existeMeta = false, string? metaValor = null, string? tipo = null,
        bool indicadorExiste = true) => new()
    {
        MedicaoId = id,
        Periodo = periodo,
        IndicadorId = 1,
        IndicadorExiste = indicadorExiste,
        Nome = nome,
        Unidade = "%",
        MetaPadrao = 8,
        LimiteVerde = verde,
        LimiteAmarelo = amarelo,
        Real = real,
        Acumulado = 1,
        OverrideValor = ov,
        Origem = ov is null ? "TELEMETRIA" : "OVERRIDE_MANUAL",
        ExisteMetaPeriodo = existeMeta,
        MetaValor = metaValor,
        TipoPeriodo = tipo
    };

    [Fact]
    public async Task Listagem_de_reunioes_aplica_padroes_de_exibicao()
    {
        _repo.Reunioes.Add(new LinhaReuniao { Id = 1, PlantaId = 2, PlantaExiste = true, PlantaNome = "Beta", PlantaCodigo = "PL-02", Nivel = "N2", TotalParticipantes = 4, TotalPresentes = 3, TotalPiaps = 1, TotalPlanosAbertos = 2 });
        _repo.Reunioes.Add(new LinhaReuniao { Id = 2, PlantaId = 77, PlantaExiste = false });

        var lista = await Servico.ListarReunioesAsync(new FiltroReunioes(null, null, null, new Paginacao(12, null)), default);

        Assert.Equal(2, lista.Total);
        Assert.Equal(1, lista.ConsultasSql);
        Assert.Null(lista.ProximoAposId);

        var primeira = lista.Itens[0];
        Assert.Equal("Beta (PL-02)", primeira.PlantaNome);
        Assert.Equal((4, 3, 1, 2), (primeira.TotalParticipantes, primeira.TotalPresentes, primeira.TotalPiaps, primeira.TotalPlanosAbertos));

        var semPlanta = lista.Itens[1];
        Assert.Equal("Unidade #77", semPlanta.PlantaNome);
        Assert.Equal("N1", semPlanta.Nivel);
        Assert.Equal("ABERTA", semPlanta.Status);
        Assert.Equal("", semPlanta.Inicio);
        Assert.Equal(0, semPlanta.CampoTimerSegundos);
    }

    [Fact]
    public async Task Pagina_cheia_informa_o_cursor_da_proxima()
    {
        for (var i = 1; i <= 3; i++) _repo.Reunioes.Add(new LinhaReuniao { Id = i * 10 });

        var lista = await Servico.ListarReunioesAsync(new FiltroReunioes(null, null, null, new Paginacao(2, null)), default);

        Assert.Equal(2, lista.Total);
        Assert.Equal(20, lista.ProximoAposId);
    }

    [Fact]
    public async Task Dashboard_de_planta_inexistente_eh_nulo() =>
        Assert.Null(await Servico.MontarDashboardAsync(9, 10, default));

    [Fact]
    public async Task Dashboard_agrupa_medicoes_por_dia_e_calcula_semaforo_meta_e_override()
    {
        _repo.Dashboard = new DadosDashboard(
            new LinhaPlanta { Id = 1, Nome = "Alfa", Codigo = "PL-01" },
            [
                new LinhaSnapshot { Id = 30, PlantaId = 1, Periodo = "2026-01-10", Oee = 80, KpiJson = "{quebrado" },
                new LinhaSnapshot { Id = 20, PlantaId = 1, Periodo = "2026-01-09", Oee = 78, KpiJson = """{"tendencia":"QUEDA"}""" },
                new LinhaSnapshot { Id = 10, PlantaId = 1, Periodo = "2026-01-08", Oee = 90 }
            ],
            [
                Medicao(1, "2026-01-10", "Delay", 5, existeMeta: true, metaValor: "7,5", tipo: "MES"),
                Medicao(2, "2026-01-10", "OEE", 70, ov: "80,5", verde: 85, amarelo: 75),
                Medicao(3, "2026-01-09", "Waste", 1, verde: 2.5, amarelo: 5),
                Medicao(4, "2026-01-09", "X", 99, indicadorExiste: false)
            ]);

        var painel = await Servico.MontarDashboardAsync(1, 10, default);

        Assert.NotNull(painel);
        Assert.Equal(("Alfa", "PL-01"), (painel.Planta.Nome, painel.Planta.Codigo));
        Assert.Equal(3, painel.ConsultasSql);
        Assert.Equal([30L, 20L, 10L], painel.Snapshots.Select(s => s.Id));

        // JSON ilegível: compara com o snapshot anterior no tempo (78 -> 80 = MELHORA)
        Assert.Equal("MELHORA", painel.Snapshots[0].Tendencia);
        Assert.Equal("QUEDA", painel.Snapshots[1].Tendencia);
        Assert.Equal("ESTAVEL", painel.Snapshots[2].Tendencia);

        var delay = painel.Snapshots[0].Kpis[0];
        Assert.Equal(("AMARELO", 7.5, "MES"), (delay.Semaforo, delay.Meta, delay.TipoPeriodo));
        Assert.Null(delay.OverrideValor);

        var oee = painel.Snapshots[0].Kpis[1];
        Assert.Equal(70, oee.Real);
        Assert.Equal(80.5, oee.OverrideValor);
        Assert.Equal(80.5, oee.ValorEfetivo);
        Assert.Equal("AMARELO", oee.Semaforo);
        Assert.Equal(("DIA", 8.0), (oee.TipoPeriodo, oee.Meta));

        var desconhecido = painel.Snapshots[1].Kpis[1];
        Assert.Equal(("Desconhecido", "VERDE", 0.0), (desconhecido.Nome, desconhecido.Semaforo, desconhecido.Meta));

        Assert.Empty(painel.Snapshots[2].Kpis);
    }

    [Fact]
    public async Task Piaps_recebem_seus_escalonamentos_e_comentarios()
    {
        _repo.Piaps = new DadosPiaps(
            [
                new LinhaPiap { Id = 1, CriadoPor = 5, AutorExiste = true, AutorNome = "Ana", AutorCargo = "Op", Top3 = true },
                new LinhaPiap { Id = 2, CriadoPor = 6, AutorExiste = false }
            ],
            [
                new LinhaEscalonamento { Id = 11, PiapId = 1, NivelOrigem = "N1", NivelDestino = "N2" },
                new LinhaEscalonamento { Id = 12, PiapId = 1, NivelOrigem = "N2", NivelDestino = "N3", CampoEscalonadoId = 11 }
            ],
            [new LinhaComentario { Id = 100, EntidadeId = 2, Autor = null, Texto = "ok" }]);

        var lista = await Servico.ListarPiapsAsync(new FiltroPiaps(null, null, new Paginacao(12, null)), default);

        var primeiro = lista.Itens[0];
        Assert.Equal("Ana", primeiro.CriadoPor?.Nome);
        Assert.Equal([11L, 12L], primeiro.Escalonamentos.Select(e => e.Id));
        Assert.Equal(11, primeiro.Escalonamentos[1].CampoEscalonadoId);
        Assert.Empty(primeiro.Comentarios);

        var segundo = lista.Itens[1];
        Assert.Null(segundo.CriadoPor);
        Assert.Equal("N/A", segundo.Comentarios.Single().Autor);
        Assert.False(segundo.Top3);
    }

    [Fact]
    public async Task Escalonamento_traz_o_anterior_da_cadeia_e_o_piap()
    {
        _repo.Escalonamentos.Add(new LinhaEscalonamento
        {
            Id = 2, PiapId = 7, NivelOrigem = "N2", NivelDestino = "N3", CampoEscalonadoId = 1,
            AnteriorId = 1, AnteriorNivelOrigem = "N1", AnteriorNivelDestino = "N2",
            PiapExiste = true, PiapProblema = "Vazamento", PiapStatus = "ABERTO", PiapPlantaId = 3
        });
        _repo.Escalonamentos.Add(new LinhaEscalonamento { Id = 3, PiapId = 8, CampoEscalonadoId = 999 });

        var lista = await Servico.ListarEscalonamentosAsync(new FiltroEscalonamentos(null, null, new Paginacao(15, null)), default);

        Assert.Equal(new("Vazamento", "ABERTO", 3), lista.Itens[0].PiapResumo);
        Assert.Equal(1, lista.Itens[0].EscalonamentoAnterior?.Id);
        // Vínculo para um escalonamento que não existe: mantém o id, sem objeto anterior.
        Assert.Equal(999, lista.Itens[1].CampoEscalonadoId);
        Assert.Null(lista.Itens[1].EscalonamentoAnterior);
        Assert.Null(lista.Itens[1].PiapResumo);
    }

    [Fact]
    public async Task Resumo_de_reuniao_inexistente_eh_nulo() =>
        Assert.Null(await Servico.MontarResumoReuniaoAsync(5, default));

    [Fact]
    public async Task Resumo_monta_todos_os_blocos()
    {
        _repo.Resumo = new DadosResumoReuniao(
            new LinhaReuniao { Id = 5, PlantaId = 1, PlantaExiste = true, PlantaNome = "Alfa", PlantaCodigo = "PL-01", Nivel = "N3", Status = null },
            [
                new LinhaParticipante { PessoaId = 1, PessoaExiste = true, Nome = "Ana", Presente = true, Papel = "Facilitador" },
                new LinhaParticipante { PessoaId = 2, PessoaExiste = false, Presente = null, Papel = null }
            ],
            [
                new LinhaPilar { PilarId = 2, PilarExiste = true, Descricao = "Qualidade", Ordem = 1, TimerSegundos = 50 },
                new LinhaPilar { PilarId = 9, PilarExiste = false, TimerSegundos = 100 }
            ],
            [Medicao(1, "2026-01-10", "OEE", 80, verde: 85, amarelo: 75)],
            [
                new LinhaPlano { Id = 1, DonoId = 1, DonoExiste = true, DonoNome = "Ana", Concluido = false, Status = "EM_ANDAMENTO" },
                new LinhaPlano { Id = 2, DonoId = 9, DonoExiste = false }
            ],
            [new LinhaComentario { Id = 1, EntidadeId = 1, Texto = "andando", CriadoEm = "2026-01-11 10:00:00" }],
            [new LinhaPiap { Id = 3, CriadoPor = 1 }],
            [new LinhaEscalonamento { Id = 4, PiapId = 3, NivelOrigem = "N3", NivelDestino = "N4" }],
            [new LinhaComentario { Id = 8, EntidadeId = 5, Autor = "Ana", Texto = "ata" }]);

        var resumo = await Servico.MontarResumoReuniaoAsync(5, default);

        Assert.NotNull(resumo);
        Assert.Equal(9, resumo.ConsultasSql);
        Assert.Equal("Alfa", resumo.Reuniao.Planta?.Nome);
        Assert.Equal("", resumo.Reuniao.Status);
        Assert.Equal(150, resumo.TempoTotalPilaresSegundos);

        Assert.Equal(("Desconhecido", false, "PARTICIPANTE"),
            (resumo.Participantes[1].Nome, resumo.Participantes[1].Presente, resumo.Participantes[1].Papel));
        Assert.Equal("Pilar", resumo.Pilares[1].Descricao);

        var oee = resumo.Indicadores.Single();
        Assert.Equal(("AMARELO", 8.0, "DIA"), (oee.Semaforo, oee.Meta, oee.TipoPeriodo));

        Assert.Equal("andando", resumo.PlanosAcao[0].Comentarios.Single().Texto);
        Assert.Null(resumo.PlanosAcao[1].Dono);
        Assert.Empty(resumo.PlanosAcao[1].Comentarios);

        Assert.Equal(4, resumo.Piaps.Single().Escalonamentos.Single().Id);
        Assert.Equal("Ana", resumo.Comentarios.Single().Autor);
    }
}
