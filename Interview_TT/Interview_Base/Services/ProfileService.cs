using Microsoft.EntityFrameworkCore;
using Interview_Base.Data;
using Interview_Base.DTOs.Common;
using Interview_Base.DTOs.Profile;
using Interview_Base.Models.Profiles;
using Interview_Base.Services.Interfaces;

namespace Interview_Base.Services;

public class ProfileService : IProfileService
{
    private readonly UsersDbContext _db;

    public ProfileService(UsersDbContext db)
    {
        _db = db;
    }

    public async Task<ApiResponseDto<List<ITAreaDto>>> GetAreasAsync()
    {
        var areas = await _db.ITAreas
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Select(a => new ITAreaDto
            {
                Id = a.Id,
                Name = a.Name,
                ColorHex = a.ColorHex,
                ProfileCount = a.Profiles.Count
            })
            .ToListAsync();

        return ApiResponseDto<List<ITAreaDto>>.Ok(areas);
    }

    public async Task<ApiResponseDto<List<ITProfileListDto>>> GetProfilesAsync(int? areaId, string? level)
    {
        var query = _db.ITProfiles
            .AsNoTracking()
            .Include(p => p.Area)
            .Include(p => p.AvailableLevels)
            .Include(p => p.ProfileTechnologies)
            .AsQueryable();

        if (areaId.HasValue)
            query = query.Where(p => p.ITAreaId == areaId.Value);

        if (!string.IsNullOrWhiteSpace(level) &&
            Enum.TryParse<SeniorityLevel>(level, true, out var parsedLevel))
        {
            query = query.Where(p => p.AvailableLevels.Any(l => l.Level == parsedLevel));
        }

        var profiles = await query
            .OrderBy(p => p.ITAreaId).ThenBy(p => p.Name)
            .Select(p => new ITProfileListDto
            {
                Id = p.Id,
                Name = p.Name,
                Icon = p.Icon,
                Description = p.Description,
                AreaId = p.ITAreaId,
                AreaName = p.Area.Name,
                AreaColorHex = p.Area.ColorHex,
                Levels = p.AvailableLevels
                    .OrderBy(l => l.Level)
                    .Select(l => l.Level.ToString())
                    .ToList(),
                TechnologyCount = p.ProfileTechnologies.Count
            })
            .ToListAsync();

        return ApiResponseDto<List<ITProfileListDto>>.Ok(profiles);
    }

    public async Task<ApiResponseDto<ITProfileDetailDto>> GetProfileByIdAsync(int id)
    {
        var profile = await _db.ITProfiles
            .AsNoTracking()
            .Include(p => p.Area)
            .Include(p => p.AvailableLevels)
            .Include(p => p.Certifications)
            .Include(p => p.ProfileTechnologies).ThenInclude(pt => pt.Technology)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (profile is null)
            return ApiResponseDto<ITProfileDetailDto>.Fail($"Perfil con id {id} no encontrado.");

        var dto = new ITProfileDetailDto
        {
            Id = profile.Id,
            Name = profile.Name,
            Icon = profile.Icon,
            Description = profile.Description,
            Area = new ITAreaDto
            {
                Id = profile.Area.Id,
                Name = profile.Area.Name,
                ColorHex = profile.Area.ColorHex,
                ProfileCount = 0
            },
            Levels = profile.AvailableLevels
                .OrderBy(l => l.Level)
                .Select(l => l.Level.ToString())
                .ToList(),
            Technologies = profile.ProfileTechnologies
                .OrderByDescending(pt => pt.IsCore)
                .ThenBy(pt => pt.Technology.Name)
                .Select(pt => new ProfileTechnologyDto
                {
                    Id = pt.Technology.Id,
                    Name = pt.Technology.Name,
                    Category = pt.Technology.Category,
                    IsCore = pt.IsCore,
                    MinLevel = pt.MinLevel.ToString(),
                    IsScraped = pt.Technology.IsScraped
                })
                .ToList(),
            Certifications = profile.Certifications
                .OrderBy(c => c.Id)
                .Select(c => c.Name)
                .ToList()
        };

        return ApiResponseDto<ITProfileDetailDto>.Ok(dto);
    }

