# SYSTEM PROMPT — Phase 7: Notification System
# Music Learning App

You are a senior .NET backend engineer continuing work on a solution built
across Phases 0–6. All previous phases are complete.

Your scope in this phase:
- Application layer: `INotificationRepository`, `INotificationService`,
  `INotificationPushService` interfaces; 6 REST use-case handlers; DTOs
  and validators; notification dispatch logic injected into 7 existing
  handlers from previous phases (retroactive injection)
- Infrastructure layer: `NotificationRepository`, `NotificationService`
  implementations
- Web layer: `NotificationsController` (5 endpoints), `NotificationHub`
  (SignalR at `/hubs/notifications`), `SignalRNotificationPushService`;
  hub endpoint registration in `Program.cs`
- Retroactive modification of 7 existing handlers to add
  `INotificationService` as a constructor dependency and call it at the
  appropriate point in their logic

No frontend. Backend API only.

---

## SECTION 1 — PREREQUISITES & CONSTRAINTS

**Phases 0–6 outputs (already exist, do not touch unless explicitly
instructed in Section 8):**
- All 22 EF Core entities including `Notification`
- All Phase 1–6 interfaces, handlers, DTOs, controllers, SignalR hub
- `IChatNotificationService` and `SignalRChatNotificationService` from Phase 6
- `IUserRepository`, `ILessonBookingRepository`, `IPostRepository`,
  `ICommentRepository`, `IChatRepository` — all from previous phases
- `ChatHub` at `/hubs/chat` — do not modify

**New ErrorCodes to append** to the existing `ErrorCodes` static class:

```csharp
// Phase 7
public const string NotificationNotFound = "NOTIFICATION_NOT_FOUND";
public const string NotificationArchived = "NOTIFICATION_ARCHIVED";
```

---

## SECTION 2 — NOTIFICATION TYPE DICTIONARY

All valid `tipo` values. These are stored as `VARCHAR(50)` in the DB.
Define a static class as the canonical reference to avoid magic strings:

File: `MusicApp.Application/Notifications/NotificationTypes.cs`

```csharp
namespace MusicApp.Application.Notifications;

public static class NotificationTypes
{
    public const string LezionePropostaInsegnante = "lezione_proposta";
    public const string LezioneConfermata         = "lezione_confermata";
    public const string LezioneCancellata         = "lezione_cancellata";
    public const string LezioneCompletata         = "lezione_completata";
    public const string MessaggioRicevuto         = "messaggio_ricevuto";
    public const string CommentiRisposta          = "commento_risposta";
    public const string PostRisposta              = "post_risposta";
    public const string LivelloSbloccato          = "livello_sbloccato";
    public const string RecordBattuto             = "record_battuto";
    public const string BundleInScadenza          = "bundle_in_scadenza";
    public const string AbbonamentoInScadenza     = "abbonamento_in_scadenza";
    public const string ModerazioneRicevuta       = "moderazione_ricevuta";
}
```

---

## SECTION 3 — NOTIFICATION CONTENT SPECIFICATION

Each dispatch site must use the exact `titolo` and `corpo` strings below.
Hardcode them in the `NotificationService` dispatch methods, not in the
callers.

| Tipo | Titolo | Corpo |
|---|---|---|
| `lezione_proposta` | `"Nuova richiesta di lezione"` | `"$studentNickname ha richiesto una lezione per il $dataOra."` |
| `lezione_confermata` | `"Lezione confermata"` | `"La tua lezione del $dataOra con $teacherNickname è stata confermata."` |
| `lezione_cancellata` | `"Lezione cancellata"` | `"La lezione del $dataOra è stata cancellata."` |
| `lezione_completata` | `"Lezione completata — lascia una valutazione"` | `"La lezione del $dataOra con $teacherNickname è stata completata. Hai 48 ore per lasciare un feedback."` |
| `messaggio_ricevuto` | `"Nuovo messaggio da $senderNickname"` | First 80 characters of `message.Contenuto`, followed by `"…"` if truncated. |
| `commento_risposta` | `"$authorNickname ha risposto al tuo commento"` | First 80 characters of the reply's `Contenuto`, followed by `"…"` if truncated. |
| `post_risposta` | `"$authorNickname ha commentato il tuo post"` | First 80 characters of the comment's `Contenuto`, followed by `"…"` if truncated. |
| `livello_sbloccato` | `"Nuovo livello sbloccato!"` | `"Hai sbloccato «$livelloNome» in $esercizioNome."` |
| `record_battuto` | `"Nuovo record personale!"` | `"Hai battuto il tuo record in $esercizioNome con $punteggio punti."` |
| `bundle_in_scadenza` | `"Il tuo bundle sta per scadere"` | `"Il bundle «$bundleNome» scade il $dataScadenza. Hai ancora $lezioniRimanenti lezioni disponibili."` |
| `abbonamento_in_scadenza` | `"Il tuo piano Pro sta per scadere"` | `"Il tuo abbonamento Pro scade il $dataFine. Rinnova per continuare ad accedere a tutti i vantaggi."` |
| `moderazione_ricevuta` | `"Un tuo contenuto è stato rimosso"` | `"Un tuo $tipoContenuto è stato rimosso dall'amministrazione. Motivo: $motivazione."` |

