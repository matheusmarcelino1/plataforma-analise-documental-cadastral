using Amazon;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.SecurityToken;
using Amazon.SecurityToken.Model;

namespace AnaliseDocumental.Infrastructure.Seguranca;

public static class CredenciaisAwsHomologacao
{
    public const string Perfil =
        "analise-documental-pessoal";

    public const string Usuario =
        "analise-documental-dev";

    public const string Regiao =
        "sa-east-1";

    public const string BucketAutorizado =
        "analise-documental-pessoal-homologacao";

    public static void ValidarBucket(string bucket)
    {
        if (!string.Equals(
                bucket,
                BucketAutorizado,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Bucket S3 nao autorizado para homologacao.");
        }
    }

    public static AWSCredentials ResolverS3(
        string regiao,
        string bucket)
    {
        ValidarBucket(bucket);

        return Resolver(regiao);
    }

    public static string ValidarContaEsperada(
        string? contaEsperada)
    {
        if (string.IsNullOrWhiteSpace(contaEsperada) ||
            contaEsperada.Length != 12 ||
            contaEsperada.Any(c => c < '0' || c > '9'))
        {
            throw new InvalidOperationException(
                "Conta AWS pessoal esperada nao configurada ou invalida.");
        }

        return contaEsperada;
    }

    public static string ObterContaEsperada()
    {
        return ValidarContaEsperada(
            Environment.GetEnvironmentVariable(
                "AD_AWS_PERSONAL_ACCOUNT_ID"));
    }

    public static void ValidarRegiao(string? regiao)
    {
        if (!string.Equals(
                regiao,
                Regiao,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Regiao AWS nao autorizada para homologacao.");
        }
    }

    public static LoginAWSCredentials ValidarTipoCredencial(
        AWSCredentials? credentials)
    {
        if (credentials is not LoginAWSCredentials login)
        {
            throw new InvalidOperationException(
                "Homologacao exige credenciais temporarias AWS Login.");
        }

        return login;
    }

    public static void ValidarIdentidade(
        string contaEsperada,
        string? contaRetornada,
        string? arnRetornado)
    {
        ValidarContaEsperada(contaEsperada);

        var arnEsperado =
            $"arn:aws:iam::{contaEsperada}:user/{Usuario}";

        if (!string.Equals(
                contaRetornada,
                contaEsperada,
                StringComparison.Ordinal) ||
            !string.Equals(
                arnRetornado,
                arnEsperado,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Identidade AWS nao autorizada para homologacao.");
        }
    }

    public static void ValidarFilaSqs(
        string? regiao,
        string? filaUrl,
        string? contaEsperada,
        string? filaEsperada)
    {
        if (!string.Equals(
                regiao,
                Regiao,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Regiao SQS nao autorizada.");
        }

        if (string.IsNullOrWhiteSpace(contaEsperada) ||
            contaEsperada.Length != 12 ||
            contaEsperada.Any(c => c < '0' || c > '9'))
        {
            throw new InvalidOperationException(
                "Conta proprietaria SQS invalida.");
        }

        if (string.IsNullOrWhiteSpace(filaEsperada) ||
            !System.Text.RegularExpressions.Regex.IsMatch(
                filaEsperada,
                @"\Aad-homologacao-[a-f0-9]{12}\z"))
        {
            throw new InvalidOperationException(
                "Nome da fila de homologacao invalido.");
        }

        var urlEsperada =
            $"https://sqs.{Regiao}.amazonaws.com/" +
            $"{contaEsperada}/{filaEsperada}";

        if (!string.Equals(
                filaUrl,
                urlEsperada,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Fila SQS nao autorizada para homologacao.");
        }
    }

    public static AWSCredentials ResolverSqs(
        string regiao,
        string filaUrl)
    {
        var contaEsperada = ObterContaEsperada();

        var filaEsperada =
            Environment.GetEnvironmentVariable(
                "AD_AWS_PERSONAL_QUEUE_NAME");

        ValidarFilaSqs(
            regiao,
            filaUrl,
            contaEsperada,
            filaEsperada);

        return Resolver(regiao);
    }

    public static void ValidarEnderecoSes(
        string? endereco,
        string? enderecoAutorizado)
    {
        if (string.IsNullOrWhiteSpace(enderecoAutorizado) ||
            enderecoAutorizado.Any(c =>
                char.IsWhiteSpace(c) ||
                char.IsControl(c) ||
                c == ',' ||
                c == ';' ||
                c == '<' ||
                c == '>') ||
            !System.Net.Mail.MailAddress.TryCreate(
                enderecoAutorizado,
                out var mail) ||
            !string.IsNullOrEmpty(mail.DisplayName) ||
            !string.Equals(
                mail.Address,
                enderecoAutorizado,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Endereco SES autorizado invalido ou ausente.");
        }

        if (!string.Equals(
                endereco,
                enderecoAutorizado,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Endereco SES nao autorizado para homologacao.");
        }
    }

    public static void ValidarRemetenteSes(
        string? regiao,
        string? remetente,
        string? enderecoAutorizado)
    {
        if (!string.Equals(
                regiao,
                Regiao,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Regiao SES nao autorizada.");
        }

        ValidarEnderecoSes(
            remetente,
            enderecoAutorizado);
    }

    public static void ValidarDestinatarioSes(
        string? destinatario,
        string? enderecoAutorizado)
    {
        ValidarEnderecoSes(
            destinatario,
            enderecoAutorizado);
    }

    public static AWSCredentials ResolverSes(
        string regiao,
        string remetente)
    {
        var enderecoAutorizado =
            Environment.GetEnvironmentVariable(
                "AD_AWS_PERSONAL_SES_EMAIL");

        ValidarRemetenteSes(
            regiao,
            remetente,
            enderecoAutorizado);

        return Resolver(regiao);
    }

    public static AWSCredentials Resolver(string regiao)
    {
        var contaEsperada = ObterContaEsperada();

        ValidarRegiao(regiao);

        var chain = new CredentialProfileStoreChain();

        if (!chain.TryGetAWSCredentials(
                Perfil,
                out var credentials))
        {
            throw new InvalidOperationException(
                "Perfil AWS pessoal nao encontrado.");
        }

        var login = ValidarTipoCredencial(credentials);

        using var sts = new AmazonSecurityTokenServiceClient(
            login,
            new AmazonSecurityTokenServiceConfig
            {
                RegionEndpoint = RegionEndpoint.SAEast1,
                IgnoreConfiguredEndpointUrls = true,
                MaxErrorRetry = 0
            });

        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(30));

        var identity = sts.GetCallerIdentityAsync(
                new GetCallerIdentityRequest(),
                timeout.Token)
            .GetAwaiter()
            .GetResult();

        ValidarIdentidade(
            contaEsperada,
            identity.Account,
            identity.Arn);

        return login;
    }
}
