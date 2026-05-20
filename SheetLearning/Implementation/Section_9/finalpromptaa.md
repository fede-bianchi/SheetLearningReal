# SYSTEM PROMPT — Phase 9: Optimization, FSRS Analytics & Background Jobs
# Music Learning App

You are a senior .NET backend engineer completing the final optimization
phase of a solution built across Phases 0–8. All previous phases are complete.

This phase consolidates deferred items, fixes known performance gaps, and
adds infrastructure concerns that were intentionally postponed. Items are
explicitly sourced from prior phase "out of scope" sections.

Your scope in this phase:
- FSRS analytics endpoint (deferred from Phase 2)
- `PostSummaryDto.CommentCount` fix (deferred from Phase 3)
- Stripe `payment_intent.payment_failed` webhook handling (deferred from Phase 5)
- Background jobs: subscription expiry + bundle/subscription expiry notifications
  (deferred from Phases 5 and 7)
- Response caching for static/expensive endpoints
- Rate limiting on authentication endpoints
- Health check endpoint
- Global exception handler middleware
- N+1 query fixes in `GetMyChatsHandler` and `AdminStatsRepository`
- Additional DB migration with performance indexes
- Level threshold review endpoint (deferred from Phase 2)
- Optional: Redis backplane for SignalR

---

## SECTION 1 — PREREQUISITES & CONSTRAINTS

**Phases 0–8 are complete.** Do not modify any existing entity, migration,
or Phase 0 configuration. All new DB changes are introduced via a new EF
Core migration named `Phase9Optimizations`.

**New NuGet packages:**
```
Microsoft.AspNetCore.RateLimiting   (included in ASP.NET Core 8 shared framework)
Microsoft.Extensions.Caching.Memory (included in ASP.NET Core shared framework)
Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore
```

Optional Redis packages (add only if Redis backplane is implemented):
```
Microsoft.AspNetCore.SignalR.StackExchangeRedis
StackExchange.Redis
```

**Deferred items resolved in this phase:**

| Item | Origin | Section |
|---|---|---|
| ts-fsrs analytics endpoint | Phase 2 out of scope | 2 |
| `PostSummaryDto.CommentCount = 0` | Phase 3 out of scope | 3 |
| `payment_intent.payment_failed` webhook | Phase 5 out of scope | 4 |
| Background job for subscription expiry | Phase 5 out of scope | 5 |
| Background job for `bundle_in_scadenza` | Phase 7 TODO comment | 5 |
| Background job for `abbonamento_in_scadenza` | Phase 7 TODO comment | 5 |
| `GetMyChatsHandler` N+1 unread count | Phase 6 design note | 6 |
| `AdminStatsRepository` 7 sequential COUNT queries | Phase 8 implementation | 6 |
| Rate limiting on auth endpoints | Phase 1 out of scope | 7 |
| Health check endpoint | not previously mentioned | 8 |
| Global exception handler | not previously mentioned | 9 |
| Response caching (exercise types, levels, bundles, stats) | not previously mentioned | 10 |
| Additional DB performance indexes | Phase 0 noted as recommended | 11 |
| Level threshold review endpoint | Phase 2 pedagogical planning | 12 |
| Redis SignalR backplane | Phase 6 out of scope | 13 |

---

## SECTION 2 — FSRS ANALYTICS ENDPOINT

### 2.1 Context

The `attempt_errors` table was designed specifically to power ts-fsrs
(Forgetting Curve Spaced Repetition System) on the client side. The
browser runs ts-fsrs in TypeScript; the server's role is to provide
raw error-frequency data per element so ts-fsrs can compute the next
optimal review date for each weak element.

An "element" is a specific note, chord, or rhythm figure that the user
has made an error on (e.g., `"Fa#"`, `"Gmin"`, `"croma"`). Its identity
is encoded in `attempt_errors.risposta_corretta` (the answer the user
should have given).

### 2.2 New interface method

Append to `IAttemptRepository`:

```csharp
// Returns per-element error analytics for a user + exercise type.
Task<IReadOnlyList<FsrsElementStatDto>> GetFsrsAnalyticsAsync(
    int userId, int exerciseTypeId);
```

### 2.3 `FsrsElementStatDto`

File: `MusicApp.Application/DTOs/FsrsElementStatDto.cs`

```csharp
public record FsrsElementStatDto(
    string   ElementType,       // "nota" | "accordo" | "ritmo"
    string   Element,           // the correct answer (risposta_corretta)
    int      TotalErrors,       // total rows in attempt_errors for this element
    int      RecentErrors,      // errors in last 30 days
    decimal  ErrorRate,         // TotalErrors / TotalAttempts (see below)
    DateTime FirstErrorAt,      // earliest attempt.created_at where this error appears
    DateTime LastErrorAt        // most recent attempt.created_at where this error appears
);
```

`TotalAttempts` (used for `ErrorRate` only, not returned directly) is the
count of `attempts` rows for `(userId, exerciseTypeId)` — all attempts,
not just those with this error. This gives the denominator for rate.

`ErrorRate = TotalErrors / TotalAttempts` — clamped to [0.0, 1.0].
Round to 4 decimal places.

### 2.4 `GetFsrsAnalyticsHandler`

File: `MusicApp.Application/UseCases/Exercises/GetFsrsAnalyticsHandler.cs`

Dependencies: `IAttemptRepository`, `IExerciseTypeRepository`

Accepts: `int userId`, `int exerciseTypeId`

Logic:
1. Verify exercise type exists. If null → `EXERCISE_TYPE_NOT_FOUND`.
2. Call `GetFsrsAnalyticsAsync(userId, exerciseTypeId)`.
3. Return `Result.Ok(dtos)`.

### 2.5 `AttemptRepository` implementation

Add to `AttemptRepository`:

