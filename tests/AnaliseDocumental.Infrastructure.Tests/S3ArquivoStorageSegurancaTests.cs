using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using AnaliseDocumental.Infrastructure.Seguranca;
using AnaliseDocumental.Infrastructure.Storage.S3;
using Xunit;

namespace AnaliseDocumental.Infrastructure.Tests;

public sealed class S3ArquivoStorageSegurancaTests
{
    private const string ContaFicticia = "123456789012";

    private const string Bucket =
        "analise-documental-pessoal-homologacao";

    private sealed class S3Fake : AmazonS3Client
    {
        public PutObjectRequest? UltimoPut { get; private set; }

        public GetObjectRequest? UltimoGet { get; private set; }

        public CancellationToken TokenPut { get; private set; }

        public CancellationToken TokenGet { get; private set; }

        public S3Fake()
            : base(
                new BasicAWSCredentials("local", "local"),
                new AmazonS3Config
                {
                    ServiceURL = "http://127.0.0.1:1",
                    AuthenticationRegion = "sa-east-1",
                    ForcePathStyle = true,
                    IgnoreConfiguredEndpointUrls = true,
                    MaxErrorRetry = 0
                })
        {
        }

        public override Task<PutObjectResponse> PutObjectAsync(
            PutObjectRequest request,
            CancellationToken cancellationToken = default)
        {
            UltimoPut = request;
            TokenPut = cancellationToken;

            return Task.FromResult(new PutObjectResponse());
        }

        public override Task<GetObjectResponse> GetObjectAsync(
            GetObjectRequest request,
            CancellationToken cancellationToken = default)
        {
            UltimoGet = request;
            TokenGet = cancellationToken;

            return Task.FromResult(
                new GetObjectResponse
                {
                    ResponseStream = new MemoryStream(
                        Encoding.UTF8.GetBytes("documento ficticio"))
                });
        }
    }

    [Theory]
    [InlineData(ContaFicticia)]
    [InlineData(null)]
    public async Task SalvarAsync_DeveRespeitarProprietario(
        string? proprietario)
    {
        using var s3 = new S3Fake();

        var storage = new S3ArquivoStorage(
            s3,
            Bucket,
            proprietario);

        using var stream = new MemoryStream(
            Encoding.UTF8.GetBytes("teste"));

        using var cts = new CancellationTokenSource();

        var chave = await storage.SalvarAsync(
            stream,
            "documento.txt",
            "text/plain",
            cts.Token);

        Assert.NotNull(s3.UltimoPut);

        Assert.Equal(
            proprietario,
            s3.UltimoPut!.ExpectedBucketOwner);

        Assert.Equal(Bucket, s3.UltimoPut.BucketName);
        Assert.Equal(chave, s3.UltimoPut.Key);
        Assert.Equal("text/plain", s3.UltimoPut.ContentType);
        Assert.Same(stream, s3.UltimoPut.InputStream);
        Assert.Equal(cts.Token, s3.TokenPut);

        Assert.StartsWith("documentos/", chave);
        Assert.EndsWith("/documento.txt", chave);
    }

    [Theory]
    [InlineData(ContaFicticia)]
    [InlineData(null)]
    public async Task BuscarAsync_DeveRespeitarProprietario(
        string? proprietario)
    {
        using var s3 = new S3Fake();

        var storage = new S3ArquivoStorage(
            s3,
            Bucket,
            proprietario);

        const string chave = "documentos/teste/documento.txt";

        using var cts = new CancellationTokenSource();

        using var resultado = await storage.BuscarAsync(
            chave,
            cts.Token);

        Assert.NotNull(s3.UltimoGet);

        Assert.Equal(
            proprietario,
            s3.UltimoGet!.ExpectedBucketOwner);

        Assert.Equal(Bucket, s3.UltimoGet.BucketName);
        Assert.Equal(chave, s3.UltimoGet.Key);
        Assert.Equal(cts.Token, s3.TokenGet);
        Assert.Equal(0L, resultado.Position);

        using var reader = new StreamReader(resultado);

        Assert.Equal(
            "documento ficticio",
            await reader.ReadToEndAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345678901")]
    [InlineData("1234567890123")]
    [InlineData("12345678901A")]
    [InlineData("            ")]
    public void Construtor_DeveRejeitarProprietarioInvalido(
        string proprietario)
    {
        using var s3 = new S3Fake();

        Assert.Throws<ArgumentException>(
            () => new S3ArquivoStorage(
                s3,
                Bucket,
                proprietario));

        Assert.Null(s3.UltimoPut);
        Assert.Null(s3.UltimoGet);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("outro-bucket")]
    [InlineData("ANALISE-DOCUMENTAL-PESSOAL-HOMOLOGACAO")]
    public void ValidarBucket_DeveRejeitarDestinoNaoAutorizado(
        string? bucket)
    {
        Assert.Throws<InvalidOperationException>(
            () => CredenciaisAwsHomologacao.ValidarBucket(bucket!));
    }

    [Fact]
    public void ValidarBucket_DeveAceitarBucketPessoal()
    {
        CredenciaisAwsHomologacao.ValidarBucket(Bucket);
    }
}
