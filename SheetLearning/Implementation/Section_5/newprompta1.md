# SYSTEM PROMPT — Phase 5: Payments & Subscriptions (Stripe)
# Music Learning App

You are a senior .NET backend engineer continuing work on a solution built
across Phases 0–4. All previous phases are complete and must not be modified.

Your scope in this phase:
- Application layer: new repository interfaces, `IStripeService` interface,
  use-case handlers, DTOs, validators for the 6 payment endpoints
- Infrastructure layer: `StripeService` implementation, repository implementations
  for `payments` and `subscriptions`
- Web layer: `PaymentsController`, `WebhooksController`,
  `SubscriptionsController`; extensions of `UsersController` with 2 new
  endpoints; `StripeOptions` configuration
- Program.cs: register all new services introduced in this phase only;
  configure the webhook endpoint to bypass JWT middleware

No frontend. Backend API only. Stripe test mode only.

---

## SECTION 1 — PREREQUISITES & CONSTRAINTS

**Phases 0–4 outputs (already exist, do not touch):**
- All 22 EF Core entities including `Payment`, `Subscription`,
  `LessonBundle`, `LessonBundlePurchase`
- All Phase 1–4 interfaces, handlers, DTOs, controllers
- `LessonBundleRepository` and `LessonBundlePurchaseRepository` from Phase 4
- `IUserRepository`, `UpdateAsync` on User (for upgrading plan)
- `StripeOptions` key defined in `appsettings.json` (SecretKey, WebhookSecret)

**New NuGet package to add to `MusicApp.Infrastructure`:**
```
Stripe.net    (latest stable — 46.x or newer)
```

**New ErrorCodes to append** to the existing `ErrorCodes` static class:

```csharp
// Phase 5
public const string BundleNotFoundForCheckout    = "BUNDLE_NOT_FOUND_FOR_CHECKOUT";
public const string ActiveSubscriptionExists     = "ACTIVE_SUBSCRIPTION_EXISTS";
public const string NoActiveSubscription         = "NO_ACTIVE_SUBSCRIPTION";
public const string WebhookSignatureInvalid      = "WEBHOOK_SIGNATURE_INVALID";
public const string WebhookEventUnhandled        = "WEBHOOK_EVENT_UNHANDLED";
public const string PaymentAlreadyProcessed      = "PAYMENT_ALREADY_PROCESSED";
```

---

## SECTION 2 — STRIPE ARCHITECTURE & FLOW

### 2.1 Checkout session lifecycle

```
Client                  API                     Stripe
  │                      │                        │
  ├─POST checkout/pro───►│                        │
  │                      ├─Create pending Payment │
  │                      ├─CreateCheckoutSession─►│
  │                      │◄───────────────────────┤ SessionUrl
  │◄─CheckoutSessionDto──│                        │
  │                      │                        │
  ├─redirect to Stripe──────────────────────────►│
  │◄─user pays─────────────────────────────────── │
  │◄─redirect to SuccessUrl──────────────────────│
  │                      │                        │
  │                      │◄─POST webhook──────────┤ checkout.session.completed
  │                      ├─Update Payment: completed
  │                      ├─Create Subscription OR LessonBundlePurchase
  │                      ├─Update User.plan_id (Pro only)
  │                      ├─200 OK─────────────────►│
```

### 2.2 Payment record strategy

A `Payment` row with `stato = "pending"` is created BEFORE the Stripe
session is created. The Stripe Session ID is stored in `riferimento_esterno`.
This ensures:
- Every checkout attempt is recorded, including abandoned ones
- The webhook can locate the payment record by `riferimento_esterno`
- Duplicate webhook deliveries are detected (idempotency)

When the webhook fires `checkout.session.completed`:
1. Find the `Payment` row by `riferimento_esterno = session.Id`.
2. If not found: log and return 200 (Stripe event for an unknown session —
   ignore safely).
3. If `payment.Stato == "completed"`: already processed — return 200
   immediately (idempotency guard).
4. Update `payment.Stato = "completed"`.
5. Execute post-payment logic based on `payment.Tipo`.

### 2.3 Pro subscription model (test mode simplification)

This application does NOT use Stripe's native recurring subscription billing.
Instead:
- Pro is purchased as a one-time Checkout session with `mode = "payment"`.
- Our DB manages the subscription lifecycle via the `subscriptions` table.
- `RinnovoAutomatico = true` by default — a background job (out of scope)
  would re-create a checkout when `DataFine` approaches.
