using Interview_Base.DTOs.Common;
using Interview_Base.DTOs.Technology;

namespace Interview_Base.Services.Interfaces;

public interface ITechnologyService
{
    Task<ApiResponseDto<List<TechnologyStatusDto>>> GetScrapingStatusAsync();
}
