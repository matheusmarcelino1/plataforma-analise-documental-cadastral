using AnaliseDocumental.Application.Abstractions.Conciliacao;
using AnaliseDocumental.Infrastructure.Persistence.MongoDB.Conciliacao;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AnaliseDocumental.Api.Controllers;

public sealed record RegistrarEvidenciaConciliacaoRequest(
    Guid AnaliseId,
    Guid RegistroId,
    string Descricao,
    string ReferenciaEvidencia);

public sealed record EncerrarConciliacaoRequest(
    Guid AnaliseId,
    Guid DecisaoId,
    Guid RegistroEvidenciaId,
    string Resultado,
    string Justificativa);

[ApiController]
[Route("api/administracao/conciliacoes")]
[Authorize(Policy = "OperadorConciliacao")]
public sealed class ConciliacoesController : ControllerBase
{
    private readonly IConsultaConciliacoes _consulta;
    private readonly IRegistroEvidenciaConciliacaoStore _evidencias;
    private readonly IEncerramentoConciliacaoStore _encerramento;

    public ConciliacoesController(
        IConsultaConciliacoes consulta,
        IRegistroEvidenciaConciliacaoStore evidencias,
        IEncerramentoConciliacaoStore encerramento)
    {
        _consulta = consulta;
        _evidencias = evidencias;
        _encerramento = encerramento;
    }

    [HttpGet("encerradas-indeterminadas/{eventoId:guid}")]
    [ProducesResponseType(
        typeof(ConciliacaoEncerradaIndeterminadaDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConciliacaoEncerradaIndeterminadaDto>>
        ObterEncerradaIndeterminada(
            Guid eventoId,
            CancellationToken cancellationToken)
    {
        if (eventoId == Guid.Empty)
        {
            return BadRequest(new
            {
                erro = "EventoId obrigatorio."
            });
        }

        var registro = await _consulta
            .ObterEncerradaIndeterminadaAsync(
                eventoId,
                cancellationToken);

        if (registro is null)
        {
            return NotFound();
        }

        return Ok(registro);
    }

    [HttpGet("encerradas-indeterminadas")]
    [ProducesResponseType(
        typeof(IReadOnlyList<ConciliacaoEncerradaIndeterminadaDto>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<
        IReadOnlyList<ConciliacaoEncerradaIndeterminadaDto>>>
        ListarEncerradasIndeterminadas(
            CancellationToken cancellationToken)
    {
        var registros = await _consulta
            .ListarEncerradasIndeterminadasAsync(cancellationToken);

        return Ok(registros);
    }

    [HttpGet("pendentes")]
    [ProducesResponseType(
        typeof(IReadOnlyList<ConciliacaoPendenteDto>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ConciliacaoPendenteDto>>>
        ListarPendentes(CancellationToken cancellationToken)
    {
        var pendencias = await _consulta
            .ListarPendentesAsync(cancellationToken);

        return Ok(pendencias);
    }

    [HttpPost("{eventoId:guid}/evidencias")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RegistrarEvidencia(
        Guid eventoId,
        [FromBody] RegistrarEvidenciaConciliacaoRequest requisicao,
        CancellationToken cancellationToken)
    {
        var responsavel = User.FindFirst("sub")?.Value;

        if (string.IsNullOrWhiteSpace(responsavel))
        {
            return Forbid();
        }

        if (eventoId == Guid.Empty ||
            requisicao.AnaliseId == Guid.Empty ||
            requisicao.RegistroId == Guid.Empty ||
            string.IsNullOrWhiteSpace(requisicao.Descricao) ||
            string.IsNullOrWhiteSpace(requisicao.ReferenciaEvidencia))
        {
            return BadRequest(new
            {
                erro = "Dados obrigatorios invalidos."
            });
        }

        try
        {
            var criada = await _evidencias.RegistrarAsync(
                eventoId,
                requisicao.AnaliseId,
                requisicao.RegistroId,
                responsavel,
                requisicao.Descricao,
                requisicao.ReferenciaEvidencia,
                cancellationToken);

            return Ok(new
            {
                registrada = criada,
                registroId = requisicao.RegistroId
            });
        }
        catch (ArgumentException)
        {
            return BadRequest(new
            {
                erro = "Dados da evidencia invalidos."
            });
        }
        catch (InvalidOperationException)
        {
            return Conflict(new
            {
                erro = "Conciliacao inexistente, estado incompativel " +
                       "ou conflito com registro anterior."
            });
        }
    }

    [HttpPost("{eventoId:guid}/encerramento")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Encerrar(
        Guid eventoId,
        [FromBody] EncerrarConciliacaoRequest requisicao,
        CancellationToken cancellationToken)
    {
        var responsavel = User.FindFirst("sub")?.Value;

        if (string.IsNullOrWhiteSpace(responsavel))
        {
            return Forbid();
        }

        if (eventoId == Guid.Empty ||
            requisicao.AnaliseId == Guid.Empty ||
            requisicao.DecisaoId == Guid.Empty ||
            requisicao.RegistroEvidenciaId == Guid.Empty ||
            string.IsNullOrWhiteSpace(requisicao.Justificativa))
        {
            return BadRequest(new
            {
                erro = "Dados obrigatorios invalidos."
            });
        }

        // Ainda nao existe integracao com envio real de e-mails.
        // Nao permitimos declarar que um envio foi comprovado.
        if (requisicao.Resultado != "ResultadoIndeterminado")
        {
            return BadRequest(new
            {
                erro = "Somente ResultadoIndeterminado e permitido " +
                       "nesta fase do projeto."
            });
        }

        try
        {
            var encerrada = await _encerramento.EncerrarAsync(
                eventoId,
                requisicao.AnaliseId,
                requisicao.DecisaoId,
                requisicao.RegistroEvidenciaId,
                responsavel,
                requisicao.Resultado,
                requisicao.Justificativa,
                cancellationToken);

            return Ok(new
            {
                encerrada,
                decisaoId = requisicao.DecisaoId,
                resultado = requisicao.Resultado
            });
        }
        catch (ArgumentException)
        {
            return BadRequest(new
            {
                erro = "Dados do encerramento invalidos."
            });
        }
        catch (InvalidOperationException)
        {
            return Conflict(new
            {
                erro = "Conciliacao inexistente, evidencia ausente " +
                       "ou decisao conflitante."
            });
        }
    }
}
