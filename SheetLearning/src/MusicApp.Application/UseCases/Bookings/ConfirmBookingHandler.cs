using Microsoft.Extensions.Options;
using MusicApp.Application.Common;
using MusicApp.Application.DTOs;
using MusicApp.Application.Interfaces;
using MusicApp.Application.Options;

namespace MusicApp.Application.UseCases.Bookings;

public class ConfirmBookingHandler
{
    private readonly ILessonBookingRepository _bookingRepository;
    private readonly IUserRepository _userRepository;
    private readonly ILessonBundlePurchaseRepository _bundlePurchaseRepository;
    private readonly ISubscriptionRepository _subscriptionRepository;
    private readonly INotificationService _notificationService;
    private readonly IOptions<PlansOptions> _plansOptions;

    public ConfirmBookingHandler(
        ILessonBookingRepository bookingRepository,
        IUserRepository userRepository,
        ILessonBundlePurchaseRepository bundlePurchaseRepository,
        ISubscriptionRepository subscriptionRepository,
        INotificationService notificationService,
        IOptions<PlansOptions> plansOptions)
    {
        _bookingRepository = bookingRepository;
        _userRepository = userRepository;
        _bundlePurchaseRepository = bundlePurchaseRepository;
        _subscriptionRepository = subscriptionRepository;
        _notificationService = notificationService;
        _plansOptions = plansOptions;
    }

    public async Task<Result<LessonBookingDto>> HandleAsync(int bookingId)
    {
        var booking = await _bookingRepository.GetByIdAsync(bookingId);
        if (booking is null)
            return Result<LessonBookingDto>.Fail(
                ErrorCodes.BookingNotFound, "Prenotazione non trovata.");

        if (booking.Stato != "proposta")
            return Result<LessonBookingDto>.Fail(
                ErrorCodes.BookingInvalidTransition,
                "Can only confirm a booking in 'proposta' state.");

        booking.Stato = "confermata";
        booking.UpdatedAt = DateTime.UtcNow;
        await _bookingRepository.UpdateAsync(booking);

        if (booking.BundlePurchaseId.HasValue)
        {
            var purchase = await _bundlePurchaseRepository
                .GetByIdAsync(booking.BundlePurchaseId.Value);
            if (purchase != null && purchase.LezioniUsate < purchase.LezioniTotali)
            {
                purchase.LezioniUsate += 1;
                await _bundlePurchaseRepository.UpdateAsync(purchase);

                var remaining = await _bundlePurchaseRepository
                    .GetTotalRemainingLessonsAsync(purchase.UserId);
                if (remaining <= 0)
                {
                    var downgradeUser = await _userRepository
                        .GetByIdAsync(purchase.UserId);
                    if (downgradeUser != null && downgradeUser.PlanId > 1)
                    {
                        downgradeUser.PlanId = 1;
                        downgradeUser.RoleId = 4;
                        await _userRepository.UpdateAsync(downgradeUser);
                    }

                    var sub = await _subscriptionRepository
                        .GetActiveByUserAsync(purchase.UserId);
                    if (sub != null)
                    {
                        sub.IsActive = false;
                        await _subscriptionRepository.UpdateAsync(sub);
                    }
                }
            }
        }

        var teacher = await _userRepository.GetByIdAsync(booking.TeacherId);
        if (teacher != null)
        {
            teacher.Saldo += _plansOptions.Value.TeacherEarningPerLesson;
            await _userRepository.UpdateAsync(teacher);
        }

        _ = _notificationService.SendLezioneConfermataAsync(
            booking,
            teacher?.Nickname ?? "Insegnante");

        var dto = new LessonBookingDto(
            booking.Id,
            booking.StudentId,
            booking.Student?.Nickname ?? string.Empty,
            booking.TeacherId,
            booking.Teacher?.Nickname ?? string.Empty,
            booking.SlotId,
            booking.Slot?.DataOraInizio ?? default,
            booking.Slot?.DataOraFine ?? default,
            booking.BundlePurchaseId,
            booking.Stato,
            booking.NoteStudente,
            booking.NoteInsegnante,
            booking.CreatedAt,
            booking.UpdatedAt
        );

        return Result<LessonBookingDto>.Ok(dto);
    }
}