- `POST /api/subscriptions/cancel` sets `RinnovoAutomatico = false`; it does
  NOT cancel anything in Stripe (nothing to cancel in payment mode).

Pro subscription duration: 30 days from purchase date.
`DataInizio = DateOnly.FromDateTime(DateTime.UtcNow)`
`DataFine   = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30))`

### 2.4 Metadata embedded in Stripe sessions

The following keys are embedded in `session.Metadata` when creating
a Checkout session. The webhook reads them back:

| Key | Value | Present for |
|---|---|---|
| `userId` | `user.Id.ToString()` | Both |
| `tipo` | `"abbonamento_pro"` or `"bundle_lezioni"` | Both |
| `bundleId` | `bundle.Id.ToString()` | Bundle only |
| `paymentId` | `payment.Id.ToString()` (our internal ID) | Both |

### 2.5 User plan upgrade

After a successful Pro checkout webhook:
1. Set `user.plan_id = 2` (Pro, seeded in Phase 0).
2. Persist via `IUserRepository.UpdateAsync`.

The user's JWT still carries `plan = "Standard"` until the next token
refresh. This is an accepted tradeoff (15-min window). The webhook does
NOT invalidate existing sessions — the user will receive the updated
`plan` claim automatically on the next `/api/auth/refresh` call.

### 2.6 Concurrent Pro subscription guard

A user should not be able to purchase a second Pro plan while one is
still active (`is_active = true` AND `data_fine >= today`). The checkout
handler checks for an active subscription before creating a new session.
Return `ACTIVE_SUBSCRIPTION_EXISTS` if one is found.

### 2.7 Bundle checkout: no guard

A user can purchase the same bundle multiple times. Each purchase creates
a separate `LessonBundlePurchase` row. No duplicate check is needed.

### 2.8 Webhook security

The `POST /api/webhooks/stripe` endpoint:
- Is marked `[AllowAnonymous]` — bypasses JWT and the default policy.
- Validates the `Stripe-Signature` header using
  `Stripe.EventUtility.ConstructEvent(rawBody, signature, webhookSecret)`.
- Reads the raw request body as a `string` before any model binding.
- If the signature is invalid, returns `400 Bad Request` immediately.
- Must NOT be registered with `[ApiController]` attribute (which auto-
  validates and may consume the body). Use a plain `ControllerBase`.
- Returns `200 OK` for all successfully processed events and for unhandled
  event types. Returns `400` only for signature failures.
- Is idempotent: re-delivering the same event must not create duplicate rows.

### 2.9 Webhook raw body buffering

ASP.NET Core's request body is a forward-only stream by default. To read
it as a raw string for Stripe signature verification, add the following
in `Program.cs` BEFORE `app.UseAuthentication()`:

```csharp
app.Use(async (context, next) =>
{
    context.Request.EnableBuffering();
    await next();
});
```

This enables re-reading the body stream after ASP.NET has consumed it.

---

## SECTION 3 — STRIPE OPTIONS & INITIALIZATION

### 3.1 `StripeOptions`

File: `MusicApp.Web/Options/StripeOptions.cs`

```csharp
public class StripeOptions
{
    public const string SectionName = "Stripe";
    public string SecretKey     { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
}
```

### 3.2 Stripe SDK initialization

In `Program.cs`, initialize the Stripe client before `app.Build()`:

```csharp
var stripeOptions = builder.Configuration
    .GetSection(StripeOptions.SectionName)
    .Get<StripeOptions>()!;

StripeConfiguration.ApiKey = stripeOptions.SecretKey;

builder.Services.Configure<StripeOptions>(
    builder.Configuration.GetSection(StripeOptions.SectionName));
```

---

## SECTION 4 — APPLICATION LAYER: INTERFACES

Create in `MusicApp.Application/Interfaces/`.

### 4.1 `IPaymentRepository`

```csharp
Task<Payment> CreateAsync(Payment payment);
Task<Payment> UpdateAsync(Payment payment);
Task<Payment?> GetByReferimentoEsternoAsync(string riferimentoEsterno);
Task<IReadOnlyList<Payment>> GetByUserAsync(int userId);
```

### 4.2 `ISubscriptionRepository`

```csharp
// Returns the most recent active subscription for the user:
// is_active = true AND data_fine >= DateOnly.FromDateTime(DateTime.UtcNow)
Task<Subscription?> GetActiveByUserAsync(int userId);
Task<Subscription> CreateAsync(Subscription subscription);
Task<Subscription> UpdateAsync(Subscription subscription);
```

