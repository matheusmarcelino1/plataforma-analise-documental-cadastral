using Amazon.S3;
using Amazon.S3.Model;
using AnaliseDocumental.Application.Abstractions.Storage;

namespace AnaliseDocumental.Infrastructure.Storage.S3;

public sealed class S3ArquivoStorage : IArquivoStorage
{
    private readonly IAmazonS3 _s3;
    private readonly string _bucketName;

    public S3ArquivoStorage(
        IAmazonS3 s3,
        string bucketName)
    {
        _s3 = s3;
        _bucketName = bucketName;
    }

    public async Task<string> SalvarAsync(
        Stream arquivo,
        string nomeArquivo,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var identificador =
            Guid.NewGuid().ToString("N");

        var chaveStorage =
            $"documentos/{identificador}/{nomeArquivo}";

        var request = new PutObjectRequest
        {
            BucketName = _bucketName,
            Key = chaveStorage,
            InputStream = arquivo,
            ContentType = contentType
        };

        await _s3.PutObjectAsync(
            request,
            cancellationToken);

        return chaveStorage;
    }

    public async Task<Stream> BuscarAsync(
        string chaveStorage,
        CancellationToken cancellationToken = default)
    {
        var request = new GetObjectRequest
        {
            BucketName = _bucketName,
            Key = chaveStorage
        };

        using var response =
            await _s3.GetObjectAsync(
                request,
                cancellationToken);

        var memoryStream =
            new MemoryStream();

        await response.ResponseStream.CopyToAsync(
            memoryStream,
            cancellationToken);

        memoryStream.Position = 0;

        return memoryStream;
    }
}