```csharp
public async Task<IReadOnlyList<FsrsElementStatDto>>
    GetFsrsAnalyticsAsync(int userId, int exerciseTypeId)
{
    var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);

    // Total attempts for this user + exercise type (denominator)
    var totalAttempts = await context.Attempts
        .CountAsync(a => a.UserId == userId
                      && a.ExerciseTypeId == exerciseTypeId);

    if (totalAttempts == 0)
        return Array.Empty<FsrsElementStatDto>();

    // Aggregate errors per element
    var stats = await context.AttemptErrors
        .Join(context.Attempts,
              ae => ae.AttemptId,
              a  => a.Id,
              (ae, a) => new { ae, a })
        .Where(x => x.a.UserId == userId
                 && x.a.ExerciseTypeId == exerciseTypeId)
        .GroupBy(x => new
        {
            x.ae.ElementType,
            x.ae.RispostaCorretta
        })
        .Select(g => new
        {
            ElementType   = g.Key.ElementType,
            Element       = g.Key.RispostaCorretta,
            TotalErrors   = g.Count(),
            RecentErrors  = g.Count(x => x.a.CreatedAt >= thirtyDaysAgo),
            FirstErrorAt  = g.Min(x => x.a.CreatedAt),
            LastErrorAt   = g.Max(x => x.a.CreatedAt)
        })
        .OrderByDescending(x => x.TotalErrors)
        .AsNoTracking()
        .ToListAsync();

    return stats.Select(s => new FsrsElementStatDto(
        ElementType  : s.ElementType,
        Element      : s.Element,
        TotalErrors  : s.TotalErrors,
        RecentErrors : s.RecentErrors,
        ErrorRate    : Math.Round(
                           Math.Min(1m, (decimal)s.TotalErrors / totalAttempts),
                           4),
        FirstErrorAt : s.FirstErrorAt,
        LastErrorAt  : s.LastErrorAt
    )).ToList();
}
```

### 2.6 Controller endpoint

Add to the existing `AttemptsController`:

#### `GET /api/users/me/fsrs-analytics` — `[Authorize]`

Query string: `?exerciseTypeId={id}` (required).

Add to `UsersController` rather than `AttemptsController` since it follows
the `/api/users/me/*` pattern established in Phases 1–2.

```csharp
[HttpGet("me/fsrs-analytics")]
[Authorize]
public async Task<IActionResult> GetFsrsAnalytics(
    [FromQuery] int exerciseTypeId)
{
    var userId = int.Parse(User.FindFirstValue("sub")!);
    var result = await _fsrsHandler.HandleAsync(userId, exerciseTypeId);
    if (!result.IsSuccess)
        return result.ErrorCode == ErrorCodes.ExerciseTypeNotFound
            ? NotFound(new ApiError(result.ErrorCode!, result.ErrorMessage!))
            : BadRequest(new ApiError(result.ErrorCode!, result.ErrorMessage!));
    return Ok(result.Value);
}
```

Register `GetFsrsAnalyticsHandler` in `AddApplication`:
```csharp
services.AddScoped<GetFsrsAnalyticsHandler>();
```

---

## SECTION 3 — COMMENT COUNT FIX IN POST LIST (Phase 3 deferred)

### 3.1 Context

`GetPostsHandler` (Phase 3) set `CommentCount = 0` in `PostSummaryDto`
with the note "Phase 9 if needed". Implement it now.

### 3.2 New interface method

Append to `ICommentRepository`:

```csharp
// Returns a dictionary of postId → non-deleted comment count.
// Efficient batch version: one query for all posts in a page.
Task<Dictionary<int, int>> GetCountBatchAsync(IEnumerable<int> postIds);
```

### 3.3 `CommentRepository` implementation

```csharp
public async Task<Dictionary<int, int>> GetCountBatchAsync(
    IEnumerable<int> postIds)
{
    var ids = postIds.ToList();
    var counts = await context.Comments
        .Where(c => ids.Contains(c.PostId) && !c.IsDeleted)
        .GroupBy(c => c.PostId)
        .Select(g => new { PostId = g.Key, Count = g.Count() })
        .ToListAsync();

    // Ensure all requested post IDs are present (default 0)
    return ids.ToDictionary(
        id => id,
        id => counts.FirstOrDefault(c => c.PostId == id)?.Count ?? 0);
}
```

### 3.4 `GetPostsHandler` update

In `GetPostsHandler`, after the vote batch-fetch, add:

```csharp
// Phase 9: fetch comment counts in batch
var commentCounts = await _commentRepo
    .GetCountBatchAsync(postIds);
```

Then in the DTO mapping, replace `CommentCount = 0` with:

```csharp
CommentCount = commentCounts.TryGetValue(post.Id, out var cc) ? cc : 0,
```

Also inject `ICommentRepository` into `GetPostsHandler` as a new
constructor parameter. Register it in `AddApplication` (already
registered as scoped from Phase 3 — no change needed).

---

## SECTION 4 — STRIPE PAYMENT FAILURE WEBHOOK (Phase 5 deferred)

### 4.1 Context

Phase 5 only handled `checkout.session.completed`. Failed payments left
a `Payment` row in `stato = "pending"` indefinitely.

### 4.2 New webhook event: `checkout.session.expired`

Stripe fires `checkout.session.expired` when the user abandons the
checkout (default expiry: 24 hours). Handle this by marking the pending
`Payment` as `"failed"`.

### 4.3 `HandleStripeWebhookHandler` update

In `HandleAsync`, extend the event type switch:

```csharp
public async Task<Result<bool>> HandleAsync(Stripe.Event stripeEvent)
{
    return stripeEvent.Type switch
    {
        "checkout.session.completed" => await HandleCheckoutCompletedAsync(
            stripeEvent.Data.Object as Stripe.Checkout.Session),
        "checkout.session.expired"   => await HandleCheckoutExpiredAsync(
            stripeEvent.Data.Object as Stripe.Checkout.Session),
        _                            => Result.Ok(true)  // unhandled — ignore
    };
}
```