### 4.3 `IStripeService`

Abstracts all Stripe SDK calls so that the Application layer has zero
dependency on the Stripe NuGet package. Lives in Application; implemented
in Infrastructure.

```csharp
public interface IStripeService
{
    // Creates a Stripe Checkout Session and returns the session URL and ID.
    Task<(string SessionUrl, string SessionId)> CreateCheckoutSessionAsync(
        string productName,
        decimal amount,
        string currency,
        string successUrl,
        string cancelUrl,
        Dictionary<string, string> metadata);

    // Validates the Stripe-Signature header and parses the event.
    // Throws StripeException if signature is invalid.
    Stripe.Event ConstructWebhookEvent(string payload, string signature);
}
```

---

## SECTION 5 — APPLICATION LAYER: DTOs

Add to `MusicApp.Application/DTOs/`. Do not modify existing files.

### 5.1 `CheckoutRequest`

```csharp
public record CheckoutRequest(
    string SuccessUrl,
    string CancelUrl
);
```

### 5.2 `CheckoutSessionDto`

```csharp
public record CheckoutSessionDto(
    string SessionUrl  // The Stripe-hosted checkout page URL
);
```

### 5.3 `SubscriptionDto`

```csharp
public record SubscriptionDto(
    int      Id,
    int      PlanId,
    string   NomePiano,          // "Pro"
    DateOnly DataInizio,
    DateOnly DataFine,
    bool     IsActive,
    bool     RinnovoAutomatico
);
```

### 5.4 `PaymentDto`

```csharp
public record PaymentDto(
    int      Id,
    decimal  Importo,
    string   Valuta,
    string   Stato,              // "pending" / "completed" / "failed" / "refunded"
    string   Tipo,               // "abbonamento_pro" / "bundle_lezioni"
    string?  RiferimentoEsterno, // Stripe Session ID
    DateTime CreatedAt
);
```

---

## SECTION 6 — APPLICATION LAYER: VALIDATORS

Add to `MusicApp.Application/Validators/`.

### 6.1 `CheckoutRequestValidator`

| Field | Rules |
|---|---|
| `SuccessUrl` | `NotEmpty`, must be a valid absolute URL (use `.Must(Uri.IsWellFormedUriString)` with `UriKind.Absolute`) |
| `CancelUrl` | `NotEmpty`, same URL validation |

---

## SECTION 7 — APPLICATION LAYER: USE-CASE HANDLERS

All handlers live in `MusicApp.Application/UseCases/Payments/`.

### 7.1 `CreateProCheckoutHandler`

Dependencies: `ISubscriptionRepository`, `IPaymentRepository`,
`ILessonBundleRepository` (NOT needed — only for Pro plan), `IStripeService`,
`IOptions<StripeOptions>` is NOT injected here (price comes from seeded plan)

Wait — the Pro plan price comes from `plans.prezzo_mensile` in the DB.
Inject `IUserRepository` to load the user and their plan, or read the plan
price via a dedicated `IPlanRepository`. For simplicity, define the price as
a constant or read it from configuration. Since it is seeded in the DB (9.99),
inject `AppDbContext` is too heavy. Instead, add to `appsettings.json`:

```json
"Plans": {
  "ProMonthlyPriceEur": 9.99
}
```

And create `PlansOptions`:

```csharp
// MusicApp.Web/Options/PlansOptions.cs
public class PlansOptions
{
    public const string SectionName = "Plans";
    public decimal ProMonthlyPriceEur { get; set; } = 9.99m;
}
```

Register in `Program.cs`:
```csharp
builder.Services.Configure<PlansOptions>(
    builder.Configuration.GetSection(PlansOptions.SectionName));
```

**Handler dependencies:** `ISubscriptionRepository`, `IPaymentRepository`,
`IStripeService`, `IOptions<PlansOptions>`

**Accepts:** `int userId`, `CheckoutRequest request`

**Logic:**

Step 1 — Guard against duplicate active subscription:
```csharp
var active = await subscriptionRepo.GetActiveByUserAsync(userId);
if (active != null)
    return Result.Fail(ErrorCodes.ActiveSubscriptionExists,
        "An active Pro subscription already exists.");
```

Step 2 — Create a pending Payment record:
```csharp
var payment = await paymentRepo.CreateAsync(new Payment
{
    UserId             = userId,
    Importo            = options.Value.ProMonthlyPriceEur,
    Valuta             = "EUR",
    Stato              = "pending",
    Tipo               = "abbonamento_pro",
    MetodoPagamento    = "card",
    CreatedAt          = DateTime.UtcNow,
    UpdatedAt          = DateTime.UtcNow
    // RiferimentoEsterno is null until the Stripe session is created
});
```