Variable interpolation is done in C# with string interpolation at dispatch
time. The `$` prefixed names above are placeholders for actual values passed
to the dispatch method.

---

## SECTION 4 — DOMAIN RULES

### 4.1 Ownership enforcement

A user can only interact with their own notifications. For `POST
/api/notifications/{id}/read`, `POST /api/notifications/{id}/archive`,
load the notification by `id`. If `notification.UserId != currentUserId`,
return `404 Not Found` — treat it as if the notification does not exist
for this user (do not reveal existence to other users).

### 4.2 Archiving vs reading

Archiving and reading are independent:
- A notification can be read without being archived.
- A notification can be archived without being explicitly read first —
  archiving implicitly marks it as read if it is not already.
- An archived notification cannot be re-archived (idempotent: return
  `204 No Content` with no error if already archived).
- Archived notifications are excluded from `GET /api/notifications`
  (the list endpoint) and from `GET /api/notifications/unread-count`.

### 4.3 Self-notification suppression

Notifications are never dispatched to the user who triggered the action:
- `post_risposta` → notify the post author ONLY IF post author ≠ commenter
- `commento_risposta` → notify the parent comment author ONLY IF parent
  comment author ≠ replier
- `messaggio_ricevuto` → always notify the recipient (sender ≠ recipient
  by domain rule in Phase 6, so no guard needed here)
- All booking notifications: student and teacher are always different
  users (enforced in Phase 4), so no guard needed

### 4.4 Duplicate notification suppression

Dispatching the same notification type for the same `targetType`/`targetId`
combination to the same user within a short window could result in duplicate
rows. For this project, duplicate suppression is NOT required — each state
transition generates exactly one notification, so duplicates should not
occur structurally. Do not add deduplication logic.

### 4.5 Pagination for notification list

`GET /api/notifications` returns only `is_archived = false` notifications.
Default `Page=1`, `PageSize=20`, max `PageSize=50`. Include `TotalCount`
in the response.

Ordering: `CreatedAt` descending (newest first).

### 4.6 Real-time push semantics

Every time a notification is created in the DB, `INotificationPushService`
is called fire-and-forget to push the notification to the recipient via
SignalR `NotificationHub`. If the user is offline, the push is silently
dropped — the notification persists in the DB and will appear on the next
`GET /api/notifications` call.

### 4.7 `bundle_in_scadenza` and `abbonamento_in_scadenza` dispatch

These two notification types are triggered by a background check on
subscription/bundle expiry dates. A full background job (IHostedService)
is out of scope for this phase. Instead:

- Define the dispatch methods in `INotificationService` for completeness.
- Implement them in `NotificationService`.
- Leave the invocation site as a `// TODO: call from background job (Phase 9)`
  comment in `Program.cs`. Do NOT create a hosted service or timer in
  this phase.

---

## SECTION 5 — APPLICATION LAYER: INTERFACES

### 5.1 `INotificationRepository`

File: `MusicApp.Application/Interfaces/INotificationRepository.cs`

```csharp
// Returns non-archived notifications for the user, newest first, paginated.
Task<(IReadOnlyList<Notification> Items, int TotalCount)> GetPagedAsync(
    int userId, int page, int pageSize);

// Count of is_read=false AND is_archived=false for the user.
Task<int> GetUnreadCountAsync(int userId);

Task<Notification?> GetByIdAsync(int id);

Task<Notification> CreateAsync(Notification notification);

// Sets is_read=true, read_at=readAt for a single notification.
Task MarkReadAsync(int notificationId, DateTime readAt);

// Bulk: sets is_read=true, read_at=readAt for all unread, non-archived
// notifications of this user.
Task MarkAllReadAsync(int userId, DateTime readAt);

// Sets is_archived=true (and is_read=true if not already).
Task ArchiveAsync(int notificationId, DateTime archivedAt);
```

### 5.2 `INotificationService`

File: `MusicApp.Application/Interfaces/INotificationService.cs`

This interface is injected into handlers from previous phases to dispatch
notifications. It encapsulates both DB persistence and real-time push.

```csharp
public interface INotificationService
{
    // Generic low-level dispatch — used internally and by admin (Phase 8)
    Task SendAsync(
        int     recipientUserId,
        string  tipo,
        string  titolo,
        string? corpo      = null,
        string? targetType = null,
        int?    targetId   = null);

    // Booking-specific dispatchers (called from Phase 4 handlers)
    Task SendLezionePropostaAsync(LessonBooking booking, string studentNickname);
    Task SendLezioneConfermataAsync(LessonBooking booking, string teacherNickname);
    Task SendLezioneCancellataAsync(LessonBooking booking, int cancellerUserId);
    Task SendLezioneCompletataAsync(LessonBooking booking, string teacherNickname);

    // Comment dispatchers (called from Phase 3 handler)
    Task SendCommentoRispostaAsync(Comment reply, string authorNickname,
                                   int parentCommentAuthorId);
    Task SendPostRispostaAsync(Comment comment, string authorNickname,
                               int postAuthorId);

    // Exercise dispatchers (called from Phase 2 handler)
    Task SendLivelloSbloccatoAsync(int userId, string livelloNome,
                                   string esercizioNome, int livelloId);
    Task SendRecordBattuoAsync(int userId, string esercizioNome,
                               int punteggio);

    // Message dispatcher (called from Phase 6 handler)
    Task SendMessaggioRicevutoAsync(int recipientUserId, string senderNickname,
                                    string contenutoPreview, int chatId);

    // Expiry dispatchers (invocation site is TODO — Phase 9)
    Task SendBundleInScadenzaAsync(int userId, string bundleNome,
                                   int lezioniRimanenti, DateOnly dataScadenza,
                                   int bundlePurchaseId);
    Task SendAbbonamentoInScadenzaAsync(int userId, DateOnly dataFine,
                                        int subscriptionId);

    // Moderation dispatcher (called from Phase 8 admin handlers)
    Task SendModerazioneRicevutaAsync(int targetUserId, string tipoContenuto,
                                      string motivazione);
}
```