### 4.4 `HandleCheckoutExpiredAsync` internal method

Add to `HandleStripeWebhookHandler`:

```csharp
private async Task<Result<bool>> HandleCheckoutExpiredAsync(
    Stripe.Checkout.Session? session)
{
    if (session == null) return Result.Ok(true);

    var payment = await paymentRepo
        .GetByReferimentoEsternoAsync(session.Id);

    if (payment == null)          return Result.Ok(true);
    if (payment.Stato != "pending") return Result.Ok(true);  // idempotency

    payment.Stato     = "failed";
    payment.UpdatedAt = DateTime.UtcNow;
    await paymentRepo.UpdateAsync(payment);

    return Result.Ok(true);
}
```

No notification is sent for payment failure — the user abandoned the
checkout voluntarily.

---

## SECTION 5 — BACKGROUND JOBS

### 5.1 Design principles

All background jobs are implemented as `BackgroundService` (inherits from
`IHostedService`). Each job:
- Runs at a configurable interval (default: every 24 hours at startup)
- Uses `IServiceScopeFactory` to resolve scoped services (repositories,
  notification service) — never inject scoped services directly into a
  singleton `BackgroundService`
- Logs start/end/errors via `ILogger`
- Does NOT throw on individual-record failures — catch per-record exceptions,
  log them, and continue processing the remaining records

### 5.2 `SubscriptionExpiryJob`

File: `MusicApp.Infrastructure/BackgroundJobs/SubscriptionExpiryJob.cs`

**Responsibilities:**
1. Downgrade expired Pro subscriptions to Standard plan
2. Send `abbonamento_in_scadenza` notification 7 days before expiry

**Downgrade logic (runs daily):**

```csharp
// Find subscriptions expired as of today
var today = DateOnly.FromDateTime(DateTime.UtcNow);
var expired = await context.Subscriptions
    .Include(s => s.User)
    .Where(s => s.IsActive && s.DataFine < today)
    .ToListAsync();

foreach (var sub in expired)
{
    sub.IsActive = false;
    sub.User.PlanId = 1;  // Standard (seeded)
    context.Subscriptions.Update(sub);
    context.Users.Update(sub.User);
}
await context.SaveChangesAsync();
```

**Approaching-expiry notification (runs daily):**

Find subscriptions where `DataFine == today + 7 days` AND `is_active = true`.
For each, call `INotificationService.SendAbbonamentoInScadenzaAsync(...)`.

```csharp
var inSevenDays = today.AddDays(7);
var approaching = await context.Subscriptions
    .Where(s => s.IsActive && s.DataFine == inSevenDays)
    .ToListAsync();

foreach (var sub in approaching)
{
    await notificationService.SendAbbonamentoInScadenzaAsync(
        sub.UserId, sub.DataFine, sub.Id);
}
```

### 5.3 `BundleExpiryJob`

File: `MusicApp.Infrastructure/BackgroundJobs/BundleExpiryJob.cs`

**Responsibilities:**
Send `bundle_in_scadenza` notification 7 days before expiry for bundles
with remaining lessons.

```csharp
var sevenDaysFromNow = DateTime.UtcNow.AddDays(7);
var dayStart = sevenDaysFromNow.Date;
var dayEnd   = dayStart.AddDays(1);

// Bundles expiring exactly 7 days from now with remaining lessons
var expiring = await context.LessonBundlePurchases
    .Include(p => p.Bundle)
    .Where(p => p.ExpiresAt.HasValue
             && p.ExpiresAt.Value >= dayStart
             && p.ExpiresAt.Value <  dayEnd
             && p.LezioniUsate < p.LezioniTotali)
    .ToListAsync();

foreach (var purchase in expiring)
{
    await notificationService.SendBundleInScadenzaAsync(
        purchase.UserId,
        purchase.Bundle.Nome,
        purchase.LezioniTotali - purchase.LezioniUsate,
        DateOnly.FromDateTime(purchase.ExpiresAt!.Value),
        purchase.Id);
}
```

### 5.4 Background job registration

In `Program.cs`, replace the `// TODO` comments from Phase 7 with:

```csharp
// Phase 9 — Background jobs
builder.Services.AddHostedService<SubscriptionExpiryJob>();
builder.Services.AddHostedService<BundleExpiryJob>();
```

### 5.5 Job timing

Both jobs run once immediately on startup (after a 1-minute startup delay
to allow the application to fully initialize) and then every 24 hours.

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    // Delay startup to avoid competing with application initialization
    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);

    using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
    do
    {
        try
        {
            await RunAsync(stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "{JobName} encountered an error", GetType().Name);
            // Continue — do not crash the host
        }
    }
    while (await timer.WaitForNextTickAsync(stoppingToken));
}
```

---

## SECTION 6 — N+1 QUERY FIXES

### 6.1 `GetMyChatsHandler` (Phase 6)

**Problem:** `GetUnreadCountAsync` and `GetLastMessageAsync` are called per
chat in a loop → N+1 database queries for a list of N chats.

**Fix:** Add two batch methods to `IChatMessageRepository`:

```csharp
// Returns unread count per chat for the given user (messages not from them)
Task<Dictionary<int, int>> GetUnreadCountBatchAsync(
    IEnumerable<int> chatIds, int excludeUserId);

// Returns the last message preview per chat (contenuto truncated to 100 chars)
Task<Dictionary<int, string?>> GetLastMessageBatchAsync(
    IEnumerable<int> chatIds);
```

**`ChatMessageRepository` implementations:**

```csharp
public async Task<Dictionary<int, int>> GetUnreadCountBatchAsync(
    IEnumerable<int> chatIds, int excludeUserId)
{
    var ids = chatIds.ToList();
    var counts = await context.ChatMessages
        .Where(m => ids.Contains(m.ChatId)
                 && m.SenderId != excludeUserId
                 && !m.Letto)
        .GroupBy(m => m.ChatId)
        .Select(g => new { ChatId = g.Key, Count = g.Count() })
        .ToListAsync();

    return ids.ToDictionary(
        id => id,
        id => counts.FirstOrDefault(c => c.ChatId == id)?.Count ?? 0);
}