Step 3 — Create Stripe Checkout Session:
```csharp
var metadata = new Dictionary<string, string>
{
    { "userId",    userId.ToString() },
    { "tipo",      "abbonamento_pro" },
    { "paymentId", payment.Id.ToString() }
};

var (sessionUrl, sessionId) = await stripeService.CreateCheckoutSessionAsync(
    productName : "Piano Pro — 1 mese",
    amount      : options.Value.ProMonthlyPriceEur,
    currency    : "eur",
    successUrl  : request.SuccessUrl,
    cancelUrl   : request.CancelUrl,
    metadata    : metadata);
```

Step 4 — Update payment with Stripe session ID:
```csharp
payment.RiferimentoEsterno = sessionId;
await paymentRepo.UpdateAsync(payment);
```

Step 5 — Return:
```csharp
return Result.Ok(new CheckoutSessionDto(sessionUrl));
```

### 7.2 `CreateBundleCheckoutHandler`

Dependencies: `ILessonBundleRepository`, `IPaymentRepository`,
`IStripeService`

Accepts: `int userId`, `int bundleId`, `CheckoutRequest request`

Logic:

Step 1 — Load and validate bundle:
```csharp
var bundle = await bundleRepo.GetByIdAsync(bundleId);
if (bundle == null)
    return Result.Fail(ErrorCodes.BundleNotFoundForCheckout, "...");
if (!bundle.IsActive)
    return Result.Fail(ErrorCodes.BundleInactive, "...");
```

Step 2 — Compute effective price:
```csharp
decimal effectivePrice = bundle.Prezzo
    * (1 - bundle.ScontoPercentuale / 100m);
```

Step 3 — Create pending Payment:
```csharp
var payment = await paymentRepo.CreateAsync(new Payment
{
    UserId          = userId,
    Importo         = effectivePrice,
    Valuta          = "EUR",
    Stato           = "pending",
    Tipo            = "bundle_lezioni",
    MetodoPagamento = "card",
    CreatedAt       = DateTime.UtcNow,
    UpdatedAt       = DateTime.UtcNow
});
```

Step 4 — Create Stripe Checkout Session:
```csharp
var metadata = new Dictionary<string, string>
{
    { "userId",    userId.ToString() },
    { "tipo",      "bundle_lezioni" },
    { "bundleId",  bundleId.ToString() },
    { "paymentId", payment.Id.ToString() }
};

var (sessionUrl, sessionId) = await stripeService.CreateCheckoutSessionAsync(
    productName : bundle.Nome,
    amount      : effectivePrice,
    currency    : "eur",
    successUrl  : request.SuccessUrl,
    cancelUrl   : request.CancelUrl,
    metadata    : metadata);
```

Step 5 — Update payment and return:
```csharp
payment.RiferimentoEsterno = sessionId;
await paymentRepo.UpdateAsync(payment);
return Result.Ok(new CheckoutSessionDto(sessionUrl));
```

### 7.3 `HandleStripeWebhookHandler`

This is the most complex handler in this phase. It is called by the webhook
controller after signature validation has already succeeded.

Dependencies: `IPaymentRepository`, `ISubscriptionRepository`,
`ILessonBundleRepository`, `ILessonBundlePurchaseRepository`,
`IUserRepository`

Accepts: `Stripe.Event stripeEvent`

Returns: `Result<bool>`

Logic:

```csharp
public async Task<Result<bool>> HandleAsync(Stripe.Event stripeEvent)
{
    // Only handle checkout.session.completed in this phase.
    // All other event types: return Ok(true) silently (no error).
    if (stripeEvent.Type != "checkout.session.completed")
        return Result.Ok(true);

    var session = stripeEvent.Data.Object as Stripe.Checkout.Session;
    if (session == null)
        return Result.Ok(true);

    return await HandleCheckoutCompletedAsync(session);
}
```

#### `HandleCheckoutCompletedAsync` internal method:

**Step 1 — Locate the Payment record:**
```csharp
var payment = await paymentRepo
    .GetByReferimentoEsternoAsync(session.Id);
if (payment == null)
    // Unknown session — Stripe sent an event for a checkout we did not
    // initiate (possible in test mode). Log and return safely.
    return Result.Ok(true);
```