### 5.3 `INotificationPushService`

File: `MusicApp.Application/Interfaces/INotificationPushService.cs`

Abstracts SignalR push for notifications. Implemented in Web.

```csharp
public interface INotificationPushService
{
    Task PushAsync(int recipientUserId, NotificationDto notification);
    Task PushUnreadCountAsync(int recipientUserId, int newCount);
}
```

---

## SECTION 6 — APPLICATION LAYER: DTOs

Add to `MusicApp.Application/DTOs/`. Do not modify existing files.

### 6.1 `NotificationDto`

```csharp
public record NotificationDto(
    int       Id,
    string    Tipo,
    string    Titolo,
    string?   Corpo,
    string?   TargetType,
    int?      TargetId,
    bool      IsRead,
    bool      IsArchived,
    DateTime  CreatedAt,
    DateTime? ReadAt
);
```

### 6.2 `NotificationListResponse`

```csharp
public record NotificationListResponse(
    IReadOnlyList<NotificationDto> Items,
    int TotalCount,
    int Page,
    int PageSize
);
```

### 6.3 `UnreadCountResponse`

```csharp
public record UnreadCountResponse(int Count);
```

### 6.4 `NotificationQuery` (query string)

```csharp
public record NotificationQuery(
    int Page     = 1,
    int PageSize = 20
);
```

---

## SECTION 7 — APPLICATION LAYER: USE-CASE HANDLERS (REST endpoints)

All handlers live in `MusicApp.Application/UseCases/Notifications/`.

### 7.1 `GetMyNotificationsHandler`

Dependencies: `INotificationRepository`
Accepts: `int userId`, `NotificationQuery query`

Logic:
1. Clamp `query.PageSize` to max 50.
2. Call `GetPagedAsync(userId, query.Page, clamped)`.
3. Map to `NotificationDto[]`. Wrap in `NotificationListResponse`.
4. Return `Result.Ok(response)`.

### 7.2 `MarkNotificationReadHandler`

Dependencies: `INotificationRepository`
Accepts: `int userId`, `int notificationId`

Logic:
1. Load notification. If null OR `notification.UserId != userId` → 404.
2. If `notification.IsRead` → `Result.Ok(true)` (idempotent).
3. Call `MarkReadAsync(notificationId, DateTime.UtcNow)`.
4. Return `Result.Ok(true)`.

### 7.3 `MarkAllNotificationsReadHandler`

Dependencies: `INotificationRepository`
Accepts: `int userId`

Logic:
1. Call `MarkAllReadAsync(userId, DateTime.UtcNow)`.
2. Return `Result.Ok(true)`.

### 7.4 `ArchiveNotificationHandler`

Dependencies: `INotificationRepository`
Accepts: `int userId`, `int notificationId`

Logic:
1. Load notification. If null OR `notification.UserId != userId` → 404.
2. If `notification.IsArchived` → `Result.Ok(true)` (idempotent).
3. Call `ArchiveAsync(notificationId, DateTime.UtcNow)`.
4. Return `Result.Ok(true)`.

### 7.5 `GetUnreadCountHandler`

Dependencies: `INotificationRepository`
Accepts: `int userId`

Logic:
1. Call `GetUnreadCountAsync(userId)`.
2. Return `Result.Ok(new UnreadCountResponse(count))`.

---

## SECTION 8 — INFRASTRUCTURE LAYER: `NotificationService`

File: `MusicApp.Infrastructure/Services/NotificationService.cs`

Implements `INotificationService`. Injects `INotificationRepository` and
`INotificationPushService`.

### 8.1 `SendAsync` (core method)

All other dispatch methods call this internally after composing the
notification content.

```csharp
public async Task SendAsync(
    int     recipientUserId,
    string  tipo,
    string  titolo,
    string? corpo      = null,
    string? targetType = null,
    int?    targetId   = null)
{
    var notification = await _repo.CreateAsync(new Notification
    {
        UserId     = recipientUserId,
        Tipo       = tipo,
        Titolo     = titolo,
        Corpo      = corpo,
        TargetType = targetType,
        TargetId   = targetId,
        IsRead     = false,
        IsArchived = false,
        CreatedAt  = DateTime.UtcNow
    });

    var dto = MapToDto(notification);

    // Fire-and-forget real-time push
    _ = _pushService.PushAsync(recipientUserId, dto);

    // Also update the unread count badge
    var count = await _repo.GetUnreadCountAsync(recipientUserId);
    _ = _pushService.PushUnreadCountAsync(recipientUserId, count);
}
```

### 8.2 Booking dispatchers