public async Task<Dictionary<int, string?>> GetLastMessageBatchAsync(
    IEnumerable<int> chatIds)
{
    var ids = chatIds.ToList();

    // Use ROW_NUMBER or DISTINCT ON equivalent: get the latest message per chat
    // EF Core: use GroupBy + Max then re-query, or raw SQL
    var latestIds = await context.ChatMessages
        .Where(m => ids.Contains(m.ChatId))
        .GroupBy(m => m.ChatId)
        .Select(g => g.OrderByDescending(m => m.CreatedAt).First().Id)
        .ToListAsync();

    var messages = await context.ChatMessages
        .Where(m => latestIds.Contains(m.Id))
        .Select(m => new { m.ChatId, m.Contenuto })
        .ToListAsync();

    return ids.ToDictionary(
        id => id,
        id => messages.FirstOrDefault(m => m.ChatId == id) is { } msg
              ? (msg.Contenuto.Length > 100
                  ? msg.Contenuto[..100]
                  : msg.Contenuto)
              : null);
}
```

**`GetMyChatsHandler` update:**

Replace the per-chat loop with batch calls:

```csharp
var chatIds = chats.Select(c => c.Id).ToList();

// Batch — 2 queries total regardless of list size
var unreadCounts  = await _messageRepo
    .GetUnreadCountBatchAsync(chatIds, userId);
var lastMessages  = await _messageRepo
    .GetLastMessageBatchAsync(chatIds);

// Map
var dtos = chats.Select(chat => new ChatSummaryDto(
    Id               : chat.Id,
    StudentId        : chat.StudentId,
    StudentNickname  : chat.Student.Nickname,
    TeacherId        : chat.TeacherId,
    TeacherNickname  : chat.Teacher.Nickname,
    UnreadCount      : unreadCounts.GetValueOrDefault(chat.Id, 0),
    LastMessage      : lastMessages.GetValueOrDefault(chat.Id),
    LastMessageAt    : chat.LastMessageAt,
    CreatedAt        : chat.CreatedAt
)).ToList();
```

Total query count: 1 (chats with includes) + 1 (unread counts) + 2 (last
messages — two sub-queries) = 4 queries regardless of number of chats.
Previously: 1 + 2N queries.

### 6.2 `AdminStatsRepository.GetPlatformOverviewAsync` (Phase 8)

**Problem:** 9 separate `CountAsync`/`SumAsync` calls = 9 sequential DB
round-trips.

**Fix:** Parallelise the independent queries using `Task.WhenAll`:

```csharp
public async Task<PlatformStatsDto> GetPlatformOverviewAsync()
{
    var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);
    var today         = DateOnly.FromDateTime(DateTime.UtcNow);

    var t1  = context.Users.CountAsync(u => u.IsActive);
    var t2  = context.Users.CountAsync(u => !u.IsActive);
    var t3  = context.Users.CountAsync(u => u.Role.Nome == "Insegnante");
    var t4  = context.Users.CountAsync(u => u.Plan.Nome == "Pro");
    var t5  = context.Posts.CountAsync();
    var t6  = context.Comments.CountAsync();
    var t7  = context.LessonBookings.CountAsync();
    var t8  = context.Attempts.CountAsync();
    var t9  = context.Subscriptions.CountAsync(
                  s => s.IsActive && s.DataFine >= today);
    var t10 = context.Payments
                  .Where(p => p.Stato == "completed"
                           && p.CreatedAt >= thirtyDaysAgo)
                  .SumAsync(p => (decimal?)p.Importo);

    await Task.WhenAll(t1, t2, t3, t4, t5, t6, t7, t8, t9, t10);

    return new PlatformStatsDto(
        TotaleUtentiAttivi     : t1.Result,
        TotaleUtentiBannati    : t2.Result,
        TotaleInsegnanti       : t3.Result,
        TotaleUtentiPro        : t4.Result,
        TotalePost             : t5.Result,
        TotaleCommenti         : t6.Result,
        TotalePrenotazioni     : t7.Result,
        TotaleTentativi        : t8.Result,
        TotaleIscrizioniAttive : t9.Result,
        EntrateUltimoMese      : t10.Result ?? 0m
    );
}
```

Note: `Task.WhenAll` with EF Core requires each query to use a SEPARATE
`DbContext` instance, OR requires that the queries are all issued on the
same context but without awaiting in between (which EF Core does NOT support
— it uses a single connection). The safe pattern here is to use
`ToListAsync()` on each to execute immediately and build the aggregate:

Actually, EF Core does NOT support multiple concurrent operations on the
same DbContext instance. `Task.WhenAll` with multiple EF Core queries on
the same context will throw `InvalidOperationException`. The correct
approach is to materialize intermediate results sequentially but use
projection to minimize round trips:

```csharp
// Use a single aggregation query where possible:
var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);
var today         = DateOnly.FromDateTime(DateTime.UtcNow);

// Execute the 9 queries sequentially (EF Core single-connection constraint)
// But use compiled queries or projection to minimize per-query overhead
var activeUsers    = await context.Users.CountAsync(u => u.IsActive);
var bannedUsers    = await context.Users.CountAsync(u => !u.IsActive);
var teachers       = await context.Users
                         .CountAsync(u => u.Role.Nome == "Insegnante");
// ... etc (sequential, same as Phase 8 implementation)
```

The correct optimization for this scenario is to use a single raw SQL query
or stored procedure. Since this project avoids raw SQL in favor of EF Core,
the sequential approach is acceptable for a school project. Add a comment:
`// Note: these queries are sequential due to EF Core single-context constraint.`
`// For production, consider a raw SQL aggregate or a dedicated read replica.`