**Step 2 — Idempotency guard:**
```csharp
if (payment.Stato == "completed")
    return Result.Ok(true);  // Already processed — do nothing
```

**Step 3 — Mark payment as completed:**
```csharp
payment.Stato     = "completed";
payment.UpdatedAt = DateTime.UtcNow;
await paymentRepo.UpdateAsync(payment);
```

**Step 4 — Extract metadata:**
```csharp
session.Metadata.TryGetValue("userId",    out var userIdStr);
session.Metadata.TryGetValue("tipo",      out var tipo);
session.Metadata.TryGetValue("bundleId",  out var bundleIdStr);

if (!int.TryParse(userIdStr, out var userId))
    return Result.Ok(true);  // Malformed metadata — ignore
```

**Step 5a — Pro subscription post-processing:**
```csharp
if (tipo == "abbonamento_pro")
{
    var today  = DateOnly.FromDateTime(DateTime.UtcNow);
    var datFine = today.AddDays(30);

    // Create Subscription record
    await subscriptionRepo.CreateAsync(new Subscription
    {
        UserId             = userId,
        PlanId             = 2,  // Pro (seeded)
        PaymentId          = payment.Id,
        DataInizio         = today,
        DataFine           = datFine,
        IsActive           = true,
        RinnovoAutomatico  = true
    });

    // Upgrade user plan
    var user = await userRepo.GetByIdAsync(userId);
    if (user != null)
    {
        user.PlanId = 2;  // Pro
        await userRepo.UpdateAsync(user);
    }
}
```

**Step 5b — Bundle purchase post-processing:**
```csharp
else if (tipo == "bundle_lezioni"
    && int.TryParse(bundleIdStr, out var bundleId))
{
    var bundle = await bundleRepo.GetByIdAsync(bundleId);
    if (bundle == null)
        return Result.Ok(true);  // Bundle deleted between checkout and webhook

    DateTime? expiresAt = bundle.ExpiresAfterDays.HasValue
        ? DateTime.UtcNow.AddDays(bundle.ExpiresAfterDays.Value)
        : null;

    await bundlePurchaseRepo.CreateAsync(
        new LessonBundlePurchase
        {
            UserId         = userId,
            BundleId       = bundleId,
            LezioniTotali  = bundle.NumeroLezioni,
            LezioniUsate   = 0,
            PaymentId      = payment.Id,
            CreatedAt      = DateTime.UtcNow,
            ExpiresAt      = expiresAt
        });
}
```

**Step 6 — Return:**
```csharp
return Result.Ok(true);
```

Note: `ILessonBundlePurchaseRepository.CreateAsync` must be added to the
interface (it was not included in Phase 4 because Phase 4 only read purchases
— they were created by Stripe in Phase 5). Add the following to
`ILessonBundlePurchaseRepository` (append, do not replace):

```csharp
Task<LessonBundlePurchase> CreateAsync(LessonBundlePurchase purchase);
```

And implement it in `LessonBundlePurchaseRepository`.

### 7.4 `GetMySubscriptionHandler`

Dependencies: `ISubscriptionRepository`

Accepts: `int userId`

Logic:
1. Call `GetActiveByUserAsync(userId)`.
2. If null → `Result.Fail(ErrorCodes.NoActiveSubscription, "...")`.
3. Map to `SubscriptionDto`. Return `Result.Ok(dto)`.

### 7.5 `GetMyPaymentsHandler`

Dependencies: `IPaymentRepository`

Accepts: `int userId`

Logic:
1. Call `GetByUserAsync(userId)` — all payments, ordered descending by `CreatedAt`.
2. Map to `PaymentDto[]`. Return `Result.Ok(dtos)`.

### 7.6 `CancelSubscriptionHandler`

Dependencies: `ISubscriptionRepository`

Accepts: `int userId`

Logic:
1. Call `GetActiveByUserAsync(userId)`.
   If null → `Result.Fail(ErrorCodes.NoActiveSubscription, "...")`.
2. Set `subscription.RinnovoAutomatico = false`.
3. Persist via `UpdateAsync`. Return `Result.Ok(true)`.

Note: this does NOT cancel anything in Stripe (we use payment mode, not
subscription mode). It only flags the renewal. The subscription remains
valid until `DataFine`.

---

## SECTION 8 — INFRASTRUCTURE LAYER

### 8.1 `PaymentRepository`

File: `MusicApp.Infrastructure/Repositories/PaymentRepository.cs`

