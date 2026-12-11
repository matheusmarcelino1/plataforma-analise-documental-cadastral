using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AnaliseDocumental.Application.Abstractions.Ia;
using AnaliseDocumental.Application.Abstractions.Persistence;
using AnaliseDocumental.Domain.Enums;
using AnaliseDocumental.Domain.ValueObjects;

namespace AnaliseDocumental.Application.AnalisesDocumentais.Commands.AnalisarDocumentoComIa;

public sealed class AnalisarDocumentoComIaHandler
{
    private readonly IAnaliseDocumentalRepository _repository;
    private readonly IAnaliseIaService _iaService;
    private readonly IConclusaoComOutboxRepository _conclusaoComOutboxRepository;

    public AnalisarDocumentoComIaHandler(
        IAnaliseDocumentalRepository repository,
        IAnaliseIaService iaService,
        IConclusaoComOutboxRepository conclusaoComOutboxRepository)
    {
        _repository = repository;
        _iaService = iaService;
        _conclusaoComOutboxRepository = conclusaoComOutboxRepository ?? throw new ArgumentNullException(nameof(conclusaoComOutboxRepository));
    }

    public async Task HandleAsync(
        AnalisarDocumentoComIaCommand command,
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

        if (analise.Status ==
            StatusProcessamento.Concluido)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(
            analise.TextoExtraido))
        {
            throw new InvalidOperationException(
                "A análise não possui texto extraído pelo OCR.");
        }

        var resultadoIa =
            await _iaService.AnalisarAsync(
                analise.TextoExtraido,
                analise.NomeCompleto,
                analise.Cpf.Valor,
                cancellationToken,
                analise.ConfiancaOcr);

        // ==================================================
        // Nome
        // ==================================================

        var nomeCompativel =
            CompararNome(
                resultadoIa.NomeEncontrado,
                analise.NomeCompleto);

        // ==================================================
        // CPF
        // Extraído diretamente do OCR e validado pelo C#
        // ==================================================

        var cpfEncontrado =
            ExtrairCpfDoTexto(
                analise.TextoExtraido);

        var cpfCompativel =
            CompararCpf(
                cpfEncontrado,
                analise.Cpf.Valor);

        // ==================================================
        // Informações ausentes / inconsistências
        // ==================================================

        var informacoesAusentes =
            resultadoIa.InformacoesAusentes?
                .ToList()
            ?? [];

        var inconsistencias =
            resultadoIa.Inconsistencias?
                .ToList()
            ?? [];

        if (string.IsNullOrWhiteSpace(
            resultadoIa.NomeEncontrado))
        {
            AdicionarSeNaoExistir(
                informacoesAusentes,
                "Nome");
        }

        if (string.IsNullOrWhiteSpace(
            cpfEncontrado))
        {
            AdicionarSeNaoExistir(
                informacoesAusentes,
                "CPF");
        }

        if (nomeCompativel == false)
        {
            AdicionarSeNaoExistir(
                inconsistencias,
                "O nome encontrado no documento diverge do nome informado.");
        }

        if (cpfCompativel == false)
        {
            AdicionarSeNaoExistir(
                inconsistencias,
                "O CPF encontrado no documento diverge do CPF informado.");
        }

        // ==================================================
        // Resultado
        // ==================================================

        var resultadoAnalise =
            new ResultadoAnalise(
                resultadoIa.TipoDocumento,
                nomeCompativel,
                cpfCompativel,
                resultadoIa.Resumo,
                resultadoIa.Observacoes,
                resultadoIa.QualidadeDocumento,
                resultadoIa.DocumentoLegivel,
                informacoesAusentes,
                inconsistencias);

        analise.ConcluirAnalise(
            resultadoAnalise);