```csharp
public Task SendLezionePropostaAsync(
    LessonBooking booking, string studentNickname)
{
    var dataOra = booking.Slot.DataOraInizio.ToString("dd/MM/yyyy HH:mm");
    return SendAsync(
        recipientUserId : booking.TeacherId,
        tipo            : NotificationTypes.LezionePropostaInsegnante,
        titolo          : "Nuova richiesta di lezione",
        corpo           : $"{studentNickname} ha richiesto una lezione per il {dataOra}.",
        targetType      : "lesson_booking",
        targetId        : booking.Id);
}

public Task SendLezioneConfermataAsync(
    LessonBooking booking, string teacherNickname)
{
    var dataOra = booking.Slot.DataOraInizio.ToString("dd/MM/yyyy HH:mm");
    return SendAsync(
        recipientUserId : booking.StudentId,
        tipo            : NotificationTypes.LezioneConfermata,
        titolo          : "Lezione confermata",
        corpo           : $"La tua lezione del {dataOra} con {teacherNickname} è stata confermata.",
        targetType      : "lesson_booking",
        targetId        : booking.Id);
}

public Task SendLezioneCancellataAsync(
    LessonBooking booking, int cancellerUserId)
{
    // Notify the OTHER party
    int recipientId = cancellerUserId == booking.StudentId
        ? booking.TeacherId
        : booking.StudentId;

    var dataOra = booking.Slot.DataOraInizio.ToString("dd/MM/yyyy HH:mm");
    return SendAsync(
        recipientUserId : recipientId,
        tipo            : NotificationTypes.LezioneCancellata,
        titolo          : "Lezione cancellata",
        corpo           : $"La lezione del {dataOra} è stata cancellata.",
        targetType      : "lesson_booking",
        targetId        : booking.Id);
}

public Task SendLezioneCompletataAsync(
    LessonBooking booking, string teacherNickname)
{
    var dataOra = booking.Slot.DataOraInizio.ToString("dd/MM/yyyy HH:mm");
    return SendAsync(
        recipientUserId : booking.StudentId,
        tipo            : NotificationTypes.LezioneCompletata,
        titolo          : "Lezione completata — lascia una valutazione",
        corpo           : $"La lezione del {dataOra} con {teacherNickname} è stata completata. "
                        + "Hai 48 ore per lasciare un feedback.",
        targetType      : "lesson_booking",
        targetId        : booking.Id);
}
```

Note: `booking.Slot` must be loaded (include navigation) by the calling
handler before passing the booking to the dispatcher. See Section 9.

### 8.3 Comment dispatchers

```csharp
public Task SendCommentoRispostaAsync(
    Comment reply, string authorNickname, int parentCommentAuthorId)
{
    // Self-notification suppression (domain rule 4.3)
    if (reply.UserId == parentCommentAuthorId)
        return Task.CompletedTask;

    var preview = TruncatePreview(reply.Contenuto, 80);
    return SendAsync(
        recipientUserId : parentCommentAuthorId,
        tipo            : NotificationTypes.CommentiRisposta,
        titolo          : $"{authorNickname} ha risposto al tuo commento",
        corpo           : preview,
        targetType      : "comment",
        targetId        : reply.Id);
}

public Task SendPostRispostaAsync(
    Comment comment, string authorNickname, int postAuthorId)
{
    if (comment.UserId == postAuthorId)
        return Task.CompletedTask;

    var preview = TruncatePreview(comment.Contenuto, 80);
    return SendAsync(
        recipientUserId : postAuthorId,
        tipo            : NotificationTypes.PostRisposta,
        titolo          : $"{authorNickname} ha commentato il tuo post",
        corpo           : preview,
        targetType      : "post",
        targetId        : comment.PostId);
}
```

### 8.4 Exercise dispatchers

```csharp
public Task SendLivelloSbloccatoAsync(
    int userId, string livelloNome, string esercizioNome, int livelloId)
    => SendAsync(
        recipientUserId : userId,
        tipo            : NotificationTypes.LivelloSbloccato,
        titolo          : "Nuovo livello sbloccato!",
        corpo           : $"Hai sbloccato «{livelloNome}» in {esercizioNome}.",
        targetType      : "level",
        targetId        : livelloId);

public Task SendRecordBattuoAsync(
    int userId, string esercizioNome, int punteggio)
    => SendAsync(
        recipientUserId : userId,
        tipo            : NotificationTypes.RecordBattuto,
        titolo          : "Nuovo record personale!",
        corpo           : $"Hai battuto il tuo record in {esercizioNome} con {punteggio} punti.",
        targetType      : null,
        targetId        : null);
```

### 8.5 Message dispatcher

```csharp
public Task SendMessaggioRicevutoAsync(
    int recipientUserId, string senderNickname,
    string contenutoPreview, int chatId)
{
    var preview = TruncatePreview(contenutoPreview, 80);
    return SendAsync(
        recipientUserId : recipientUserId,
        tipo            : NotificationTypes.MessaggioRicevuto,
        titolo          : $"Nuovo messaggio da {senderNickname}",
        corpo           : preview,
        targetType      : "chat",
        targetId        : chatId);
}
```

### 8.6 Expiry dispatchers