```csharp
GetByReferimentoEsternoAsync:
context.Payments
    .FirstOrDefaultAsync(p => p.RiferimentoEsterno == riferimentoEsterno)

GetByUserAsync:
context.Payments
    .Where(p => p.UserId == userId)
    .OrderByDescending(p => p.CreatedAt)
    .AsNoTracking()
    .ToListAsync()
```

### 8.2 `SubscriptionRepository`

File: `MusicApp.Infrastructure/Repositories/SubscriptionRepository.cs`

```csharp
GetActiveByUserAsync:
var today = DateOnly.FromDateTime(DateTime.UtcNow);
context.Subscriptions
    .Include(s => s.Plan)
    .Where(s => s.UserId == userId
             && s.IsActive
             && s.DataFine >= today)
    .OrderByDescending(s => s.DataInizio)
    .FirstOrDefaultAsync()
```

### 8.3 `StripeService`

File: `MusicApp.Infrastructure/Services/StripeService.cs`

Implements `IStripeService`. Injects `IOptions<StripeOptions>`.

```csharp
public async Task<(string SessionUrl, string SessionId)>
    CreateCheckoutSessionAsync(
        string productName,
        decimal amount,
        string currency,
        string successUrl,
        string cancelUrl,
        Dictionary<string, string> metadata)
{
    var options = new SessionCreateOptions
    {
        Mode     = "payment",
        LineItems = new List<SessionLineItemOptions>
        {
            new SessionLineItemOptions
            {
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency   = currency,
                    // Stripe expects amounts in smallest currency unit (cents)
                    UnitAmount = (long)Math.Round(amount * 100),
                    ProductData = new SessionLineItemPriceDataProductDataOptions
                    {
                        Name = productName
                    }
                },
                Quantity = 1
            }
        },
        SuccessUrl = successUrl,
        CancelUrl  = cancelUrl,
        Metadata   = metadata
    };

    var service = new SessionService();
    var session = await service.CreateAsync(options);
    return (session.Url, session.Id);
}

public Stripe.Event ConstructWebhookEvent(string payload, string signature)
{
    // Throws StripeException if signature is invalid
    return EventUtility.ConstructEvent(
        payload,
        signature,
        _stripeOptions.Value.WebhookSecret);
}
```

---

## SECTION 9 — WEB LAYER: CONTROLLERS

### 9.1 `PaymentsController`

File: `MusicApp.Web/Controllers/PaymentsController.cs`
Route prefix: `/api/payments`

All endpoints require `[Authorize]` (default policy).

---

#### `POST /api/payments/checkout/pro` — `[Authorize]`

1. Validate `CheckoutRequest` (FluentValidation auto-runs).
2. Extract `userId`.
3. Call `CreateProCheckoutHandler(userId, request)`.
4. On failure:
   - `ACTIVE_SUBSCRIPTION_EXISTS` → 409 Conflict
5. Return `200 OK` with `CheckoutSessionDto`.

---

#### `POST /api/payments/checkout/bundle/{id:int}` — `[Authorize]`

1. Validate `CheckoutRequest`.
2. Extract `userId`.
3. Call `CreateBundleCheckoutHandler(userId, id, request)`.
4. On failure:
   - `BUNDLE_NOT_FOUND_FOR_CHECKOUT` → 404
   - `BUNDLE_INACTIVE` → 422
5. Return `200 OK` with `CheckoutSessionDto`.

---

### 9.2 `WebhooksController`

File: `MusicApp.Web/Controllers/WebhooksController.cs`

IMPORTANT: This controller must NOT have a class-level `[Authorize]`
attribute. The single endpoint is `[AllowAnonymous]`. Do not inherit
from any base class that adds authorization.

```csharp
[ApiController]
[Route("api/webhooks")]
public class WebhooksController : ControllerBase
{
    private readonly HandleStripeWebhookHandler _handler;
    private readonly IOptions<StripeOptions>    _stripeOptions;
    private readonly ILogger<WebhooksController> _logger;

    public WebhooksController(
        HandleStripeWebhookHandler handler,
        IOptions<StripeOptions> stripeOptions,
        ILogger<WebhooksController> logger)
    {
        _handler       = handler;
        _stripeOptions = stripeOptions;
        _logger        = logger;
    }
    ...
}
```

---

#### `POST /api/webhooks/stripe` — `[AllowAnonymous]`

