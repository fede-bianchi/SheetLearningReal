using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MusicApp.Application.Common;
using MusicApp.Application.DTOs;
using MusicApp.Application.Interfaces;
using MusicApp.Application.UseCases.Payments;
using MusicApp.Web.Models;

namespace MusicApp.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting("GeneralPolicy")]
public class PaymentsController : ControllerBase
{
    private readonly CreateProCheckoutHandler _createProCheckoutHandler;
    private readonly CreateBundleCheckoutHandler _createBundleCheckoutHandler;
    private readonly HandleStripeWebhookHandler _webhookHandler;
    private readonly IPaymentRepository _paymentRepo;
    private readonly IStripeService _stripeService;

    public PaymentsController(
        CreateProCheckoutHandler createProCheckoutHandler,
        CreateBundleCheckoutHandler createBundleCheckoutHandler,
        HandleStripeWebhookHandler webhookHandler,
        IPaymentRepository paymentRepo,
        IStripeService stripeService)
    {
        _createProCheckoutHandler = createProCheckoutHandler;
        _createBundleCheckoutHandler = createBundleCheckoutHandler;
        _webhookHandler = webhookHandler;
        _paymentRepo = paymentRepo;
        _stripeService = stripeService;
    }

    [HttpPost("checkout/pro")]
    [Authorize]
    public async Task<IActionResult> CheckoutPro([FromBody] CheckoutRequest request)
    {
        var userId = GetCurrentUserId();
        var result = await _createProCheckoutHandler.HandleAsync(userId, request);

        if (!result.IsSuccess)
        {
            return StatusCode(
                StatusCodes.Status400BadRequest,
                new ApiError(result.ErrorCode ?? "BAD_REQUEST",
                    result.ErrorMessage ?? "Richiesta non valida."));
        }

        return Ok(result.Value);
    }

    [HttpPost("checkout/ultra")]
    [Authorize]
    public async Task<IActionResult> CheckoutUltra([FromBody] CheckoutRequest request)
    {
        var userId = GetCurrentUserId();
        var result = await _createProCheckoutHandler.HandleUltraAsync(userId, request);

        if (!result.IsSuccess)
        {
            return StatusCode(
                StatusCodes.Status400BadRequest,
                new ApiError(result.ErrorCode ?? "BAD_REQUEST",
                    result.ErrorMessage ?? "Richiesta non valida."));
        }

        return Ok(result.Value);
    }

    [HttpPost("checkout/bundle/{id:int}")]
    [Authorize]
    public async Task<IActionResult> CheckoutBundle(
        [FromRoute] int id, [FromBody] CheckoutRequest request)
    {
        var userId = GetCurrentUserId();
        var result = await _createBundleCheckoutHandler.HandleAsync(
            userId, id, request);

        if (!result.IsSuccess)
        {
            return result.ErrorCode switch
            {
                ErrorCodes.BundleNotFoundForCheckout => StatusCode(
                    StatusCodes.Status404NotFound,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                ErrorCodes.BundleInactive => StatusCode(
                    StatusCodes.Status422UnprocessableEntity,
                    new ApiError(result.ErrorCode!, result.ErrorMessage!)),
                _ => StatusCode(
                    StatusCodes.Status400BadRequest,
                    new ApiError(result.ErrorCode ?? "BAD_REQUEST",
                        result.ErrorMessage ?? "Richiesta non valida."))
            };
        }

        return Ok(result.Value);
    }

    [HttpPost("{id:int}/confirm")]
    [Authorize]
    public async Task<IActionResult> ConfirmPayment([FromRoute] int id)
    {
        var payment = await _paymentRepo.GetByIdAsync(id);
        if (payment is null)
        {
            return StatusCode(
                StatusCodes.Status404NotFound,
                new ApiError("PAYMENT_NOT_FOUND", "Pagamento non trovato."));
        }

        if (payment.Stato == "completed")
        {
            return Ok(new { status = "completed" });
        }

        if (string.IsNullOrEmpty(payment.RiferimentoEsterno))
        {
            return StatusCode(
                StatusCodes.Status400BadRequest,
                new ApiError("NO_SESSION", "Nessuna sessione Stripe associata."));
        }

        var session = await _stripeService.GetSessionAsync(
            payment.RiferimentoEsterno);

        if (session is null)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new ApiError("STRIPE_ERROR", "Impossibile recuperare la sessione Stripe."));
        }

        if (session.PaymentStatus != "paid")
        {
            return StatusCode(
                StatusCodes.Status402PaymentRequired,
                new ApiError("PAYMENT_NOT_PAID", "Il pagamento non risulta completato su Stripe."));
        }

        await _webhookHandler.ProcessCompletedSessionAsync(session);

        return Ok(new { status = "completed" });
    }

    private int GetCurrentUserId()
    {
        return int.Parse(User.FindFirstValue("sub")!);
    }
}
