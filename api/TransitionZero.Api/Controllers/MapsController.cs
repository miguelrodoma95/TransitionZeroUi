using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TransitionZero.Api.Services;

namespace TransitionZero.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/maps")]
public sealed class MapsController(AzureMapsTokenService tokenService) : ControllerBase
{
    [HttpGet("token")]
    public async Task<IActionResult> GetToken(CancellationToken cancellationToken)
    {
        if (tokenService.ClientId is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
            {
                Title = "Azure Maps is not configured.",
                Detail = "Set AzureMaps:ClientId to enable map features.",
                Status = StatusCodes.Status503ServiceUnavailable
            });
        }

        var token = await tokenService.GetTokenAsync(cancellationToken);
        return Ok(token);
    }
}
