using Microsoft.AspNetCore.Mvc;
using TrabajoSocial.Api.Authorization;
using TrabajoSocial.Application.Dashboard;
using TrabajoSocial.Domain.Constants;

namespace TrabajoSocial.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Produces("application/json")]
public sealed class DashboardController(IDashboardService dashboard) : ControllerBase
{
    /// <param name="date">Hoy en el navegador (aaaa-mm-dd), para que "hoy" y "este mes" sean los del usuario.</param>
    [HttpGet("summary")]
    [HasPermission(MenuCodes.Home, PermissionAction.View)]
    public async Task<ActionResult<DashboardSummaryDto>> GetSummary([FromQuery] DateOnly? date, CancellationToken ct)
        => Ok(await dashboard.GetSummaryAsync(date, ct));
}
