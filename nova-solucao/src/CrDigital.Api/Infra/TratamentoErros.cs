using System.Net.Sockets;
using Microsoft.AspNetCore.Diagnostics;
using Npgsql;

namespace CrDigital.Api.Infra;

/// <summary>
/// Erros não tratados viram JSON. Diferente do legado, a mensagem da exceção não vai para o cliente
/// (podia expor SQL, host e usuário do banco); vai para o log, com um código de rastreio devolvido na resposta.
/// Banco fora do ar ou sem resposta é 503 (o cliente pode tentar de novo); o resto é 500.
/// </summary>
public static class TratamentoErros
{
    public static void UsarTratamentoErros(this WebApplication app)
    {
        app.UseExceptionHandler(erroApp => erroApp.Run(async contexto =>
        {
            var excecao = contexto.Features.Get<IExceptionHandlerFeature>()?.Error;
            var rastreio = contexto.TraceIdentifier;
            var log = contexto.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Erros");

            var bancoIndisponivel = EhBancoIndisponivel(excecao);
            log.LogError(excecao, "Erro | {Metodo} {Caminho} | Rastreio: {Rastreio}",
                contexto.Request.Method, contexto.Request.Path, rastreio);

            contexto.Response.StatusCode = bancoIndisponivel
                ? StatusCodes.Status503ServiceUnavailable
                : StatusCodes.Status500InternalServerError;
            await contexto.Response.WriteAsJsonAsync(new
            {
                erro = bancoIndisponivel ? "Banco de dados indisponível" : "Erro interno",
                rastreio
            });
        }));

        // Só leitura: qualquer método diferente de GET/HEAD recebe 405 em JSON (como o legado), antes do roteamento.
        app.Use(async (contexto, proximo) =>
        {
            if (!HttpMethods.IsGet(contexto.Request.Method) && !HttpMethods.IsHead(contexto.Request.Method))
            {
                contexto.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                contexto.Response.Headers.Allow = "GET, HEAD";
                await contexto.Response.WriteAsJsonAsync(new { erro = "Método não permitido", metodo_recebido = contexto.Request.Method });
                return;
            }
            await proximo(contexto);
        });
    }

    public static void MapearRotaNaoEncontrada(this WebApplication app) =>
        app.MapFallback((HttpContext contexto) =>
            Results.NotFound(new { erro = "Rota não encontrada", caminho = contexto.Request.Path.Value }));

    internal static bool EhBancoIndisponivel(Exception? excecao) => excecao switch
    {
        null => false,
        NpgsqlException { IsTransient: true } => true,
        NpgsqlException { InnerException: SocketException or TimeoutException } => true,
        TimeoutException => true,
        _ => EhBancoIndisponivel(excecao.InnerException)
    };
}
