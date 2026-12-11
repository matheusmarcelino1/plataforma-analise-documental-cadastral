using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();

builder.Logging.AddSimpleConsole(options =>
{
    options.IncludeScopes = true;
    options.SingleLine = true;
});

builder.Logging.SetMinimumLevel(LogLevel.Information);

using var host = builder.Build();

var logger = host.Services
    .GetRequiredService<ILoggerFactory>()
    .CreateLogger("LoggingSmokeTest");

var eventoId = Guid.Parse(
    "11111111-1111-1111-1111-111111111111");

var analiseId = Guid.Parse(
    "22222222-2222-2222-2222-222222222222");

using (logger.BeginScope(
    "SqsMessageId={SqsMessageId}",
    "sqs-teste-001"))
{
    using (logger.BeginScope(
        "EventoId={EventoId} AnaliseId={AnaliseId}",
        eventoId,
        analiseId))
    {
        logger.LogWarning(
            "TESTE DE CORRELACAO: processamento simulado.");
    }
}