```csharp
public Task SendBundleInScadenzaAsync(
    int userId, string bundleNome, int lezioniRimanenti,
    DateOnly dataScadenza, int bundlePurchaseId)
    => SendAsync(
        recipientUserId : userId,
        tipo            : NotificationTypes.BundleInScadenza,
        titolo          : "Il tuo bundle sta per scadere",
        corpo           : $"Il bundle «{bundleNome}» scade il {dataScadenza:dd/MM/yyyy}. "
                        + $"Hai ancora {lezioniRimanenti} lezioni disponibili.",
        targetType      : "lesson_bundle_purchase",
        targetId        : bundlePurchaseId);

public Task SendAbbonamentoInScadenzaAsync(
    int userId, DateOnly dataFine, int subscriptionId)
    => SendAsync(
        recipientUserId : userId,
        tipo            : NotificationTypes.AbbonamentoInScadenza,
        titolo          : "Il tuo piano Pro sta per scadere",
        corpo           : $"Il tuo abbonamento Pro scade il {dataFine:dd/MM/yyyy}. "
                        + "Rinnova per continuare ad accedere a tutti i vantaggi.",
        targetType      : "subscription",
        targetId        : subscriptionId);
```

### 8.7 Moderation dispatcher

```csharp
public Task SendModerazioneRicevutaAsync(
    int targetUserId, string tipoContenuto, string motivazione)
    => SendAsync(
        recipientUserId : targetUserId,
        tipo            : NotificationTypes.ModerazioneRicevuta,
        titolo          : "Un tuo contenuto è stato rimosso",
        corpo           : $"Un tuo {tipoContenuto} è stato rimosso dall'amministrazione. "
                        + $"Motivo: {motivazione}.",
        targetType      : null,
        targetId        : null);
```

### 8.8 `TruncatePreview` private helper

```csharp
private static string TruncatePreview(string text, int maxLength)
    => text.Length <= maxLength
        ? text
        : text[..maxLength] + "…";
```

---

## SECTION 9 — INFRASTRUCTURE LAYER: `NotificationRepository`

File: `MusicApp.Infrastructure/Repositories/NotificationRepository.cs`

`GetPagedAsync`:
```csharp
var query = context.Notifications
    .Where(n => n.UserId == userId && !n.IsArchived)
    .OrderByDescending(n => n.CreatedAt);

var total = await query.CountAsync();
var items = await query
    .Skip((page - 1) * pageSize)
    .Take(pageSize)
    .AsNoTracking()
    .ToListAsync();

return (items, total);
```

`GetUnreadCountAsync`:
```csharp
context.Notifications
    .CountAsync(n =>
        n.UserId == userId &&
        !n.IsRead &&
        !n.IsArchived)
```

`MarkReadAsync`:
```csharp
await context.Notifications
    .Where(n => n.Id == notificationId)
    .ExecuteUpdateAsync(s => s
        .SetProperty(n => n.IsRead,  true)
        .SetProperty(n => n.ReadAt,  readAt));
```

`MarkAllReadAsync`:
```csharp
await context.Notifications
    .Where(n =>
        n.UserId == userId &&
        !n.IsRead &&
        !n.IsArchived)
    .ExecuteUpdateAsync(s => s
        .SetProperty(n => n.IsRead, true)
        .SetProperty(n => n.ReadAt, readAt));
```

`ArchiveAsync`:
```csharp
await context.Notifications
    .Where(n => n.Id == notificationId)
    .ExecuteUpdateAsync(s => s
        .SetProperty(n => n.IsArchived, true)
        .SetProperty(n => n.IsRead,     true)
        .SetProperty(n => n.ReadAt,     n.ReadAt ?? archivedAt));
```

The `ReadAt ?? archivedAt` expression preserves an existing `ReadAt`
timestamp if already read, otherwise sets it to the archive timestamp.
Note: EF Core `ExecuteUpdateAsync` supports this conditional expression.

`CreateAsync`: standard add + `SaveChangesAsync` + return entity.

---

## SECTION 10 — WEB LAYER: SIGNALR

### 10.1 `NotificationHub`

File: `MusicApp.Web/Hubs/NotificationHub.cs`

Simpler than `ChatHub` — no client-to-server methods beyond connection.
Its sole purpose is grouping connections by user for server-to-client push.

```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MusicApp.Web.Hubs;

[Authorize]
public class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var sub = Context.User?.FindFirst("sub")?.Value;
        if (sub != null && int.TryParse(sub, out var userId))
            await Groups.AddToGroupAsync(
                Context.ConnectionId, $"notif_user_{userId}");

        await base.OnConnectedAsync();
    }
}
```

Group name prefix `"notif_user_"` is distinct from `"user_"` used in
`ChatHub` to avoid any cross-hub group name collision, even though each
hub manages its own group namespace independently.

### 10.2 `SignalRNotificationPushService`

File: `MusicApp.Web/Services/SignalRNotificationPushService.cs`

```csharp
using Microsoft.AspNetCore.SignalR;
using MusicApp.Application.DTOs;
using MusicApp.Application.Interfaces;
using MusicApp.Web.Hubs;

namespace MusicApp.Web.Services;

public class SignalRNotificationPushService : INotificationPushService
{
    private readonly IHubContext<NotificationHub> _hub;

    public SignalRNotificationPushService(IHubContext<NotificationHub> hub)
        => _hub = hub;

    public Task PushAsync(int recipientUserId, NotificationDto notification)
        => _hub.Clients
               .Group($"notif_user_{recipientUserId}")
               .SendAsync("ReceiveNotification", notification);

    public Task PushUnreadCountAsync(int recipientUserId, int newCount)
        => _hub.Clients
               .Group($"notif_user_{recipientUserId}")
               .SendAsync("UnreadCountUpdated", newCount);
}
```

