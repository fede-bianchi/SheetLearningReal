using Microsoft.Extensions.Options;
using MusicApp.Application.Common;
using MusicApp.Application.DTOs;
using MusicApp.Application.Interfaces;
using MusicApp.Domain.Entities;
using MusicApp.Application.Options;

namespace MusicApp.Application.UseCases.Payments;

public class CreateProCheckoutHandler
{
    private readonly IPaymentRepository _paymentRepo;
    private readonly IStripeService _stripeService;
    private readonly IOptions<PlansOptions> _options;

    public CreateProCheckoutHandler(
        IPaymentRepository paymentRepo,
        IStripeService stripeService,
        IOptions<PlansOptions> options)
    {
        _paymentRepo = paymentRepo;
        _stripeService = stripeService;
        _options = options;
    }

    public async Task<Result<CheckoutSessionDto>> HandleAsync(
        int userId, CheckoutRequest request)
    {
        return await CreatePlanCheckoutAsync(userId, request, 2, "pro");
    }

    public async Task<Result<CheckoutSessionDto>> HandleUltraAsync(
        int userId, CheckoutRequest request)
    {
        return await CreatePlanCheckoutAsync(userId, request, 3, "ultra");
    }

    private async Task<Result<CheckoutSessionDto>> CreatePlanCheckoutAsync(
        int userId, CheckoutRequest request, int planId, string tipo)
    {
        var price = tipo == "ultra"
            ? _options.Value.UltraPriceEur
            : _options.Value.ProPriceEur;

        var productName = tipo == "ultra"
            ? "Piano Ultra -- 20 lezioni"
            : "Piano Pro -- 10 lezioni";

        var payment = await _paymentRepo.CreateAsync(new Payment
        {
            UserId = userId,
            Importo = price,
            Valuta = "EUR",
            Stato = "pending",
            Tipo = tipo,
            MetodoPagamento = "card",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });

        var metadata = new Dictionary<string, string>
        {
            { "userId", userId.ToString() },
            { "tipo", tipo },
            { "planId", planId.ToString() },
            { "paymentId", payment.Id.ToString() }
        };

        var (sessionUrl, sessionId) = await _stripeService.CreateCheckoutSessionAsync(
            productName: productName,
            amount: price,
            currency: "eur",
            successUrl: request.SuccessUrl,
            cancelUrl: request.CancelUrl,
            metadata: metadata);

        payment.RiferimentoEsterno = sessionId;
        await _paymentRepo.UpdateAsync(payment);

        return Result<CheckoutSessionDto>.Ok(new CheckoutSessionDto(sessionUrl, payment.Id));
    }
}