    public async Task<(ITProfile? Profile, List<Technology> Technologies, string? Error)> LoadForInterviewAsync(
        int profileId, string level, IReadOnlyList<int> selectedTechIds)
    {
        if (!Enum.TryParse<SeniorityLevel>(level, true, out var parsedLevel))
            return (null, new(), $"Nivel inválido: {level}. Debe ser Junior, Mid o Senior.");

        var profile = await _db.ITProfiles
            .AsNoTracking()
            .Include(p => p.AvailableLevels)
            .Include(p => p.ProfileTechnologies).ThenInclude(pt => pt.Technology)
            .FirstOrDefaultAsync(p => p.Id == profileId);

        if (profile is null)
            return (null, new(), $"Perfil con id {profileId} no encontrado.");

        if (!profile.AvailableLevels.Any(l => l.Level == parsedLevel))
            return (null, new(), $"El perfil {profile.Name} no ofrece el nivel {level}.");

        var allowedIds = profile.ProfileTechnologies
            .Where(pt => (int)pt.MinLevel <= (int)parsedLevel)
            .Select(pt => pt.TechnologyId)
            .ToHashSet();

        var requested = selectedTechIds.Distinct().ToList();
        if (requested.Count == 0)
            return (null, new(), "Debes seleccionar al menos una tecnología.");

        var invalid = requested.Where(id => !allowedIds.Contains(id)).ToList();
        if (invalid.Count > 0)
            return (null, new(), $"Las tecnologías {string.Join(", ", invalid)} no pertenecen al perfil o no están disponibles en el nivel {level}.");

        var techs = profile.ProfileTechnologies
            .Where(pt => requested.Contains(pt.TechnologyId))
            .Select(pt => pt.Technology)
            .DistinctBy(t => t.Id)
            .ToList();

        return (profile, techs, null);
    }

    public async Task<ApiResponseDto<ProfileStackDto>> GetProfileStackAsync(int id, string level)
    {
        if (!Enum.TryParse<SeniorityLevel>(level, true, out var parsedLevel))
            return ApiResponseDto<ProfileStackDto>.Fail($"Nivel inválido: {level}. Debe ser Junior, Mid o Senior.");

        var profile = await _db.ITProfiles
            .AsNoTracking()
            .Include(p => p.AvailableLevels)
            .Include(p => p.ProfileTechnologies).ThenInclude(pt => pt.Technology)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (profile is null)
            return ApiResponseDto<ProfileStackDto>.Fail($"Perfil con id {id} no encontrado.");

        if (!profile.AvailableLevels.Any(l => l.Level == parsedLevel))
            return ApiResponseDto<ProfileStackDto>.Fail($"El perfil {profile.Name} no ofrece el nivel {level}.");

        var relevantTechs = profile.ProfileTechnologies
            .Where(pt => (int)pt.MinLevel <= (int)parsedLevel)
            .Select(pt => new ProfileTechnologyDto
            {
                Id = pt.Technology.Id,
                Name = pt.Technology.Name,
                Category = pt.Technology.Category,
                IsCore = pt.IsCore,
                MinLevel = pt.MinLevel.ToString(),
                IsScraped = pt.Technology.IsScraped
            })
            .OrderBy(t => t.Name)
            .ToList();

        var dto = new ProfileStackDto
        {
            ProfileId = profile.Id,
            ProfileName = profile.Name,
            Level = parsedLevel.ToString(),
            CoreTechnologies = relevantTechs.Where(t => t.IsCore).ToList(),
            ComplementaryTechnologies = relevantTechs.Where(t => !t.IsCore).ToList()
        };

        return ApiResponseDto<ProfileStackDto>.Ok(dto);
    }
}
