using MusicApp.Application.Common;
using MusicApp.Application.DTOs;
using MusicApp.Application.Interfaces;
using MusicApp.Domain.Entities;

namespace MusicApp.Application.UseCases.Teachers;

public class UpdateMyTeacherProfileHandler
{
    private readonly ITeacherProfileRepository _teacherProfileRepository;

    public UpdateMyTeacherProfileHandler(ITeacherProfileRepository teacherProfileRepository)
    {
        _teacherProfileRepository = teacherProfileRepository;
    }

    public async Task<Result<TeacherProfileDto>> HandleAsync(
        int userId, UpdateTeacherProfileRequest request)
    {
        var profile = await _teacherProfileRepository.GetByUserIdAsync(userId);
        if (profile is null)
        {
            profile = await _teacherProfileRepository.CreateAsync(new TeacherProfile
            {
                UserId = userId,
                Bio = null,
                Specializzazioni = null,
                VisibileA = "tutti",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        }

        if (request.Bio is not null)
            profile.Bio = request.Bio;
        if (request.Specializzazioni is not null)
            profile.Specializzazioni = request.Specializzazioni;
        profile.VisibileA = request.VisibileA;
        profile.UpdatedAt = DateTime.UtcNow;

        await _teacherProfileRepository.UpdateAsync(profile);

        var dto = new TeacherProfileDto(
            profile.Id,
            profile.UserId,
            profile.User?.Nickname ?? string.Empty,
            profile.User?.Strumento,
            profile.User?.Descrizione,
            profile.Bio,
            profile.Specializzazioni,
            profile.VisibileA,
            profile.Categories.Select(c => c.Categoria).ToArray(),
            profile.CreatedAt
        );

        return Result<TeacherProfileDto>.Ok(dto);
    }
}
