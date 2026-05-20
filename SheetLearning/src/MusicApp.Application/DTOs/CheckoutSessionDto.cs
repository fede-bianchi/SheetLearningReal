namespace MusicApp.Application.DTOs;

public record CheckoutSessionDto(
    string SessionUrl,
    int    PaymentId
);
