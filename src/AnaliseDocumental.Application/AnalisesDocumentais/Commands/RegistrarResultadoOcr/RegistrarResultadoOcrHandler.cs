using AnaliseDocumental.Application.Abstractions.Persistence;

namespace AnaliseDocumental.Application.AnalisesDocumentais
    .Commands.RegistrarResultadoOcr;

public sealed class RegistrarResultadoOcrHandler
{
    private readonly IAnaliseDocumentalRepository _repository;

    public RegistrarResultadoOcrHandler(
        IAnaliseDocumentalRepository repository)
    {
        _repository = repository;
    }

    public async Task HandleAsync(
        RegistrarResultadoOcrCommand command,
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

        analise.RegistrarResultadoOcr(
            command.TextoExtraido,
            command.ConfiancaOcr);

        await _repository.AtualizarAsync(
            analise,
            cancellationToken);
    }
}