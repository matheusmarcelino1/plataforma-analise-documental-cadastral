using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AnaliseDocumental.Api.Controllers;

[ApiController]
[Route("api/administracao/diagnostico")]
[Authorize(Policy = "OperadorConciliacao")]
public sealed class DiagnosticoAdministrativoController : ControllerBase
{
    [HttpGet]
    public IActionResult VerificarAutorizacao()
    {
        return Ok(new
        {
            Status = "Autorizado"
        });
    }
}