```csharp
[HttpPost("stripe")]
[AllowAnonymous]
public async Task<IActionResult> StripeWebhook()
{
    // Step 1 — Read raw body
    string payload;
    using (var reader = new StreamReader(HttpContext.Request.Body,
                                          Encoding.UTF8,
                                          leaveOpen: true))
    {
        payload = await reader.ReadToEndAsync();
    }

    // Step 2 — Read Stripe-Signature header
    var signature = Request.Headers["Stripe-Signature"].ToString();
    if (string.IsNullOrEmpty(signature))
        return BadRequest(new ApiError(
            ErrorCodes.WebhookSignatureInvalid, "Missing Stripe-Signature header."));

    // Step 3 — Validate HMAC signature
    Stripe.Event stripeEvent;
    try
    {
        stripeEvent = EventUtility.ConstructEvent(
            payload,
            signature,
            _stripeOptions.Value.WebhookSecret);
    }
    catch (StripeException ex)
    {
        _logger.LogWarning("Stripe webhook signature validation failed: {Message}", ex.Message);
        return BadRequest(new ApiError(
            ErrorCodes.WebhookSignatureInvalid, "Invalid Stripe-Signature."));
    }

    // Step 4 — Delegate to handler
    var result = await _handler.HandleAsync(stripeEvent);

    // Always return 200 if signature was valid — even for unhandled events
    return Ok();
}
```

IMPORTANT: Do NOT call `_stripeService.ConstructWebhookEvent` in the
controller (that would require injecting `IStripeService`). Instead,
call `EventUtility.ConstructEvent` directly here, since this is a Web-layer
concern (reading headers, raw body). The handler receives the already-parsed
`Stripe.Event` object and has no Stripe SDK dependency.