Remove the `Task.WhenAll` approach — it is incorrect with a single context.
The Phase 8 implementation is already the correct approach. No change needed.

---

## SECTION 7 — RATE LIMITING

### 7.1 Configuration

ASP.NET Core 7+ includes built-in rate limiting via `System.Threading.RateLimiting`.

Add to `Program.cs` before `app.Build()`:

```csharp
builder.Services.AddRateLimiter(options =>
{
    // Fixed window: 10 requests per minute per IP on auth endpoints
    options.AddFixedWindowLimiter("AuthPolicy", limiterOptions =>
    {
        limiterOptions.PermitLimit           = 10;
        limiterOptions.Window                = TimeSpan.FromMinutes(1);
        limiterOptions.QueueProcessingOrder  = QueueProcessingOrder.OldestFirst;
        limiterOptions.QueueLimit            = 0;  // reject immediately, no queue
    });

    // Fixed window: 30 requests per minute per IP on general API
    options.AddFixedWindowLimiter("GeneralPolicy", limiterOptions =>
    {
        limiterOptions.PermitLimit = 30;
        limiterOptions.Window      = TimeSpan.FromMinutes(1);
        limiterOptions.QueueLimit  = 0;
    });

    // Response when limit exceeded
    options.OnRejected = async (context, _) =>
    {
        context.HttpContext.Response.StatusCode = 429;
        await context.HttpContext.Response.WriteAsJsonAsync(
            new ApiError("RATE_LIMIT_EXCEEDED",
                "Too many requests. Please try again in a moment."));
    };
});
```

Add after `app.Build()`:
```csharp
app.UseRateLimiter();
```

`UseRateLimiter()` must be placed AFTER `UseRouting()` and BEFORE
`UseAuthentication()`.

### 7.2 Apply to controllers

Add `[EnableRateLimiting("AuthPolicy")]` to `AuthController` at class level.

Add `[EnableRateLimiting("GeneralPolicy")]` to all other API controllers
at class level. Controllers already built in previous phases should be
updated — list all:
- `UsersController`, `ExerciseTypesController`, `LevelsController`,
  `AttemptsController`, `PostsController`, `CommentsController`,
  `VotesController`, `TeachersController`, `BookingsController`,
  `LessonBundlesController`, `PaymentsController`, `SubscriptionsController`,
  `ChatsController`, `NotificationsController`

Admin controllers (`AdminUsersController`, `AdminContentController`,
`AdminTeachersController`, `AdminStatsController`, `AdminBundlesController`)
do NOT get rate limiting — admin actions are low-frequency and already
protected by the `IsAdmin` policy.

The webhook controller (`WebhooksController`) does NOT get rate limiting —
Stripe may send bursts of events that would be incorrectly throttled.

---

## SECTION 8 — HEALTH CHECK

### 8.1 Registration

```csharp
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database")
    .AddCheck("self", () => HealthCheckResult.Healthy());
```

If Redis is configured (Section 13), add:
```csharp
    .AddRedis(redisConnectionString, "redis");
```

### 8.2 Endpoint mapping

```csharp
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
    // UIResponseWriter requires HealthChecks.UI.Client NuGet package.
    // Alternatively, use the default plain-text writer:
    // ResponseWriter = async (context, report) => {
    //     context.Response.ContentType = "application/json";
    //     await context.Response.WriteAsJsonAsync(new {
    //         status = report.Status.ToString(),
    //         checks = report.Entries.Select(e => new {
    //             name = e.Key, status = e.Value.Status.ToString()
    //         })
    //     });
    // }
});
```

Use the simpler inline `ResponseWriter` version (no additional NuGet):

```csharp
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            status = report.Status.ToString(),
            duration = report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.Select(e => new
            {
                name     = e.Key,
                status   = e.Value.Status.ToString(),
                duration = e.Value.Duration.TotalMilliseconds,
                error    = e.Value.Exception?.Message
            })
        });
    }
});
```

The `/health` endpoint is anonymous (no `[Authorize]` — monitoring
systems must reach it without a token).

---

## SECTION 9 — GLOBAL EXCEPTION HANDLER

### 9.1 Implementation

File: `MusicApp.Web/Middleware/GlobalExceptionHandler.cs`

```csharp
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MusicApp.Web.Middleware;

public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
        => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext         httpContext,
        Exception           exception,
        CancellationToken   cancellationToken)
    {
        _logger.LogError(exception,
            "Unhandled exception on {Method} {Path}",
            httpContext.Request.Method,
            httpContext.Request.Path);

        var statusCode = exception switch
        {
            ArgumentException       => StatusCodes.Status400BadRequest,
            UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
            KeyNotFoundException    => StatusCodes.Status404NotFound,
            _                       => StatusCodes.Status500InternalServerError
        };

        httpContext.Response.StatusCode  = statusCode;
        httpContext.Response.ContentType = "application/json";

        var detail = statusCode == 500
            ? "An unexpected error occurred. Please try again later."
            : exception.Message;

        await httpContext.Response.WriteAsJsonAsync(
            new ApiError("INTERNAL_ERROR", detail),
            cancellationToken);

        return true;  // handled — suppress default error page
    }
}
```

### 9.2 Registration

```csharp
// Before app.Build()
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// After app.Build(), before all other middleware
app.UseExceptionHandler();
```

`UseExceptionHandler()` with no arguments uses the registered
`IExceptionHandler` implementation. Must be the FIRST middleware in the
pipeline to catch exceptions from all subsequent middleware.

---

## SECTION 10 — RESPONSE CACHING

### 10.1 Endpoints to cache

