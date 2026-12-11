using AnaliseDocumental.Api.Contracts.AnalisesDocumentais;
using AnaliseDocumental.Application.AnalisesDocumentais.Commands.CadastrarAnaliseDocumental;
using Microsoft.AspNetCore.Mvc;

namespace AnaliseDocumental.Api.Controllers;

[ApiController]
[Route("api/analises-documentais")]
public class AnalisesDocumentaisController : ControllerBase
{
    private readonly CadastrarAnaliseDocumentalHandler _handler;

    public AnalisesDocumentaisController(
        CadastrarAnaliseDocumentalHandler handler)
    {
        _handler = handler;
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Cadastrar(
        [FromForm] CadastrarAnaliseDocumentalRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Arquivo is null || request.Arquivo.Length == 0)
            return BadRequest("Arquivo é obrigatório.");

        await using var stream = request.Arquivo.OpenReadStream();

        var command = new CadastrarAnaliseDocumentalCommand(
            request.NomeCompleto,
            request.Cpf,
            request.Email,
            stream,
            request.Arquivo.FileName,
            request.Arquivo.ContentType);

        var id = await _handler.HandleAsync(
            command,
            cancellationToken);

        return StatusCode(
            StatusCodes.Status201Created,
            new
            {
                id
            });
    }
}