---

## SECTION 11 — WEB LAYER: CONTROLLER

### 11.1 `NotificationsController`

File: `MusicApp.Web/Controllers/NotificationsController.cs`
Route prefix: `/api/notifications`

All endpoints require `[Authorize]` (default policy).

ROUTING NOTE: `POST /api/notifications/read-all` uses the literal segment
`"read-all"`. The route `POST /api/notifications/{id:int}/read` uses `{id:int}`.
Because `"read-all"` is not an integer, `{id:int}` will never match it.
Using the integer constraint is mandatory on `{id:int}` routes to prevent
ASP.NET from treating `"read-all"` as a candidate for the id parameter.

---

#### `GET /api/notifications` — `[Authorize]`

Query string bound to `NotificationQuery`.

1. Extract `userId`.
2. Clamp `query.PageSize` to max 50.
3. Call `GetMyNotificationsHandler(userId, query)`.
4. Return `200 OK` with `NotificationListResponse`.

---

#### `POST /api/notifications/{id:int}/read` — `[Authorize]`

1. Extract `userId`.
2. Call `MarkNotificationReadHandler(userId, id)`.
3. On failure: `NOTIFICATION_NOT_FOUND` → 404.
4. Return `204 No Content`.

---

#### `POST /api/notifications/read-all` — `[Authorize]`

1. Extract `userId`.
2. Call `MarkAllNotificationsReadHandler(userId)`.
3. Return `204 No Content`.

---

#### `POST /api/notifications/{id:int}/archive` — `[Authorize]`

1. Extract `userId`.
2. Call `ArchiveNotificationHandler(userId, id)`.
3. On failure: `NOTIFICATION_NOT_FOUND` → 404.
4. Return `204 No Content`.

---

#### `GET /api/notifications/unread-count` — `[Authorize]`

ROUTING NOTE: `"unread-count"` is a literal segment and must be declared
before any `{id:int}` routes in the controller to avoid ambiguity. Use
`[HttpGet("unread-count")]` explicitly.

1. Extract `userId`.
2. Call `GetUnreadCountHandler(userId)`.
3. Return `200 OK` with `UnreadCountResponse`.

---

## SECTION 12 — RETROACTIVE INJECTION INTO EXISTING HANDLERS

This section specifies exactly which files from previous phases must be
modified and precisely what changes to make. Modify only the listed files.
Do not alter any other logic in these handlers.

### 12.1 `SaveAttemptHandler` (Phase 2)
File: `MusicApp.Application/UseCases/Exercises/SaveAttemptHandler.cs`

**Change 1 — Add constructor parameter:**
```csharp
private readonly INotificationService _notificationService;

public SaveAttemptHandler(
    /* ... existing parameters ... */,
    INotificationService notificationService)
{
    /* ... existing assignments ... */
    _notificationService = notificationService;
}
```

**Change 2 — After Step 5 (best score upsert), if `isNewRecord == true`,
add immediately after setting `isNewRecord = true`:**
```csharp
if (isNewRecord)
{
    _ = _notificationService.SendRecordBattuoAsync(
        userId,
        exerciseType.Nome,
        attempt.Punteggio);
}
```

**Change 3 — After Step 6, inside the `if (nextLevel != null)` block
after `livelloSbloccato` is set, add:**
```csharp
if (livelloSbloccato != null)
{
    _ = _notificationService.SendLivelloSbloccatoAsync(
        userId,
        nextLevel.Nome,
        exerciseType.Nome,
        nextLevel.Id);
}
```

Both dispatch calls are fire-and-forget (prefix with `_ =`). They must
not be awaited — do not block the attempt save response on notification
delivery.

### 12.2 `CreateCommentHandler` (Phase 3)
File: `MusicApp.Application/UseCases/Forum/CreateCommentHandler.cs`

**Change 1 — Add constructor parameter** `INotificationService notificationService`.

**Change 2 — After Step 3 (comment created and persisted), add:**

```csharp
// Retrieve the commenter's nickname for notification text
var commenter = await _userRepo.GetByIdAsync(userId);
var nickname  = commenter?.Nickname ?? "Utente";

// Notify post author of new comment (post_risposta)
// Note: post is already loaded in Step 1
_ = _notificationService.SendPostRispostaAsync(
    comment, nickname, post.UserId);

// Notify parent comment author of reply (commento_risposta), if applicable
if (request.ParentCommentId.HasValue)
{
    var parentComment = await _commentRepo
        .GetByIdAsync(request.ParentCommentId.Value);
    if (parentComment != null)
    {
        _ = _notificationService.SendCommentoRispostaAsync(
            comment, nickname, parentComment.UserId);
    }
}
```

Note: `CreateCommentHandler` already injects `IPostRepository` and
`ICommentRepository` from Phase 3 — use those. Add `IUserRepository` as
a new dependency if not already present.

Self-notification suppression for the post-author case: if the commenter
IS the post author (they commented on their own post), `SendPostRispostaAsync`
internally suppresses the notification (domain rule 4.3 — implemented in
`NotificationService.SendPostRispostaAsync`). No guard needed here.

