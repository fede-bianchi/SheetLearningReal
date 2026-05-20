using Microsoft.Extensions.Options;
using MusicApp.Application.Common;
using MusicApp.Application.DTOs;
using MusicApp.Application.Interfaces;
using MusicApp.Application.Options;
using MusicApp.Domain.Entities;

namespace MusicApp.Application.UseCases.Payments;

public class HandleStripeWebhookHandler
{
    private readonly IPaymentRepository _paymentRepo;
    private readonly ISubscriptionRepository _subscriptionRepo;
    private readonly ILessonBundleRepository _bundleRepo;
    private readonly ILessonBundlePurchaseRepository _bundlePurchaseRepo;
    private readonly IUserRepository _userRepo;
    private readonly IOptions<PlansOptions> _plansOptions;
    private readonly IEmailService _emailService;

    public HandleStripeWebhookHandler(
        IPaymentRepository paymentRepo,
        ISubscriptionRepository subscriptionRepo,
        ILessonBundleRepository bundleRepo,
        ILessonBundlePurchaseRepository bundlePurchaseRepo,
        IUserRepository userRepo,
        IOptions<PlansOptions> plansOptions,
        IEmailService emailService)
    {
        _paymentRepo = paymentRepo;
        _subscriptionRepo = subscriptionRepo;
        _bundleRepo = bundleRepo;
        _bundlePurchaseRepo = bundlePurchaseRepo;
        _userRepo = userRepo;
        _plansOptions = plansOptions;
        _emailService = emailService;
    }

    public async Task<Result<bool>> HandleAsync(Stripe.Event stripeEvent)
    {
        return stripeEvent.Type switch
        {
            "checkout.session.completed" => await ProcessCompletedSessionAsync(
                stripeEvent.Data.Object as Stripe.Checkout.Session ?? null!),
            "checkout.session.expired"   => await ProcessExpiredSessionAsync(
                stripeEvent.Data.Object as Stripe.Checkout.Session),
            _                            => Result<bool>.Ok(true)
        };
    }

    public async Task<Result<bool>> ProcessCompletedSessionAsync(
        Stripe.Checkout.Session session)
    {
        var payment = await _paymentRepo
            .GetByReferimentoEsternoAsync(session.Id);
        if (payment == null)
            return Result<bool>.Ok(true);

        if (payment.Stato == "completed")
        {
            var hasSubscription = await _subscriptionRepo.ExistsByPaymentAsync(payment.Id);
            var hasBundlePurchase = await _bundlePurchaseRepo.ExistsByPaymentAsync(payment.Id);
            if (hasSubscription || hasBundlePurchase)
                return Result<bool>.Ok(true);
        }

        session.Metadata.TryGetValue("userId", out var userIdStr);
        session.Metadata.TryGetValue("tipo", out var tipo);
        session.Metadata.TryGetValue("bundleId", out var bundleIdStr);

        if (!int.TryParse(userIdStr, out var userId))
            return Result<bool>.Ok(true);

        if (tipo == "abbonamento_pro" || tipo == "pro" || tipo == "ultra")
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var dataFine = today.AddDays(30);

            var planId = tipo == "ultra" ? 3 : 2;
            var lezioni = tipo == "ultra"
                ? _plansOptions.Value.UltraLezioni
                : _plansOptions.Value.ProLezioni;

            await _subscriptionRepo.CreateAsync(new Subscription
            {
                UserId = userId,
                PlanId = planId,
                PaymentId = payment.Id,
                DataInizio = today,
                DataFine = dataFine,
                IsActive = true,
                RinnovoAutomatico = true
            });

            await _bundlePurchaseRepo.CreateAsync(
                new LessonBundlePurchase
                {
                    UserId = userId,
                    BundleId = null,
                    LezioniTotali = lezioni,
                    LezioniUsate = 0,
                    PaymentId = payment.Id,
                    CreatedAt = DateTime.UtcNow,
                    ExpiresAt = null
                });

            var user = await _userRepo.GetByIdAsync(userId);
            if (user != null)
            {
                user.PlanId = planId;
                user.RoleId = tipo == "ultra" ? 5 : 3;
                await _userRepo.UpdateAsync(user);

                var planName = tipo == "ultra" ? "Ultra" : "Pro";
                var amount = tipo == "ultra"
                    ? _plansOptions.Value.UltraPriceEur
                    : _plansOptions.Value.ProPriceEur;

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _emailService.SendPaymentConfirmationEmailAsync(
                            user.Email, user.Nome, planName, amount, lezioni);
                    }
                    catch { }
                });
            }
        }
        else if (tipo == "bundle_lezioni"
            && int.TryParse(bundleIdStr, out var bundleId))
        {
            var bundle = await _bundleRepo.GetByIdAsync(bundleId);
            if (bundle == null)
                return Result<bool>.Ok(true);

            DateTime? expiresAt = bundle.ExpiresAfterDays.HasValue
                ? DateTime.UtcNow.AddDays(bundle.ExpiresAfterDays.Value)
                : null;

            await _bundlePurchaseRepo.CreateAsync(
                new LessonBundlePurchase
                {
                    UserId = userId,
                    BundleId = bundleId,
                    LezioniTotali = bundle.NumeroLezioni,
                    LezioniUsate = 0,
                    PaymentId = payment.Id,
                    CreatedAt = DateTime.UtcNow,
                    ExpiresAt = expiresAt
                });
        }

        payment.Stato = "completed";
        payment.UpdatedAt = DateTime.UtcNow;
        await _paymentRepo.UpdateAsync(payment);

        return Result<bool>.Ok(true);
    }

    public async Task<Result<bool>> ProcessExpiredSessionAsync(
        Stripe.Checkout.Session? session)
    {
        if (session == null) return Result<bool>.Ok(true);

        var payment = await _paymentRepo
            .GetByReferimentoEsternoAsync(session.Id);

        if (payment == null)          return Result<bool>.Ok(true);
        if (payment.Stato != "pending") return Result<bool>.Ok(true);

        payment.Stato     = "failed";
        payment.UpdatedAt = DateTime.UtcNow;
        await _paymentRepo.UpdateAsync(payment);

        return Result<bool>.Ok(true);
    }
}