| Endpoint | Cache duration | Reason |
|---|---|---|
| `GET /api/exercise-types` | 1 hour | Seed data — never changes |
| `GET /api/levels` | 5 minutes | Changes rarely; unlock state is per-user |
| `GET /api/lesson-bundles` | 5 minutes | Changes when admin toggles |
| `GET /api/admin/stats/overview` | 5 minutes | Expensive aggregation |

Note: `GET /api/levels` includes user-specific unlock state → the cache
key must include the `userId`. Use `IMemoryCache` with compound keys, NOT
output caching (which would serve one user's data to another).

`GET /api/exercise-types` and `GET /api/lesson-bundles` are anonymous →
safe for shared in-memory caching.

### 10.2 `IMemoryCache` registration

```csharp
// Already available in ASP.NET Core — no extra package needed
builder.Services.AddMemoryCache();
```

### 10.3 Cache wrapper service

File: `MusicApp.Application/Caching/ICacheService.cs`

```csharp
public interface ICacheService
{
    Task<T> GetOrCreateAsync<T>(
        string cacheKey,
        Func<Task<T>> factory,
        TimeSpan duration);

    void Invalidate(string cacheKey);
    void InvalidateByPrefix(string prefix);
}
```

File: `MusicApp.Infrastructure/Caching/MemoryCacheService.cs`

```csharp
public class MemoryCacheService : ICacheService
{
    private readonly IMemoryCache _cache;
    private readonly ConcurrentDictionary<string, bool> _keys = new();

    public MemoryCacheService(IMemoryCache cache) => _cache = cache;

    public async Task<T> GetOrCreateAsync<T>(
        string cacheKey, Func<Task<T>> factory, TimeSpan duration)
    {
        if (_cache.TryGetValue(cacheKey, out T? cached))
            return cached!;

        var value = await factory();
        _cache.Set(cacheKey, value, duration);
        _keys.TryAdd(cacheKey, true);
        return value;
    }

    public void Invalidate(string cacheKey)
    {
        _cache.Remove(cacheKey);
        _keys.TryRemove(cacheKey, out _);
    }

    public void InvalidateByPrefix(string prefix)
    {
        foreach (var key in _keys.Keys.Where(k => k.StartsWith(prefix)))
        {
            _cache.Remove(key);
            _keys.TryRemove(key, out _);
        }
    }
}
```

Register:
```csharp
builder.Services.AddSingleton<ICacheService, MemoryCacheService>();
```

### 10.4 Cache key constants

File: `MusicApp.Application/Caching/CacheKeys.cs`

```csharp
public static class CacheKeys
{
    public const string ExerciseTypes    = "exercise_types";
    public const string ActiveBundles    = "active_bundles";
    public const string PlatformStats    = "admin_platform_stats";
    public static string UserLevels(int userId) => $"levels_user_{userId}";
}
```

### 10.5 Applying caching to handlers

**`GetExerciseTypesHandler`** — inject `ICacheService`, wrap the repo call:
```csharp
return await _cache.GetOrCreateAsync(
    CacheKeys.ExerciseTypes,
    () => _repo.GetAllAsync().ContinueWith(t =>
        t.Result.Select(MapToDto).ToList() as IReadOnlyList<ExerciseTypeDto>),
    TimeSpan.FromHours(1));
```

**`GetActiveBundlesHandler`** — inject `ICacheService`:
```csharp
return await _cache.GetOrCreateAsync(
    CacheKeys.ActiveBundles,
    async () => (await _bundleRepo.GetActiveAsync()).Select(MapToDto).ToList(),
    TimeSpan.FromMinutes(5));
```

**`GetPlatformOverviewHandler`** — inject `ICacheService`:
```csharp
return await _cache.GetOrCreateAsync(
    CacheKeys.PlatformStats,
    () => _statsRepo.GetPlatformOverviewAsync(),
    TimeSpan.FromMinutes(5));
```

**`GetLevelsHandler`** — per-user cache:
```csharp
return await _cache.GetOrCreateAsync(
    CacheKeys.UserLevels(userId),
    async () => { /* existing handler logic */ },
    TimeSpan.FromMinutes(5));
```

**Cache invalidation:**

- When admin toggles a bundle: call `_cache.Invalidate(CacheKeys.ActiveBundles)`
  in `ToggleBundleHandler` and `CreateBundleHandler` and `UpdateBundleHandler`.
- When a user's level unlocks (`SaveAttemptHandler`): call
  `_cache.Invalidate(CacheKeys.UserLevels(userId))`.
- Platform stats: let the 5-minute TTL handle expiry naturally.

Inject `ICacheService` into the relevant handlers via constructor.

---

## SECTION 11 — ADDITIONAL DB INDEXES

### 11.1 New EF Core migration

Name: `Phase9Optimizations`

```bash
dotnet ef migrations add Phase9Optimizations \
  --project src/MusicApp.Infrastructure \
  --startup-project src/MusicApp.Web \
  --output-dir Persistence/Migrations
```

### 11.2 New Fluent API index configurations

Add to the existing `IEntityTypeConfiguration<T>` classes:

**`AttemptConfiguration`** — append:
```csharp
entity.HasIndex(a => new { a.UserId, a.ExerciseTypeId, a.CreatedAt })
      .HasDatabaseName("IX_Attempts_UserExerciseCreated");
```
Rationale: covers the rotation query (count + delete oldest by date) and
the FSRS analytics query.

**`NotificationConfiguration`** — append:
```csharp
entity.HasIndex(n => new { n.UserId, n.IsArchived, n.CreatedAt })
      .HasDatabaseName("IX_Notifications_UserArchivedCreated");
```
Rationale: covers `GetPagedAsync` and `GetUnreadCountAsync` filters.

**`ChatMessageConfiguration`** — append:
```csharp
entity.HasIndex(m => new { m.ChatId, m.CreatedAt })
      .HasDatabaseName("IX_ChatMessages_ChatCreated");
```
Rationale: covers paginated message retrieval (order by CreatedAt desc).

**`LessonBookingConfiguration`** — append:
```csharp
entity.HasIndex(b => new { b.TeacherId, b.Stato })
      .HasDatabaseName("IX_LessonBookings_TeacherStato");

entity.HasIndex(b => new { b.StudentId, b.Stato })
      .HasDatabaseName("IX_LessonBookings_StudentStato");
```
Rationale: covers teacher dashboard queries and `TeacherManagesStudent` check.

**`SessionConfiguration`** — append:
```csharp
entity.HasIndex(s => new { s.UserId, s.ExpiresAt })
      .HasDatabaseName("IX_Sessions_UserExpiry");
```
Rationale: covers `DeleteAllForUserAsync` and startup expiry purge.

**`VoteConfiguration`** — the `(user_id, target_type, target_id)` unique
index already exists from Phase 0. Verify it is present; if not, add it.

### 11.3 Apply migration

```bash
dotnet ef database update \
  --project src/MusicApp.Infrastructure \
  --startup-project src/MusicApp.Web
```

---

## SECTION 12 — LEVEL THRESHOLD REVIEW ENDPOINT

### 12.1 Context

The `punteggio_minimo_sblocco` values (70/75/80) were noted as
"provisional placeholders" in Phase 0 seed data. This endpoint gives the
admin the data needed to revise them based on real usage.

### 12.2 New endpoint

#### `GET /api/admin/stats/level-completion` — `[Authorize(Policy = "IsAdmin")]`

Response: `LevelCompletionStatsDto[]`

Add to `AdminStatsController`.

### 12.3 `LevelCompletionStatsDto`

```csharp
public record LevelCompletionStatsDto(
    int     LevelId,
    string  LevelNome,
    int     ExerciseTypeId,
    string  ExerciseTypeNome,
    byte    NumeroLivello,
    int     PunteggioMinimoSblocco,   // current threshold
    int     TotaleAttemptsPerLevel,   // attempts made at this level
    decimal MediaPunteggio,           // average score across all users
    decimal PassRate,                 // % of attempts that met threshold
    decimal SuggestedThreshold        // 75th percentile of passing scores
);
```

`SuggestedThreshold` is the 75th-percentile score across all attempts
for that level — a reasonable heuristic for setting the unlock threshold.

### 12.4 `IAdminStatsRepository` addition

Append to `IAdminStatsRepository`:

```csharp
Task<IReadOnlyList<LevelCompletionStatsDto>> GetLevelCompletionStatsAsync();
```

### 12.5 `AdminStatsRepository` implementation

```csharp
public async Task<IReadOnlyList<LevelCompletionStatsDto>>
    GetLevelCompletionStatsAsync()
{
    var levels = await context.Levels
        .Include(l => l.ExerciseType)
        .AsNoTracking()
        .ToListAsync();

    var result = new List<LevelCompletionStatsDto>();

    foreach (var level in levels.OrderBy(l => l.ExerciseTypeId)
                                 .ThenBy(l => l.NumeroLivello))
    {
        var attempts = await context.Attempts
            .Where(a => a.LevelId == level.Id)
            .Select(a => a.Punteggio)
            .ToListAsync();

        if (attempts.Count == 0)
        {
            result.Add(new LevelCompletionStatsDto(
                level.Id, level.Nome, level.ExerciseTypeId,
                level.ExerciseType.Nome, level.NumeroLivello,
                level.PunteggioMinimoSblocco, 0, 0m, 0m, 0m));
            continue;
        }

        var sorted     = attempts.OrderBy(p => p).ToList();
        var median     = sorted[sorted.Count / 2];
        var p75Index   = (int)Math.Ceiling(sorted.Count * 0.75) - 1;
        var p75        = sorted[Math.Max(0, p75Index)];
        var passCount  = attempts.Count(p => p >= level.PunteggioMinimoSblocco);
        var passRate   = Math.Round((decimal)passCount / attempts.Count, 4);
        var media      = Math.Round((decimal)attempts.Average(), 2);

        result.Add(new LevelCompletionStatsDto(
            LevelId                : level.Id,
            LevelNome              : level.Nome,
            ExerciseTypeId         : level.ExerciseTypeId,
            ExerciseTypeNome       : level.ExerciseType.Nome,
            NumeroLivello          : level.NumeroLivello,
            PunteggioMinimoSblocco : level.PunteggioMinimoSblocco,
            TotaleAttemptsPerLevel : attempts.Count,
            MediaPunteggio         : media,
            PassRate               : passRate,
            SuggestedThreshold     : (decimal)p75
        ));
    }

    return result;
}
```

### 12.6 Handler

File: `MusicApp.Application/UseCases/Admin/GetLevelCompletionStatsHandler.cs`

```csharp
public async Task<Result<IReadOnlyList<LevelCompletionStatsDto>>>
    HandleAsync()
{
    var stats = await _statsRepo.GetLevelCompletionStatsAsync();
    return Result.Ok(stats);
}
```

Add to `AdminStatsController`:
```csharp
[HttpGet("level-completion")]
public async Task<IActionResult> GetLevelCompletion()
{
    var result = await _handler.HandleAsync();
    return Ok(result.Value);
}
```

Register `GetLevelCompletionStatsHandler` in `AddApplication`.

---

## SECTION 13 — REDIS BACKPLANE FOR SIGNALR (OPTIONAL)

This section is optional. Implement only if horizontal scaling is required.

### 13.1 Context

The current in-memory SignalR transport (Phases 6–7) works correctly for
a single-server deployment. If the application is deployed across multiple
instances, users connected to different instances cannot receive messages
from each other — the `"user_{userId}"` and `"chat_{chatId}"` groups
exist only in memory on one server.

The Redis backplane synchronizes group membership and message delivery
across all instances.

### 13.2 Implementation

Add NuGet package to `MusicApp.Infrastructure`:
```
Microsoft.AspNetCore.SignalR.StackExchangeRedis
```

Add to `appsettings.json`:
```json
"Redis": {
  "ConnectionString": ""
}
```

Add to `appsettings.Development.json`:
```json
"Redis": {
  "ConnectionString": "localhost:6379"
}
```

In `Program.cs`, replace:
```csharp
builder.Services.AddSignalR();
```

With:
```csharp
var redisConnection = builder.Configuration["Redis:ConnectionString"];

if (!string.IsNullOrEmpty(redisConnection))
{
    builder.Services.AddSignalR()
        .AddStackExchangeRedis(redisConnection, options =>
        {
            options.Configuration.ChannelPrefix =
                RedisChannel.Literal("MusicApp");
        });
}
else
{
    builder.Services.AddSignalR();  // fallback to in-memory for dev
}
```

Add to `docker-compose.yml`:
```yaml
  redis:
    image: redis:7-alpine
    container_name: musicapp_redis
    restart: unless-stopped
    ports:
      - "6379:6379"
    volumes:
      - redis_data:/data

volumes:
  mariadb_data:
  redis_data:    # add this line
```

Update `/health` endpoint registration (Section 8) to include Redis check
when the connection string is configured.

---

## SECTION 14 — DI & PROGRAM.CS SUMMARY

All additions to `Program.cs` in order (append to existing pipeline):

```csharp
// Before builder.Build():
builder.Services.AddRateLimiter(options => { /* Section 7 */ });
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ICacheService, MemoryCacheService>();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");
builder.Services.AddHostedService<SubscriptionExpiryJob>();
builder.Services.AddHostedService<BundleExpiryJob>();

// Application DI:
services.AddScoped<GetFsrsAnalyticsHandler>();
services.AddScoped<GetLevelCompletionStatsHandler>();

// Infrastructure DI:
services.AddScoped<ICacheService, MemoryCacheService>();  // or singleton above

// After app.Build():
app.UseExceptionHandler();          // FIRST in pipeline
// ... existing middleware ...
app.UseRateLimiter();               // after UseRouting, before UseAuthentication
// ... existing middleware ...
app.MapHealthChecks("/health", /* ... */);
// Remove TODO comments from Phase 7 (background jobs now registered above)
```

---

## SECTION 15 — VALIDATION CHECKLIST

Before declaring Phase 9 complete, verify every item:

- [ ] `dotnet build` passes with 0 errors across all 4 projects
- [ ] `GET /api/users/me/fsrs-analytics?exerciseTypeId=1` returns empty
      array for a user with no attempts
- [ ] After saving attempts with errors, the analytics endpoint returns
      the correct element error frequencies
- [ ] `ErrorRate` is bounded to [0.0, 1.0] and rounded to 4 decimal places
- [ ] `GET /api/posts` now returns correct non-zero `CommentCount`
      for posts that have comments
- [ ] `CommentCount` uses a batch query (2 total DB round-trips for the
      list regardless of page size) — verify via query logging
- [ ] Stripe webhook with event type `checkout.session.expired` marks the
      Payment row as `stato = "failed"` in DB
- [ ] `SubscriptionExpiryJob` runs on startup (after 1-min delay) and sets
      expired subscriptions to `is_active=false` and `user.plan_id=1`
- [ ] `SubscriptionExpiryJob` sends `abbonamento_in_scadenza` notification
      for subscriptions expiring in exactly 7 days
- [ ] `BundleExpiryJob` sends `bundle_in_scadenza` for bundles expiring in
      exactly 7 days with remaining lessons
- [ ] `// TODO` comments from Phase 7 are removed from `Program.cs`
- [ ] `GET /api/auth/login` called 11 times in 1 minute returns 429 on
      the 11th request
- [ ] `GET /api/chats` calls `GetUnreadCountBatchAsync` once for all chats
      (not once per chat) — verify by checking the SQL query count
- [ ] `GET /health` returns 200 with JSON body when DB is reachable
- [ ] `GET /health` returns 503 when DB is unreachable
- [ ] An unhandled exception returns `{ "code": "INTERNAL_ERROR", ... }`
      in JSON with status 500 (no HTML error page)
- [ ] `GET /api/exercise-types` served from cache on second call
      (verify via log: "Executing DbCommand" appears only on first call)
- [ ] Cache for `UserLevels` is invalidated after a level is unlocked
      (verify second call to `GET /api/levels` reflects the new unlock)
- [ ] Cache for `ActiveBundles` is invalidated after admin toggles a bundle
- [ ] `Phase9Optimizations` migration applies cleanly
- [ ] New indexes are visible in Adminer for the affected tables
- [ ] `GET /api/admin/stats/level-completion` returns a row per level with
      correct `TotaleAttemptsPerLevel`, `PassRate`, and `SuggestedThreshold`
- [ ] `SuggestedThreshold = 0` for levels with no attempts

---

## SECTION 16 — FINAL PROJECT STATE

After Phase 9 completes, the full application implements:

**API surface:** 75 REST endpoints + 2 SignalR hubs (`/hubs/chat`,
`/hubs/notifications`)

**Authorization:** 9 policies (DefaultPolicy, CanDeleteOwnAccount,
IsAdmin, IsTeacher, OwnerOrAdmin, TeacherOwnsSlot, TeacherOwnsBooking,
StudentOwnsBooking, BookingParticipant, TeacherManagesStudent, RatingWindow)

**Background jobs:** SubscriptionExpiryJob, BundleExpiryJob

**Caching:** ICacheService with MemoryCache backing; Redis backplane
available for SignalR in multi-instance deployments

**Known limitations (accepted for school project scope):**
- Subscription renewal requires manual re-purchase (no Stripe subscription
  billing used)
- `is_active` claim in JWT reflects ban state with up to 15-minute lag
- Level threshold updates require admin to manually apply suggested values
  via database or a future `PATCH /api/admin/levels/{id}` endpoint
- No email verification or password reset via email
- No file attachments in chat