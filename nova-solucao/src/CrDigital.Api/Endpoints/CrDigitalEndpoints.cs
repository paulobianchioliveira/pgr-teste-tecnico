using CrDigital.Api.Aplicacao;
using CrDigital.Api.Dados;

namespace CrDigital.Api.Endpoints;

public static class CrDigitalEndpoints
{
    public const string NomeServico = "cr-digital";

    public static void MapearCrDigital(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", async (IVerificadorBanco verificador, ILoggerFactory logs, CancellationToken ct) =>
        {
            try
            {
                if (await verificador.EstaDisponivelAsync(ct))
                {
                    return Results.Ok(new { status = "ok", servico = NomeServico, banco = "postgres" });
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logs.CreateLogger("Health").LogWarning(ex, "Health | banco indisponível");
            }

            return Results.Json(
                new { status = "erro", servico = NomeServico, banco = "offline" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        });

        var api = app.MapGroup("/api");

        api.MapGet("/reunioes", async (
            string? plantaId, string? nivel, string? turno, string? limite, string? aposId,
            CrDigitalServico servico, CancellationToken ct) =>
        {
            var erro = ValidadorParametros.LerFiltroReunioes(plantaId, nivel, turno, limite, aposId, out var filtro);
            return erro is not null
                ? Results.BadRequest(erro.Corpo)
                : Results.Ok(await servico.ListarReunioesAsync(filtro, ct));
        });

        api.MapGet("/reunioes/{id}/resumo", async (string id, CrDigitalServico servico, CancellationToken ct) =>
        {
            if (!ValidadorParametros.TentarLerIdLong(id, out var reuniaoId))
            {
                return Results.BadRequest(ErroValidacao.Com("ID de reunião inválido").Corpo);
            }

            var resumo = await servico.MontarResumoReuniaoAsync(reuniaoId, ct);
            return resumo is null
                ? Results.NotFound(new { erro = "Reunião não encontrada", id = reuniaoId })
                : Results.Ok(resumo);
        });

        api.MapGet("/dashboard/{plantaId}", async (string plantaId, string? dias, CrDigitalServico servico, CancellationToken ct) =>
        {
            if (!ValidadorParametros.TentarLerIdInt(plantaId, out var planta))
            {
                return Results.BadRequest(ErroValidacao.Com("ID de planta inválido").Corpo);
            }

            var painel = await servico.MontarDashboardAsync(planta, ValidadorParametros.LerDiasDashboard(dias), ct);
            return painel is null
                ? Results.NotFound(new { erro = "Planta não encontrada", planta_id = planta })
                : Results.Ok(painel);
        });

        api.MapGet("/piaps", async (
            string? status, string? top3, string? limite, string? aposId,
            CrDigitalServico servico, CancellationToken ct) =>
        {
            var erro = ValidadorParametros.LerFiltroPiaps(status, top3, limite, aposId, out var filtro);
            return erro is not null
                ? Results.BadRequest(erro.Corpo)
                : Results.Ok(await servico.ListarPiapsAsync(filtro, ct));
        });

        api.MapGet("/escalonamentos", async (
            string? nivelOrigem, string? nivelDestino, string? limite, string? aposId,
            CrDigitalServico servico, CancellationToken ct) =>
        {
            var erro = ValidadorParametros.LerFiltroEscalonamentos(nivelOrigem, nivelDestino, limite, aposId, out var filtro);
            return erro is not null
                ? Results.BadRequest(erro.Corpo)
                : Results.Ok(await servico.ListarEscalonamentosAsync(filtro, ct));
        });
    }
}
