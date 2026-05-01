using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Interview_Base.DTOs.Common;
using Interview_Base.DTOs.Technology;
using Interview_Base.Services.Interfaces;

namespace Interview_Base.Controllers;

[ApiController]
[Route("api/technologies")]
[Produces("application/json")]
[Authorize]
public class TechnologiesController : ControllerBase
{
    private readonly ITechnologyService _techService;

    public TechnologiesController(ITechnologyService techService)
    {
        _techService = techService;
    }

    // Estado de scraping por tecnología (solo admin)
    [HttpGet("scraping-status")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(typeof(ApiResponseDto<List<TechnologyStatusDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetScrapingStatus()
    {
        var result = await _techService.GetScrapingStatusAsync();
        return Ok(result);
    }
}