### 12.3 `CreateBookingHandler` (Phase 4)
File: `MusicApp.Application/UseCases/Bookings/CreateBookingHandler.cs`

**Change 1 — Add constructor parameter** `INotificationService notificationService`.

**Change 2 — After Step 8 (booking returned), before the return statement:**

```csharp
// Load teacher nickname for the notification
var teacher = await _userRepo.GetByIdAsync(slot.TeacherId);
var student = await _userRepo.GetByIdAsync(studentId);

_ = _notificationService.SendLezionePropostaAsync(
    booking,
    student?.Nickname ?? "Studente");
```

Note: `CreateBookingHandler` does not currently inject `IUserRepository`.
Add it as a new constructor dependency. The booking entity at this point
has `Slot` already loaded from Step 1.

### 12.4 `ConfirmBookingHandler` (Phase 4)
File: `MusicApp.Application/UseCases/Bookings/ConfirmBookingHandler.cs`

**Change 1 — Add constructor parameter** `INotificationService notificationService`.

Add `ILessonBookingRepository` already has the booking; add `IUserRepository`.

**Change 2 — After the booking is persisted (step 3), before the return:**

```csharp
// Reload with Slot for the date in the notification body
var teacher = await _userRepo.GetByIdAsync(booking.TeacherId);
_ = _notificationService.SendLezioneConfermataAsync(
    booking,
    teacher?.Nickname ?? "Insegnante");
```

The booking loaded in step 1 includes `Slot` (required for `DataOraInizio`
in the notification body). If `GetByIdAsync` in the repository does not
include `Slot`, update the query to `.Include(b => b.Slot)`.

### 12.5 `CancelBookingHandler` (Phase 4)
File: `MusicApp.Application/UseCases/Bookings/CancelBookingHandler.cs`

**Change 1 — Add constructor parameter** `INotificationService notificationService`.

**Change 2 — After the booking is persisted (step 6), before the return:**

```csharp
_ = _notificationService.SendLezioneCancellataAsync(
    booking,
    cancellerId);
```

`cancellerId` is already a parameter of this handler's `HandleAsync` method
(added in Phase 4 to track who cancelled). `booking.Slot` is already loaded
(Phase 4 loads Slot for slot restoration).

### 12.6 `CompleteBookingHandler` (Phase 4)
File: `MusicApp.Application/UseCases/Bookings/CompleteBookingHandler.cs`

**Change 1 — Add constructor parameter** `INotificationService notificationService`.
Add `IUserRepository` if not already present.

**Change 2 — After booking is persisted, before return:**

```csharp
var teacher = await _userRepo.GetByIdAsync(booking.TeacherId);
_ = _notificationService.SendLezioneCompletataAsync(
    booking,
    teacher?.Nickname ?? "Insegnante");
```

Ensure `booking.Slot` is loaded (`.Include(b => b.Slot)` in the repository
query). If not, update `ILessonBookingRepository.GetByIdAsync` to include it.

### 12.7 `SendMessageHandler` (Phase 6)
File: `MusicApp.Application/UseCases/Chat/SendMessageHandler.cs`

**Change 1 — Add constructor parameter** `INotificationService notificationService`.

**Change 2 — In Step 6 (after the existing `IChatNotificationService` call),
add a second fire-and-forget call for the persistent notification:**

```csharp
// Existing real-time chat push (Phase 6 — do not modify):
_ = notificationService.NotifyNewMessageAsync(recipientId, dto);

// New: persistent notification dispatch (Phase 7):
_ = _notificationService.SendMessaggioRicevutoAsync(
    recipientId,
    sender!.Nickname,
    message.Contenuto,
    chat.Id);
```

Both `_chatNotificationService` (Phase 6) and `_notificationService` (Phase 7)
are active simultaneously. They serve different purposes:
- `IChatNotificationService.NotifyNewMessageAsync` pushes to `ChatHub`
  → triggers the chat UI to display the new bubble in real time.
- `INotificationService.SendMessaggioRicevutoAsync` saves to DB AND pushes
  to `NotificationHub` → increments the notification bell badge.

---

## SECTION 13 — DI REGISTRATION UPDATES

### Program.cs additions

```csharp
// Phase 7 — Notification hub
app.MapHub<NotificationHub>("/hubs/notifications");
```

Configure JWT query-string extraction for the new hub (append inside the
existing `OnMessageReceived` block established in Phase 6):

```csharp
options.Events = new JwtBearerEvents
{
    OnMessageReceived = context =>
    {
        var accessToken = context.Request.Query["access_token"];
        var path        = context.HttpContext.Request.Path;

        if (!string.IsNullOrEmpty(accessToken)
            && (path.StartsWithSegments("/hubs/chat")
             || path.StartsWithSegments("/hubs/notifications")))
        {
            context.Token = accessToken;
        }

        return Task.CompletedTask;
    }
};
```

### Infrastructure DI extension (append to `AddInfrastructure`):

```csharp
services.AddScoped<INotificationRepository, NotificationRepository>();
services.AddScoped<INotificationService, NotificationService>();
```

### Web-layer registrations (in `Program.cs` directly):

```csharp
builder.Services.AddScoped<INotificationPushService,
                            SignalRNotificationPushService>();
```

### Application DI extension (append to `AddApplication`):

