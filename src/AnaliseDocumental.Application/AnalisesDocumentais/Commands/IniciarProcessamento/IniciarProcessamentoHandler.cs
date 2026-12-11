using AnaliseDocumental.Application.Abstractions.Persistence;

namespace AnaliseDocumental.Application.AnalisesDocumentais
    .Commands.IniciarProcessamento;

public sealed class IniciarProcessamentoHandler
{
    private readonly IAnaliseDocumentalRepository _repository;

    public IniciarProcessamentoHandler(
        IAnaliseDocumentalRepository repository)
    {
        _repository = repository;
    }

    public async Task HandleAsync(
        IniciarProcessamentoCommand command,
        CancellationToken cancellationToken = default)
    {
        var analise =
            await _repository.BuscarPorIdAsync(
                command.AnaliseId,
                cancellationToken);

        if (analise is null)
        {
            throw new InvalidOperationException(
                $"Análise {command.AnaliseId} não encontrada.");
        }

        analise.IniciarProcessamento();

        await _repository.AtualizarAsync(
            analise,
            cancellationToken);
    }
}