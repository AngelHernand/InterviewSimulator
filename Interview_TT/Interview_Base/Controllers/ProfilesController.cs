using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Interview_Base.DTOs.Common;
using Interview_Base.DTOs.Profile;
using Interview_Base.Services.Interfaces;

namespace Interview_Base.Controllers;

[ApiController]
[Route("api/profiles")]
[Produces("application/json")]
[Authorize]
public class ProfilesController : ControllerBase
{
    private readonly IProfileService _profileService;

    public ProfilesController(IProfileService profileService)
    {
        _profileService = profileService;
    }

    // Lista todas las áreas con conteo de perfiles
    [HttpGet("areas")]
    [ProducesResponseType(typeof(ApiResponseDto<List<ITAreaDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAreas()
    {
        var result = await _profileService.GetAreasAsync();
        return Ok(result);
    }

    // Lista perfiles con filtros opcionales por área y nivel
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponseDto<List<ITProfileListDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProfiles(
        [FromQuery] int? areaId = null,
        [FromQuery] string? level = null)
    {
        var result = await _profileService.GetProfilesAsync(areaId, level);
        return Ok(result);
    }

    // Detalle completo de un perfil
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponseDto<ITProfileDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponseDto<ITProfileDetailDto>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfileById(int id)
    {
        var result = await _profileService.GetProfileByIdAsync(id);
        if (!result.Success)
            return NotFound(result);
        return Ok(result);
    }

    // Stack del perfil filtrado por nivel (core vs complementario)
    [HttpGet("{id:int}/stack")]
    [ProducesResponseType(typeof(ApiResponseDto<ProfileStackDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponseDto<ProfileStackDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponseDto<ProfileStackDto>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfileStack(int id, [FromQuery] string level = "Junior")
    {
        var result = await _profileService.GetProfileStackAsync(id, level);
        if (!result.Success)
        {
            if (result.Message.Contains("no encontrado"))
                return NotFound(result);
            return BadRequest(result);
        }
        return Ok(result);
    }
}