        await _conclusaoComOutboxRepository.SalvarConclusaoAsync(
            analise,
            cancellationToken);
    }

    // ======================================================
    // CPF
    // ======================================================

    private static string? ExtrairCpfDoTexto(
        string texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        /*
         * Aceita exemplos estruturais como:
         *
         * 123.456.789-00
         * 123 456 789 00
         * 12345678900
         *
         * Inclusive quando o OCR quebra espaços/linhas.
         */
        var matches =
            Regex.Matches(
                texto,
                @"(?<!\d)(\d{3}[\.\s-]*\d{3}[\.\s-]*\d{3}[\s-]*\d{2})(?!\d)",
                RegexOptions.CultureInvariant);

        if (matches.Count == 0)
        {
            return null;
        }

        var candidatos =
            matches
                .Select(match => new
                {
                    Indice = match.Index,

                    Cpf =
                        SomenteDigitos(
                            match.Groups[1].Value)
                })
                .Where(x =>
                    x.Cpf.Length == 11)
                .Where(x =>
                    CpfEhValido(x.Cpf))
                .GroupBy(x =>
                    x.Cpf)
                .Select(x =>
                    x.First())
                .ToList();

        if (candidatos.Count == 0)
        {
            return null;
        }

        if (candidatos.Count == 1)
        {
            return candidatos[0].Cpf;
        }

        /*
         * Se houver mais de um CPF válido no documento,
         * damos preferência ao candidato mais próximo
         * da palavra "CPF".
         */
        var indiceRotuloCpf =
            texto.IndexOf(
                "CPF",
                StringComparison.OrdinalIgnoreCase);

        if (indiceRotuloCpf < 0)
        {
            /*
             * Há múltiplos CPFs e não temos evidência
             * suficiente para escolher um deles.
             */
            return null;
        }

        return candidatos
            .OrderBy(x =>
                Math.Abs(
                    x.Indice -
                    indiceRotuloCpf))
            .First()
            .Cpf;
    }

    private static bool? CompararCpf(
        string? cpfEncontrado,
        string cpfEsperado)
    {
        if (string.IsNullOrWhiteSpace(
            cpfEncontrado))
        {
            return null;
        }

        var encontrado =
            SomenteDigitos(
                cpfEncontrado);

        var esperado =
            SomenteDigitos(
                cpfEsperado);

        if (encontrado.Length != 11 ||
            esperado.Length != 11)
        {
            return null;
        }

        return encontrado == esperado;
    }

    private static bool CpfEhValido(
        string cpf)
    {
        if (cpf.Length != 11)
        {
            return false;
        }

        if (cpf.All(
            x => x == cpf[0]))
        {
            return false;
        }

        var numeros =
            cpf
                .Select(x =>
                    x - '0')
                .ToArray();

        var soma = 0;

        for (var i = 0; i < 9; i++)
        {
            soma +=
                numeros[i] *
                (10 - i);
        }

        var resto =
            soma % 11;

        var primeiroDigito =
            resto < 2
                ? 0
                : 11 - resto;

        if (numeros[9] !=
            primeiroDigito)
        {
            return false;
        }

        soma = 0;

        for (var i = 0; i < 10; i++)
        {
            soma +=
                numeros[i] *
                (11 - i);
        }

        resto =
            soma % 11;

        var segundoDigito =
            resto < 2
                ? 0
                : 11 - resto;

        return numeros[10] ==
               segundoDigito;
    }

    private static string SomenteDigitos(
        string valor)
    {
        return new string(
            valor
                .Where(char.IsDigit)
                .ToArray());
    }

    // ======================================================
    // Nome
    // ======================================================

    private static bool? CompararNome(
        string? nomeEncontrado,
        string nomeEsperado)
    {
        if (string.IsNullOrWhiteSpace(
            nomeEncontrado))
        {
            return null;
        }

        var encontrado =
            NormalizarNome(
                nomeEncontrado);

        var esperado =
            NormalizarNome(
                nomeEsperado);

        return encontrado == esperado;
    }

    private static string NormalizarNome(
        string valor)
    {
        var semAcentos =
            RemoverAcentos(
                valor);

        var palavras =
            semAcentos
                .Split(
                    ' ',
                    StringSplitOptions
                        .RemoveEmptyEntries);

        return string.Join(
                ' ',
                palavras)
            .ToUpperInvariant();
    }

    private static string RemoverAcentos(
        string valor)
    {
        var normalizado =
            valor.Normalize(
                NormalizationForm.FormD);

        var builder =
            new StringBuilder();

        foreach (var caractere in normalizado)
        {
            if (CharUnicodeInfo
                    .GetUnicodeCategory(caractere)
                != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(
                    caractere);
            }
        }

        return builder
            .ToString()
            .Normalize(
                NormalizationForm.FormC);
    }

    // ======================================================
    // Listas
    // ======================================================

    private static void AdicionarSeNaoExistir(
        ICollection<string> lista,
        string valor)
    {
        if (lista.Any(
            x => string.Equals(
                x,
                valor,
                StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        lista.Add(
            valor);
    }
}