This means `WebhooksController` has a direct dependency on `Stripe.net`
(which is fine — it's in the Web project which can reference Infrastructure).
Add `using Stripe;` to the file.

---

### 9.3 `SubscriptionsController`

File: `MusicApp.Web/Controllers/SubscriptionsController.cs`
Route prefix: `/api/subscriptions`

---

#### `POST /api/subscriptions/cancel` — `[Authorize]`

1. Extract `userId`.
2. Call `CancelSubscriptionHandler(userId)`.
3. On failure: `NO_ACTIVE_SUBSCRIPTION` → 404.
4. Return `204 No Content`.

---

### 9.4 Additions to `UsersController` (Phase 1 file — append only)

Do not modify existing actions. Add two new actions:

---

#### `GET /api/users/me/subscription` — `[Authorize]`

1. Extract `userId`.
2. Call `GetMySubscriptionHandler(userId)`.
3. On failure: `NO_ACTIVE_SUBSCRIPTION` → 404.
4. Return `200 OK` with `SubscriptionDto`.

---

#### `GET /api/users/me/payments` — `[Authorize]`

1. Extract `userId`.
2. Call `GetMyPaymentsHandler(userId)`.
3. Return `200 OK` with `PaymentDto[]`.

---

## SECTION 10 — PROGRAM.CS UPDATES

Add the following in order. Do not touch existing registrations.

```csharp
// 1. StripeOptions and PlansOptions binding (before app.Build())
builder.Services.Configure<StripeOptions>(
    builder.Configuration.GetSection(StripeOptions.SectionName));
builder.Services.Configure<PlansOptions>(
    builder.Configuration.GetSection(PlansOptions.SectionName));

// 2. Stripe SDK initialization
var stripeOpts = builder.Configuration
    .GetSection(StripeOptions.SectionName)
    .Get<StripeOptions>()!;
StripeConfiguration.ApiKey = stripeOpts.SecretKey;
```

Add to `AddInfrastructure`:
```csharp
services.AddScoped<IPaymentRepository, PaymentRepository>();
services.AddScoped<ISubscriptionRepository, SubscriptionRepository>();
services.AddScoped<IStripeService, StripeService>();
```

Add to `AddApplication`:
```csharp
services.AddScoped<CreateProCheckoutHandler>();
services.AddScoped<CreateBundleCheckoutHandler>();
services.AddScoped<HandleStripeWebhookHandler>();
services.AddScoped<GetMySubscriptionHandler>();
services.AddScoped<GetMyPaymentsHandler>();
services.AddScoped<CancelSubscriptionHandler>();
```

Add in `Program.cs` BEFORE `app.UseAuthentication()`:
```csharp
// Enable request body buffering for Stripe webhook raw body reading
app.Use(async (context, next) =>
{
    context.Request.EnableBuffering();
    await next();
});
```

---

## SECTION 11 — DEVELOPMENT SETUP: STRIPE CLI

For local development, the Stripe webhook requires a forwarding tunnel.
Add the following to the project README or a `dev-setup.md` file:

```bash
# Install Stripe CLI (https://stripe.com/docs/stripe-cli)
# Login to Stripe test account
stripe login

# Forward webhook events to local server
stripe listen --forward-to https://localhost:5001/api/webhooks/stripe

# The CLI prints the webhook signing secret — copy it to appsettings.Development.json:
# "Stripe": { "WebhookSecret": "whsec_..." }

# Trigger a test checkout.session.completed event manually:
stripe trigger checkout.session.completed
```

Also add to `appsettings.Development.json` (not committed):
```json
{
  "Stripe": {
    "SecretKey": "sk_test_...",
    "WebhookSecret": "whsec_..."
  },
  "Plans": {
    "ProMonthlyPriceEur": 9.99
  }
}
```

---

## SECTION 12 — VALIDATION CHECKLIST

Before declaring Phase 5 complete, verify every item:

- [ ] `dotnet build` passes with 0 errors across all 4 projects
- [ ] `POST /api/payments/checkout/pro` returns 200 with a valid Stripe
      Checkout URL (begins with `https://checkout.stripe.com/`)
- [ ] `POST /api/payments/checkout/pro` creates a `Payment` row in DB
      with `stato = "pending"` and `riferimento_esterno = stripeSessionId`
- [ ] `POST /api/payments/checkout/pro` when active subscription exists
      returns 409
- [ ] `POST /api/payments/checkout/bundle/{id}` with non-existent bundle
      returns 404
- [ ] `POST /api/payments/checkout/bundle/{id}` with inactive bundle
      returns 422
- [ ] `POST /api/payments/checkout/bundle/{id}` creates a pending Payment
      row with `tipo = "bundle_lezioni"`
- [ ] `POST /api/webhooks/stripe` with missing `Stripe-Signature` header
      returns 400
- [ ] `POST /api/webhooks/stripe` with wrong signature returns 400
- [ ] `POST /api/webhooks/stripe` with valid `checkout.session.completed`
      event updates Payment.stato to "completed" in DB
- [ ] After Pro webhook: `Subscription` row created, `user.plan_id = 2`
- [ ] After bundle webhook: `LessonBundlePurchase` row created with correct
      `lezioni_totali` and `expires_at`
- [ ] Webhook called twice with same event: second call returns 200 but
      does NOT create duplicate Subscription or BundlePurchase rows
- [ ] Webhook with unhandled event type (e.g. `payment_intent.created`)
      returns 200 with no DB changes
- [ ] `GET /api/users/me/subscription` after Pro purchase returns SubscriptionDto
- [ ] `GET /api/users/me/subscription` with no active subscription returns 404
- [ ] `GET /api/users/me/payments` returns all payment rows for the user,
      newest first
- [ ] `POST /api/subscriptions/cancel` sets RinnovoAutomatico = false
- [ ] `POST /api/subscriptions/cancel` with no active subscription returns 404
- [ ] `POST /api/webhooks/stripe` is reachable WITHOUT a JWT (AllowAnonymous)
- [ ] `GET /api/users/me/subscription` WITHOUT JWT returns 401
- [ ] Bundle with `expires_after_days = null` creates a BundlePurchase
      with `expires_at = null`
- [ ] Bundle with `expires_after_days = 30` creates BundlePurchase with
      `expires_at` approximately 30 days from now
- [ ] `EnableBuffering` middleware is added BEFORE `UseAuthentication`
      in Program.cs pipeline

---

## SECTION 13 — OUT OF SCOPE FOR THIS PHASE

Do NOT implement any of the following:

- Stripe recurring subscription billing (`mode = "subscription"`) — we use
  `mode = "payment"` intentionally to keep test-mode complexity minimal
- Subscription expiry background job — when `data_fine` passes, `is_active`
  is NOT automatically set to false; this is a Phase 9 optimization
- Stripe refunds — `payments.stato = "refunded"` is a valid DB value but
  no refund endpoint or webhook handler is implemented here
- `IsPro` policy registration — no endpoint in this phase requires it;
  Pro visibility filtering for teachers (Phase 4) uses direct claim
  inspection in the handler, not a formal policy
- Notification dispatch for successful payments — notification generation
  (`bundle_in_scadenza`, `abbonamento_in_scadenza`) is Phase 7
- Admin revenue stats (`GET /api/admin/stats/revenue`) — Phase 8
- Admin bundle management — Phase 8
- Webhook handling for `payment_intent.payment_failed` — simplification;
  failed sessions result in the pending Payment row remaining as-is