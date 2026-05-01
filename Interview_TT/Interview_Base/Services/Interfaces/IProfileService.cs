using Interview_Base.DTOs.Common;
using Interview_Base.DTOs.Profile;
using Interview_Base.Models.Profiles;

namespace Interview_Base.Services.Interfaces;

public interface IProfileService
{
    Task<ApiResponseDto<List<ITAreaDto>>> GetAreasAsync();
    Task<ApiResponseDto<List<ITProfileListDto>>> GetProfilesAsync(int? areaId, string? level);
    Task<ApiResponseDto<ITProfileDetailDto>> GetProfileByIdAsync(int id);
    Task<ApiResponseDto<ProfileStackDto>> GetProfileStackAsync(int id, string level);

    // Fase 2: resuelve perfil + tecnologías validadas para armar una entrevista.
    // Retorna (profile, techs, null) si todo OK; (null, [], error) si no.
    Task<(ITProfile? Profile, List<Technology> Technologies, string? Error)> LoadForInterviewAsync(
        int profileId, string level, IReadOnlyList<int> selectedTechIds);
}