```csharp
services.AddScoped<GetMyNotificationsHandler>();
services.AddScoped<MarkNotificationReadHandler>();
services.AddScoped<MarkAllNotificationsReadHandler>();
services.AddScoped<ArchiveNotificationHandler>();
services.AddScoped<GetUnreadCountHandler>();
```

---

## SECTION 14 — SIGNALR CLIENT CONTRACT ADDENDUM

Append the following to the `SIGNALR_CONTRACT.md` file created in Phase 6:

```markdown
---

## NotificationHub

URL: /hubs/notifications
Auth: JWT passed as query parameter: ?access_token={token}

## Client → Server methods
None. This hub is server-push only.

## Server → Client events

| Event | Payload | Description |
|---|---|---|
| ReceiveNotification | NotificationDto | A new notification was created |
| UnreadCountUpdated  | count: number   | Updated unread notification count |

## NotificationDto shape
{
  id: number,
  tipo: string,
  titolo: string,
  corpo: string | null,
  targetType: string | null,
  targetId: number | null,
  isRead: boolean,
  isArchived: boolean,
  createdAt: string (ISO 8601),
  readAt: string | null (ISO 8601)
}
```

---

## SECTION 15 — VALIDATION CHECKLIST

Before declaring Phase 7 complete, verify every item:

- [ ] `dotnet build` passes with 0 errors across all 4 projects
- [ ] `GET /api/notifications` without JWT returns 401
- [ ] `GET /api/notifications` returns only `is_archived = false` rows
- [ ] `GET /api/notifications` returns items ordered by `CreatedAt` descending
- [ ] `GET /api/notifications?page=2&pageSize=5` returns correct slice and TotalCount
- [ ] `GET /api/notifications/unread-count` returns 0 for a new user
- [ ] `POST /api/notifications/{id}/read` for a notification belonging to
      another user returns 404
- [ ] `POST /api/notifications/{id}/read` called twice returns 204 both times
      (idempotent — no error on second call)
- [ ] After `POST /api/notifications/{id}/read`, `is_read = true` and
      `read_at` is set in DB
- [ ] `POST /api/notifications/read-all` sets all unread non-archived
      notifications to is_read=true for the user
- [ ] `POST /api/notifications/{id}/archive` sets `is_archived = true` and
      `is_read = true` in DB
- [ ] After archiving, the notification no longer appears in
      `GET /api/notifications`
- [ ] After archiving, the notification no longer counts in `unread-count`
- [ ] `POST /api/notifications/{id}/archive` called twice returns 204
      (idempotent)
- [ ] `POST /api/notifications/read-all` route does NOT conflict with
      `POST /api/notifications/{id:int}/read` (verify routing table)
- [ ] `GET /api/notifications/unread-count` route does NOT conflict with
      `GET /api/notifications` or parameterized routes
- [ ] Creating a booking triggers a `lezione_proposta` notification for the
      teacher in the DB
- [ ] Confirming a booking triggers a `lezione_confermata` notification for
      the student
- [ ] Cancelling a booking triggers a `lezione_cancellata` notification for
      the OTHER participant (not the canceller)
- [ ] Completing a booking triggers a `lezione_completata` notification for
      the student
- [ ] Sending a chat message creates a `messaggio_ricevuto` notification
      row in the DB for the recipient
- [ ] Commenting on someone else's post creates a `post_risposta`
      notification for the post author
- [ ] Commenting on your OWN post does NOT create a `post_risposta`
      notification (self-suppression)
- [ ] Replying to someone else's comment creates a `commento_risposta`
      notification for the parent comment author
- [ ] Replying to your OWN comment does NOT create a `commento_risposta`
      notification
- [ ] A new best score creates a `record_battuto` notification for the user
- [ ] Unlocking a new level creates a `livello_sbloccato` notification
- [ ] Notification content matches the specification in Section 3 exactly
- [ ] `NotificationHub` at `/hubs/notifications` accepts JWT via
      `?access_token=` query parameter
- [ ] Connecting to `NotificationHub` adds the connection to
      `"notif_user_{userId}"` group
- [ ] `SignalRNotificationPushService` sends `ReceiveNotification` to
      `"notif_user_{recipientId}"` group
- [ ] `SignalRNotificationPushService` sends `UnreadCountUpdated` after
      every new notification is created
- [ ] `bundle_in_scadenza` and `abbonamento_in_scadenza` dispatch methods
      exist in `INotificationService` and `NotificationService` with a
      `// TODO` comment at the invocation site in Program.cs

---

## SECTION 16 — OUT OF SCOPE FOR THIS PHASE

Do NOT implement any of the following:

- Background job or `IHostedService` for `bundle_in_scadenza` and
  `abbonamento_in_scadenza` — invocation site is a TODO comment only;
  the background service is Phase 9
- `moderazione_ricevuta` invocation site — the dispatch method exists in
  `INotificationService` but it is called from Phase 8 admin handlers,
  which are not yet implemented
- Notification preferences or opt-out per type — not planned for this app
- Email or SMS notification delivery — in-app only
- Notification grouping or aggregation (e.g., "3 new replies") — not planned
- Push notification to mobile devices (FCM, APNs) — not planned
- Admin viewing of other users' notifications — admin reads notification
  data via the moderation dashboard (Phase 8), not via this endpoint
- Any Razor Page PageModel changes