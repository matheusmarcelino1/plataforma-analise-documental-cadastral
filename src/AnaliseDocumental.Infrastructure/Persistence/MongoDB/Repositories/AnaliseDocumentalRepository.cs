using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Domain.Enums;
using AnaliseDocumental.Domain.ValueObjects;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Documents;
using MongoDB.Driver;

using AnaliseDocumentalEntity =
    AnaliseDocumental.Domain.Entities.AnaliseDocumental;

namespace AnaliseDocumental.Infrastructure.Persistence.MongoDB.Repositories;

public sealed class AnaliseDocumentalRepository
    : IAnaliseDocumentalRepository
{
    private readonly IMongoCollection<AnaliseDocumentalDocument> _collection;

    public AnaliseDocumentalRepository(
        IMongoDatabase database)
    {
        _collection =
            database.GetCollection<AnaliseDocumentalDocument>(
                "analises_documentais");
    }

    public async Task AdicionarAsync(
        AnaliseDocumentalEntity analise,
        CancellationToken cancellationToken = default)
    {
        var document =
            ParaDocument(analise);

        await _collection.InsertOneAsync(
            document,
            cancellationToken: cancellationToken);
    }

    public async Task<AnaliseDocumentalEntity?> BuscarPorIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var document =
            await _collection
                .Find(x => x.Id == id)
                .FirstOrDefaultAsync(
                    cancellationToken);

        if (document is null)
        {
            return null;
        }

        return ParaEntidade(
            document);
    }

    public async Task AtualizarAsync(
        AnaliseDocumentalEntity analise,
        CancellationToken cancellationToken = default)
    {
        var document =
            ParaDocument(analise);

        await _collection.ReplaceOneAsync(
            x => x.Id == analise.Id,
            document,
            cancellationToken: cancellationToken);
    }

    private static AnaliseDocumentalDocument ParaDocument(
        AnaliseDocumentalEntity analise)
    {
        ResultadoAnaliseDocument? resultadoAnaliseDocument = null;

        if (analise.ResultadoAnalise is not null)
        {
            resultadoAnaliseDocument =
                new ResultadoAnaliseDocument
                {
                    TipoDocumento =
                        analise.ResultadoAnalise.TipoDocumento,

                    NomeCompativel =
                        analise.ResultadoAnalise.NomeCompativel,

                    CpfCompativel =
                        analise.ResultadoAnalise.CpfCompativel,

                    QualidadeDocumento =
                        (int)analise.ResultadoAnalise
                            .QualidadeDocumento,

                    DocumentoLegivel =
                        analise.ResultadoAnalise
                            .DocumentoLegivel,

                    InformacoesAusentes =
                        analise.ResultadoAnalise
                            .InformacoesAusentes
                            .ToList(),

                    Inconsistencias =
                        analise.ResultadoAnalise
                            .Inconsistencias
                            .ToList(),

                    Resumo =
                        analise.ResultadoAnalise.Resumo,

                    Observacoes =
                        analise.ResultadoAnalise.Observacoes
                };
        }

        return new AnaliseDocumentalDocument
        {
            Id =
                analise.Id,

            NomeCompleto =
                analise.NomeCompleto,

            Cpf =
                analise.Cpf.Valor,

            Email =
                analise.Email.Valor,

            Arquivo =
                new ArquivoDocumentoDocument
                {
                    NomeOriginal =
                        analise.Arquivo.NomeOriginal,

                    ChaveStorage =
                        analise.Arquivo.ChaveStorage,

                    ContentType =
                        analise.Arquivo.ContentType
                },

            Status =
                (int)analise.Status,

            DataCriacao =
                analise.DataCriacao,

            DataAtualizacao =
                analise.DataAtualizacao,

            TextoExtraido =
                analise.TextoExtraido,

            ConfiancaOcr =
                analise.ConfiancaOcr,

            DataOcr =
                analise.DataOcr,

            ResultadoAnalise =
                resultadoAnaliseDocument,

            DataAnaliseIa =
                analise.DataAnaliseIa
        };
    }

    private static AnaliseDocumentalEntity ParaEntidade(
        AnaliseDocumentalDocument document)
    {
        var cpf =
            new Cpf(
                document.Cpf);

        var email =
            new Email(
                document.Email);

        var arquivo =
            new ArquivoDocumento(
                document.Arquivo.NomeOriginal,
                document.Arquivo.ChaveStorage,
                document.Arquivo.ContentType);

        ResultadoAnalise? resultadoAnalise = null;

        if (document.ResultadoAnalise is not null)
        {
            resultadoAnalise =
                new ResultadoAnalise(
                    document.ResultadoAnalise.TipoDocumento,
                    document.ResultadoAnalise.NomeCompativel,
                    document.ResultadoAnalise.CpfCompativel,
                    document.ResultadoAnalise.Resumo,
                    document.ResultadoAnalise.Observacoes,
                    (NivelQualidadeDocumento)
                        document.ResultadoAnalise
                            .QualidadeDocumento,
                    document.ResultadoAnalise
                        .DocumentoLegivel,
                    document.ResultadoAnalise
                        .InformacoesAusentes,
                    document.ResultadoAnalise
                        .Inconsistencias);
        }

        return AnaliseDocumentalEntity.Reidratar(
            document.Id,
            document.NomeCompleto,
            cpf,
            email,
            arquivo,
            (StatusProcessamento)document.Status,
            document.DataCriacao,
            document.DataAtualizacao,
            document.TextoExtraido,
            document.ConfiancaOcr,
            document.DataOcr,
            resultadoAnalise,
            document.DataAnaliseIa);
    }
}