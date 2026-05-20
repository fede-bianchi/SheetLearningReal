# SYSTEM PROMPT — Phase 8: Admin Dashboard & Moderation
# Music Learning App

You are a senior .NET backend engineer continuing work on a solution built
across Phases 0–7. All previous phases are complete.

Your scope in this phase:
- Application layer: `IModerationLogRepository`, `IAdminStatsRepository`
  interfaces; extensions to `IUserRepository`, `ILessonRatingRepository`,
  `ILessonBundleRepository`, `ITeacherProfileRepository`; 18 use-case
  handlers; DTOs and validators; retroactive notification dispatch in 2
  handlers; `ModerationActions` constant class
- Infrastructure layer: `ModerationLogRepository`, `AdminStatsRepository`
  implementations; updates to existing repositories
- Web layer: 5 admin controllers all gated by `IsAdmin` policy; `IsAdmin`
  policy registration; teacher profile auto-creation side-effect on role change

No frontend. Backend API only.

---

## SECTION 1 — PREREQUISITES & CONSTRAINTS

**Phases 0–7 outputs (already exist, do not touch unless explicitly
instructed in the retroactive sections):**
- All 22 EF Core entities including `ModerationLog`, `LessonRating`
- All Phase 1–7 interfaces, handlers, DTOs, controllers, SignalR hubs
- `IUserRepository` (Phase 1), `ISessionRepository` (Phase 1)
- `ITeacherProfileRepository` (Phase 4) with `CreateAsync`
- `ILessonBundleRepository` (Phase 4) with `GetActiveAsync`, `GetByIdAsync`
- `ILessonRatingRepository` (Phase 4) with `GetByBookingAsync`, `CreateAsync`
- `INotificationService` (Phase 7) with all dispatch methods
- `IPostRepository.SoftDeleteAsync`, `ICommentRepository.SoftDeleteAsync`
- `NotificationTypes` and `ModerationLog` entity

**New ErrorCodes to append** to `ErrorCodes` static class:

```csharp
// Phase 8
public const string AdminCannotTargetSelf   = "ADMIN_CANNOT_TARGET_SELF";
public const string UserAlreadyBanned       = "USER_ALREADY_BANNED";
public const string UserNotBanned           = "USER_NOT_BANNED";
public const string InvalidRole             = "INVALID_ROLE";
public const string RoleNotFound            = "ROLE_NOT_FOUND";
public const string AdminCannotChangeOwnRole = "ADMIN_CANNOT_CHANGE_OWN_ROLE";
public const string InvalidDateRange        = "INVALID_DATE_RANGE";
```

---

## SECTION 2 — MODERATION ACTION CONSTANTS

File: `MusicApp.Application/Moderation/ModerationActions.cs`

```csharp
namespace MusicApp.Application.Moderation;

public static class ModerationActions
{
    public const string BanUser       = "ban_user";
    public const string UnbanUser     = "unban_user";
    public const string WarnUser      = "warn_user";
    public const string DeleteUser    = "delete_user";
    public const string ChangeRole    = "change_role";
    public const string DeletePost    = "delete_post";
    public const string DeleteComment = "delete_comment";
}
```

---

## SECTION 3 — DOMAIN RULES

### 3.1 IsAdmin policy scope

Every endpoint in this phase requires `role = "Admin"` AND `is_active = "True"`.
A banned Admin cannot access admin endpoints. All 5 controllers carry
`[Authorize(Policy = "IsAdmin")]` at the class level — no per-action
attribute needed.

### 3.2 Admin self-targeting guards

An admin cannot perform the following actions on their own account:
- Ban themselves (`ADMIN_CANNOT_TARGET_SELF`)
- Delete themselves via `/api/admin/users/{id}` — use `DELETE /api/users/me`
  with `CanDeleteOwnAccount` instead (which already blocks Admins)
- Change their own role (`ADMIN_CANNOT_CHANGE_OWN_ROLE`)

An admin CAN warn themselves (unusual but not dangerous) and unban
themselves if somehow banned (recovery scenario).

### 3.3 Moderation log invariants

Every state-changing admin action on users or content MUST create a
`ModerationLog` row as part of the same operation. The log is append-only
(`created_at` only, no `updated_at`). Log creation and the main action
share the same EF Core scope (single `SaveChangesAsync`).

Actions that require a `motivazione` (non-empty): `ban_user`, `delete_user`,
`warn_user`, `delete_post`, `delete_comment`. The `motivazione` field is
validated in the FluentValidation validator.

Actions that do NOT require `motivazione`: `unban_user`, `change_role`.
However, both have a `ModerationActionRequest` or `ChangeRoleRequest` body
— `motivazione` in these cases is optional (nullable in the request DTO).

### 3.4 Ban side effects

When banning a user:
1. Set `user.is_active = false`
2. Revoke all sessions: `ISessionRepository.DeleteAllForUserAsync(userId)`
3. Log action in `moderation_logs`
4. Send `moderazione_ricevuta` notification (via `INotificationService`)

The user's existing JWT tokens will fail `is_active = "True"` claim check
within 15 minutes (existing tokens remain signature-valid until natural
expiry). Session revocation ensures the user cannot refresh their token.

### 3.5 Role change side effects

When changing a user's role to `"Insegnante"`:
- Check if a `TeacherProfile` already exists for that user
- If not: create a default `TeacherProfile` with `VisibileA = "tutti"`,
  `Bio = null`, `Specializzazioni = null`

When changing a user's role AWAY from `"Insegnante"`:
- Do NOT delete the `TeacherProfile` — preserve it for potential
  role reinstatement. The teacher's visibility `"nessuno"` is NOT
  automatically set — this is a manual admin decision.

### 3.6 Content deletion audit trail

When deleting a post via `/api/admin/posts/{id}`:
- Soft-delete the post (same as user-initiated soft delete from Phase 3)
- Copy `post.Contenuto` into `moderation_log.contenuto_rimosso` at the
  moment of deletion

When deleting a comment via `/api/admin/comments/{id}`:
- Soft-delete the comment
- Copy `comment.Contenuto` into `moderation_log.contenuto_rimosso`

The `contenuto_rimosso` field is the ORIGINAL content before soft-delete
redaction. Load the entity first, copy the text, THEN soft-delete.

### 3.7 AdminUserQuery filters

`GET /api/admin/users` supports optional filters, all combinable:
- `FiltroRuolo`: filter by `role.nome` (exact match)
- `FiltroAttivo`: `true` = only active; `false` = only banned; `null` = all
- `FiltroPiano`: filter by `plan.nome` (exact match)
- `SearchQuery`: case-insensitive LIKE match on `nickname` OR `email`
- `Page` / `PageSize` (default 20, max 50)

Results ordered: `CreatedAt` descending.

### 3.8 Rating distribution calculation

`TeacherRatingStatsDto.Distribuzione` is a `Dictionary<int, decimal>` where:
- Keys: 1, 2, 3
- Values: percentage of total ratings (0.00 to 1.00, 2 decimal places)
- All three keys are always present, even if count is 0 (value = 0.00)

`MediaPonderata` = `(count1 * 1 + count2 * 2 + count3 * 3) / totalCount`
rounded to 2 decimal places. If `totalCount == 0`, return 0.00.

### 3.9 Revenue stats date range

`DateRangeQuery.Dal` and `DateRangeQuery.Al` are inclusive bounds.
`Dal` must be ≤ `Al`. If `Al` is not provided, default to today.
If `Dal` is not provided, default to 30 days before `Al`.

Revenue is computed only from `Payment` rows where `stato = "completed"`.
Pending, failed, and refunded payments are counted separately but do NOT
contribute to `TotaleEntrate`.

### 3.10 Bundle toggle semantics

`PATCH /api/admin/lesson-bundles/{id}/toggle` flips `is_active`:
- If currently `true` → set to `false`
- If currently `false` → set to `true`
This is idempotent from a state-machine perspective — calling it twice
returns to the original state.

---

## SECTION 4 — POLICY REGISTRATION

Add inside the existing `AddAuthorization` options lambda in `Program.cs`.
Do not touch other policies:

```csharp
// Phase 8 — IsAdmin
options.AddPolicy("IsAdmin", policy =>
    policy.RequireAuthenticatedUser()
          .RequireClaim("is_active", "True")
          .RequireClaim("role", "Admin"));
```

---

## SECTION 5 — INTERFACE EXTENSIONS (existing interfaces)

Append the following methods to existing interfaces. Do not replace or
remove any existing method signatures.

### 5.1 `IUserRepository` additions

```csharp
// Paginated admin user list with filters
Task<(IReadOnlyList<User> Users, int TotalCount)> GetAdminPagedAsync(
    string? filtroRuolo,
    bool?   filtroAttivo,
    string? filtroPiano,
    string? searchQuery,
    int     page,
    int     pageSize);

// Full user detail including Role and Plan navigations
Task<User?> GetByIdWithDetailsAsync(int id);
```

### 5.2 `ILessonRatingRepository` additions

```csharp
// All ratings where teacher_id == teacherId
Task<IReadOnlyList<LessonRating>> GetByTeacherAsync(int teacherId);
```

### 5.3 `ILessonBundleRepository` additions

```csharp
// All bundles (active AND inactive) for admin view
Task<IReadOnlyList<LessonBundle>> GetAllAsync();

Task<LessonBundle> CreateAsync(LessonBundle bundle);
Task<LessonBundle> UpdateAsync(LessonBundle bundle);
Task<LessonBundle> UpdateIsActiveAsync(int bundleId, bool isActive);
```

### 5.4 `ITeacherProfileRepository` additions

```csharp
// All teacher profiles with User navigation, for admin list
Task<IReadOnlyList<TeacherProfile>> GetAllWithUserAsync();
```

---

## SECTION 6 — NEW INTERFACES

### 6.1 `IModerationLogRepository`

File: `MusicApp.Application/Interfaces/IModerationLogRepository.cs`

```csharp
Task<ModerationLog> CreateAsync(ModerationLog log);

Task<(IReadOnlyList<ModerationLog> Items, int TotalCount)> GetPagedAsync(
    string?  filtroAzione,
    int?     filtroAdminId,
    DateOnly? dal,
    DateOnly? al,
    int      page,
    int      pageSize);
```

### 6.2 `IAdminStatsRepository`

File: `MusicApp.Application/Interfaces/IAdminStatsRepository.cs`

```csharp
Task<PlatformStatsDto> GetPlatformOverviewAsync();

Task<RevenueStatsDto> GetRevenueAsync(DateOnly dal, DateOnly al);
```

---

## SECTION 7 — APPLICATION LAYER: DTOs

Add to `MusicApp.Application/DTOs/`. Do not modify existing files.

### 7.1 `AdminUserDto`

```csharp
public record AdminUserDto(
    int      Id,
    string   Nome,
    string   Cognome,
    string   Nickname,
    string   Email,
    string   Ruolo,           // role.nome
    string   Piano,           // plan.nome
    bool     IsActive,
    string?  Strumento,
    string?  Descrizione,
    DateOnly DataNascita,
    DateTime CreatedAt,
    DateTime UpdatedAt
);
```

### 7.2 `AdminUserListResponse`

```csharp
public record AdminUserListResponse(
    IReadOnlyList<AdminUserDto> Users,
    int TotalCount,
    int Page,
    int PageSize
);
```

### 7.3 `ModerationActionRequest`

```csharp
public record ModerationActionRequest(
    string? Motivazione
);
```

### 7.4 `ChangeRoleRequest`

```csharp
public record ChangeRoleRequest(
    string NuovoRuolo   // "Admin" | "Insegnante" | "Utente Pro" | "Utente"
);
```

### 7.5 `ModerationLogDto`

```csharp
public record ModerationLogDto(
    int      Id,
    int      AdminId,
    string   AdminNickname,
    int?     TargetUserId,
    string?  TargetUserNickname,
    string   Azione,
    string?  TargetType,
    int?     TargetId,
    string   Motivazione,
    string?  ContenutoRimosso,
    DateTime CreatedAt
);
```

### 7.6 `ModerationLogListResponse`

```csharp
public record ModerationLogListResponse(
    IReadOnlyList<ModerationLogDto> Items,
    int TotalCount,
    int Page,
    int PageSize
);
```

### 7.7 `AdminTeacherDto`

```csharp
public record AdminTeacherDto(
    int      TeacherProfileId,
    int      UserId,
    string   Nickname,
    string   Nome,
    string   Cognome,
    string?  Strumento,
    string   VisibileA,
    string[] Categorie,
    int      TotalePrenotazioni,   // all-time count regardless of stato
    int      PrenotazioniCompletate,
    decimal  MediaValutazione,     // 0.00 if no ratings
    int      TotaleValutazioni
);
```

### 7.8 `TeacherRatingStatsDto`

```csharp
public record TeacherRatingStatsDto(
    int                      TeacherProfileId,
    int                      UserId,
    string                   Nickname,
    int                      TotaleValutazioni,
    Dictionary<int, decimal> Distribuzione,    // { 1: 0.20, 2: 0.30, 3: 0.50 }
    decimal                  MediaPonderata
);
```

### 7.9 `PlatformStatsDto`

```csharp
public record PlatformStatsDto(
    int     TotaleUtentiAttivi,
    int     TotaleUtentiBannati,
    int     TotaleInsegnanti,
    int     TotaleUtentiPro,
    int     TotalePost,
    int     TotaleCommenti,
    int     TotalePrenotazioni,
    int     TotaleTentativi,
    int     TotaleIscrizioniAttive,
    decimal EntrateUltimoMese     // completed payments in last 30 days
);
```

### 7.10 `RevenueStatsDto`

```csharp
public record RevenueStatsDto(
    DateOnly                  PeriodoDal,
    DateOnly                  PeriodoAl,
    decimal                   TotaleEntrate,
    Dictionary<string, decimal> EntratePerTipo,  // keyed by payment.tipo
    int                       PagamentiCompletati,
    int                       PagamentiFalliti,
    int                       PagamentiPending
);
```

### 7.11 `CreateBundleRequest`

```csharp
public record CreateBundleRequest(
    string  NomeBundle,
    int     NumeroLezioni,
    decimal Prezzo,
    decimal ScontoPercentuale = 0m,
    int?    ExpiresAfterDays  = null
);
```

### 7.12 `UpdateBundleRequest`

```csharp
public record UpdateBundleRequest(
    string  NomeBundle,
    int     NumeroLezioni,
    decimal Prezzo,
    decimal ScontoPercentuale,
    int?    ExpiresAfterDays
);
```

### 7.13 Query DTOs

```csharp
public record AdminUserQuery(
    string?  FiltroRuolo    = null,
    bool?    FiltroAttivo   = null,
    string?  FiltroPiano    = null,
    string?  SearchQuery    = null,
    int      Page           = 1,
    int      PageSize       = 20
);

public record ModerationLogQuery(
    string?   FiltroAzione  = null,
    int?      FiltroAdminId = null,
    DateOnly? Dal           = null,
    DateOnly? Al            = null,
    int       Page          = 1,
    int       PageSize      = 20
);

public record DateRangeQuery(
    DateOnly? Dal = null,
    DateOnly? Al  = null
);
```

---

## SECTION 8 — APPLICATION LAYER: VALIDATORS

### 8.1 `ModerationActionRequestValidator`

Two variants are needed — one for actions requiring `motivazione`, one for
actions where it is optional. Use a constructor flag to toggle the requirement:

```csharp
public class ModerationActionRequestValidator
    : AbstractValidator<ModerationActionRequest>
{
    public ModerationActionRequestValidator(bool motivazioneRequired)
    {
        if (motivazioneRequired)
            RuleFor(x => x.Motivazione)
                .NotEmpty()
                .MaxLength(1000);
        else
            RuleFor(x => x.Motivazione)
                .MaxLength(1000)
                .When(x => x.Motivazione != null);
    }
}
```

Register both variants manually in `AddApplication` with named validators,
or inject as `ModerationActionRequestValidator(true)` / `(false)` in the
relevant controllers via `IValidator<ModerationActionRequest>`.

Simpler alternative: define a single validator that always requires
`Motivazione` and use it for ban/delete/warn; for unban, skip body
validation entirely (no body needed — the `ModerationActionRequest` is
present for audit but motivazione is truly optional). In the controller
for unban, do not call `[FromBody]` validation — just pass `null` to the
handler.

Use the simpler alternative: `ModerationActionRequestValidator` always
validates `Motivazione` as `NotEmpty`. For unban, the controller does not
bind a request body — pass `motivazione = null` directly to the handler.

### 8.2 `ChangeRoleRequestValidator`

```csharp
RuleFor(x => x.NuovoRuolo)
    .NotEmpty()
    .Must(r => new[] { "Admin", "Insegnante", "Utente Pro", "Utente" }
               .Contains(r))
    .WithMessage("NuovoRuolo must be one of: Admin, Insegnante, Utente Pro, Utente.");
```

### 8.3 `CreateBundleRequestValidator`

| Field | Rules |
|---|---|
| `NomeBundle` | `NotEmpty`, `MaxLength(200)` |
| `NumeroLezioni` | `GreaterThan(0)` |
| `Prezzo` | `GreaterThan(0)` |
| `ScontoPercentuale` | `InclusiveBetween(0, 100)` |
| `ExpiresAfterDays` | When not null: `GreaterThan(0)` |

### 8.4 `UpdateBundleRequestValidator`

Same rules as `CreateBundleRequestValidator`.

### 8.5 `DateRangeQueryValidator`

Applied in the handler, not via FluentValidation auto-validation (it is a
query-string DTO, not a body DTO):

In `GetRevenueHandler`: if `Dal > Al` after defaults are applied, return
`Result.Fail(ErrorCodes.InvalidDateRange, "Dal must be ≤ Al.")`.

---

## SECTION 9 — APPLICATION LAYER: USE-CASE HANDLERS

All handlers live in `MusicApp.Application/UseCases/Admin/`.

### 9.1 `GetAdminUsersHandler`

Dependencies: `IUserRepository`
Accepts: `AdminUserQuery query`

Logic:
1. Clamp `query.PageSize` to max 50.
2. Call `IUserRepository.GetAdminPagedAsync(...)`.
3. Map to `AdminUserDto[]`. Wrap in `AdminUserListResponse`.
4. Return `Result.Ok(response)`.

### 9.2 `GetAdminUserDetailHandler`

Dependencies: `IUserRepository`
Accepts: `int userId`

Logic:
1. Call `GetByIdWithDetailsAsync(userId)`.
   If null → `Result.Fail(ErrorCodes.UserNotFound, "...")`.
2. Map to `AdminUserDto`. Return `Result.Ok(dto)`.

### 9.3 `BanUserHandler`

Dependencies: `IUserRepository`, `ISessionRepository`,
`IModerationLogRepository`, `INotificationService`

Accepts: `int adminId`, `int targetUserId`, `string motivazione`

Logic:

**Step 1 — Self-target guard:**
```csharp
if (adminId == targetUserId)
    return Result.Fail(ErrorCodes.AdminCannotTargetSelf, "...");
```

**Step 2 — Load user:**
```csharp
var user = await userRepo.GetByIdAsync(targetUserId);
if (user == null)
    return Result.Fail(ErrorCodes.UserNotFound, "...");
if (!user.IsActive)
    return Result.Fail(ErrorCodes.UserAlreadyBanned, "User is already banned.");
```

**Step 3 — Ban:**
```csharp
user.IsActive = false;
await userRepo.UpdateAsync(user);
```

**Step 4 — Revoke sessions:**
```csharp
await sessionRepo.DeleteAllForUserAsync(targetUserId);
```

**Step 5 — Log:**
```csharp
await moderationLogRepo.CreateAsync(new ModerationLog
{
    AdminId        = adminId,
    TargetUserId   = targetUserId,
    Azione         = ModerationActions.BanUser,
    TargetType     = "user",
    TargetId       = targetUserId,
    Motivazione    = motivazione,
    ContenutoRimosso = null,
    CreatedAt      = DateTime.UtcNow
});
```

**Step 6 — Notify (fire-and-forget):**
```csharp
_ = notificationService.SendAsync(
    recipientUserId : targetUserId,
    tipo            : NotificationTypes.ModerazioneRicevuta,
    titolo          : "Il tuo account è stato sospeso",
    corpo           : $"Il tuo account è stato sospeso. Motivo: {motivazione}.",
    targetType      : "user",
    targetId        : targetUserId);
```

Return `Result.Ok(true)`.

### 9.4 `UnbanUserHandler`

Dependencies: `IUserRepository`, `IModerationLogRepository`
Accepts: `int adminId`, `int targetUserId`

Logic:
1. Load user. If null → 404. If `user.IsActive` → `USER_NOT_BANNED`.
2. Set `user.IsActive = true`. Persist.
3. Log with `Azione = ModerationActions.UnbanUser`,
   `Motivazione = "Riattivazione account"` (fixed text — no body input).
4. Return `Result.Ok(true)`.

### 9.5 `WarnUserHandler`

Dependencies: `IUserRepository`, `IModerationLogRepository`,
`INotificationService`

Accepts: `int adminId`, `int targetUserId`, `string motivazione`

Logic:
1. Load user. If null → 404.
2. Log with `Azione = ModerationActions.WarnUser`.
3. Notify (fire-and-forget):
   ```csharp
   _ = notificationService.SendAsync(
       recipientUserId : targetUserId,
       tipo            : NotificationTypes.ModerazioneRicevuta,
       titolo          : "Hai ricevuto un avviso formale",
       corpo           : $"Hai ricevuto un avviso formale dall'amministrazione. "
                       + $"Motivo: {motivazione}.",
       targetType      : "user",
       targetId        : targetUserId);
   ```
4. Return `Result.Ok(true)`.

Note: warn does NOT change `is_active`. It is a formal warning only.

### 9.6 `ChangeUserRoleHandler`

Dependencies: `IUserRepository`, `IModerationLogRepository`,
`ITeacherProfileRepository`

Accepts: `int adminId`, `int targetUserId`, `string nuovoRuolo`

Logic:

**Step 1 — Self-target guard:**
```csharp
if (adminId == targetUserId)
    return Result.Fail(ErrorCodes.AdminCannotChangeOwnRole, "...");
```

**Step 2 — Load user and resolve role_id:**
```csharp
var user = await userRepo.GetByIdWithDetailsAsync(targetUserId);
if (user == null) return Result.Fail(ErrorCodes.UserNotFound, "...");

// Map role name to ID using seeded data constants
int nuovoRoleId = nuovoRuolo switch
{
    "Admin"       => 1,
    "Insegnante"  => 2,
    "Utente Pro"  => 3,
    "Utente"      => 4,
    _             => -1
};
if (nuovoRoleId == -1)
    return Result.Fail(ErrorCodes.InvalidRole, "...");
```

**Step 3 — Apply change:**
```csharp
var previousRuolo = user.Role.Nome;
user.RoleId = nuovoRoleId;
await userRepo.UpdateAsync(user);
```

**Step 4 — TeacherProfile side-effect:**
```csharp
if (nuovoRuolo == "Insegnante")
{
    var existingProfile = await teacherProfileRepo.GetByUserIdAsync(targetUserId);
    if (existingProfile == null)
    {
        await teacherProfileRepo.CreateAsync(new TeacherProfile
        {
            UserId           = targetUserId,
            VisibileA        = "tutti",
            Bio              = null,
            Specializzazioni = null,
            CreatedAt        = DateTime.UtcNow,
            UpdatedAt        = DateTime.UtcNow
        });
    }
}
```

**Step 5 — Log:**
```csharp
await moderationLogRepo.CreateAsync(new ModerationLog
{
    AdminId      = adminId,
    TargetUserId = targetUserId,
    Azione       = ModerationActions.ChangeRole,
    TargetType   = "user",
    TargetId     = targetUserId,
    Motivazione  = $"Ruolo cambiato da '{previousRuolo}' a '{nuovoRuolo}'.",
    CreatedAt    = DateTime.UtcNow
});
```

Return `Result.Ok(true)`.

### 9.7 `DeleteAdminUserHandler`

Dependencies: `IUserRepository`, `ISessionRepository`,
`IModerationLogRepository`, `INotificationService`

Accepts: `int adminId`, `int targetUserId`, `string motivazione`

Logic:
1. Self-target guard (`ADMIN_CANNOT_TARGET_SELF`).
2. Load user. If null → 404.
3. Soft-delete: `user.IsActive = false`. Persist.
4. Revoke sessions.
5. Log with `Azione = ModerationActions.DeleteUser`.
6. Notify (fire-and-forget) with `titolo = "Il tuo account è stato eliminato"`.
7. Return `Result.Ok(true)`.

### 9.8 `AdminDeletePostHandler`

Dependencies: `IPostRepository`, `IModerationLogRepository`,
`INotificationService`

Accepts: `int adminId`, `int postId`, `string motivazione`

Logic:

**Step 1 — Load post:**
```csharp
var post = await postRepo.GetByIdAsync(postId);
if (post == null)
    return Result.Fail(ErrorCodes.PostNotFound, "...");
if (post.IsDeleted)
    return Result.Ok(true);  // idempotent
```

**Step 2 — Capture content for audit trail BEFORE soft-delete:**
```csharp
var contenutoCopied = post.Contenuto;
```

**Step 3 — Soft-delete:**
```csharp
await postRepo.SoftDeleteAsync(post);
```

**Step 4 — Log:**
```csharp
await moderationLogRepo.CreateAsync(new ModerationLog
{
    AdminId          = adminId,
    TargetUserId     = post.UserId,
    Azione           = ModerationActions.DeletePost,
    TargetType       = "post",
    TargetId         = postId,
    Motivazione      = motivazione,
    ContenutoRimosso = contenutoCopied,
    CreatedAt        = DateTime.UtcNow
});
```

**Step 5 — Notify post author (fire-and-forget):**
```csharp
_ = notificationService.SendModerazioneRicevutaAsync(
    post.UserId, "post", motivazione);
```

Return `Result.Ok(true)`.

### 9.9 `AdminDeleteCommentHandler`

Same structure as `AdminDeletePostHandler` with `ICommentRepository`,
`Azione = ModerationActions.DeleteComment`, `TargetType = "comment"`.

Notification: `SendModerazioneRicevutaAsync(comment.UserId, "commento", motivazione)`.

### 9.10 `GetModerationLogsHandler`

Dependencies: `IModerationLogRepository`
Accepts: `ModerationLogQuery query`

Logic:
1. Clamp `query.PageSize` to max 50.
2. Apply `DateOnly.Today` as default `Al` if null; 30 days before `Al` as
   default `Dal` if null.
3. Call `GetPagedAsync(...)`.
4. Map to `ModerationLogDto[]`. Wrap in `ModerationLogListResponse`.
5. Return `Result.Ok(response)`.

### 9.11 `GetAdminTeachersHandler`

Dependencies: `ITeacherProfileRepository`, `ILessonBookingRepository`,
`ILessonRatingRepository`

Logic:
1. Load all teacher profiles with User via `GetAllWithUserAsync()`.
2. For each teacher, in a single batch strategy:
   - Count bookings: `ILessonBookingRepository.GetStudentsByTeacherAsync`
     is not appropriate here. Use a new approach: query counts directly
     from the booking repository or use the stats repository.
   - Compute rating stats: `ILessonRatingRepository.GetByTeacherAsync(userId)`.
3. Map each to `AdminTeacherDto` computing:
   ```csharp
   var ratings       = await ratingRepo.GetByTeacherAsync(tp.UserId);
   var mediaVal      = ratings.Count > 0
       ? Math.Round((decimal)ratings.Sum(r => r.Valutazione) / ratings.Count, 2)
       : 0m;
   ```
4. Return `Result.Ok(dtos)`.

Note: for `TotalePrenotazioni` and `PrenotazioniCompletate`, add two methods
to `ILessonBookingRepository`:

```csharp
Task<int> CountByTeacherAsync(int teacherId);
Task<int> CountCompletedByTeacherAsync(int teacherId);
```

Implement these in `LessonBookingRepository` and add to the interface.

### 9.12 `GetTeacherRatingStatsHandler`

Dependencies: `ITeacherProfileRepository`, `ILessonRatingRepository`

Accepts: `int teacherProfileId`

Logic:
1. Load profile. If null → `TEACHER_PROFILE_NOT_FOUND`.
2. Load all ratings for this teacher via `GetByTeacherAsync(profile.UserId)`.
3. Compute distribution and weighted average per domain rule 3.8:
   ```csharp
   var total  = ratings.Count;
   var count1 = ratings.Count(r => r.Valutazione == 1);
   var count2 = ratings.Count(r => r.Valutazione == 2);
   var count3 = ratings.Count(r => r.Valutazione == 3);

   var distribuzione = new Dictionary<int, decimal>
   {
       { 1, total > 0 ? Math.Round((decimal)count1 / total, 2) : 0m },
       { 2, total > 0 ? Math.Round((decimal)count2 / total, 2) : 0m },
       { 3, total > 0 ? Math.Round((decimal)count3 / total, 2) : 0m }
   };

   var media = total > 0
       ? Math.Round((decimal)(count1 * 1 + count2 * 2 + count3 * 3) / total, 2)
       : 0m;
   ```
4. Map to `TeacherRatingStatsDto`. Return `Result.Ok(dto)`.

### 9.13 `GetPlatformOverviewHandler`

Dependencies: `IAdminStatsRepository`

Logic:
1. Call `GetPlatformOverviewAsync()`.
2. Return `Result.Ok(dto)`.

### 9.14 `GetRevenueStatsHandler`

Dependencies: `IAdminStatsRepository`

Accepts: `DateRangeQuery query`

Logic:
1. Apply defaults: `al = query.Al ?? DateOnly.FromDateTime(DateTime.UtcNow)`,
   `dal = query.Dal ?? al.AddDays(-30)`.
2. If `dal > al` → `Result.Fail(ErrorCodes.InvalidDateRange, "...")`.
3. Call `GetRevenueAsync(dal, al)`.
4. Return `Result.Ok(dto)`.

### 9.15 `GetAdminBundlesHandler`

Dependencies: `ILessonBundleRepository`

Logic:
1. Call `GetAllAsync()` — includes inactive bundles.
2. Map to `LessonBundleDto[]`. Return `Result.Ok(dtos)`.

### 9.16 `CreateBundleHandler`

Dependencies: `ILessonBundleRepository`

Accepts: `CreateBundleRequest request`

Logic:
1. Create `LessonBundle` entity:
   ```csharp
   var bundle = await bundleRepo.CreateAsync(new LessonBundle
   {
       Nome               = request.NomeBundle,
       NumeroLezioni      = request.NumeroLezioni,
       Prezzo             = request.Prezzo,
       ScontoPercentuale  = request.ScontoPercentuale,
       IsActive           = true,
       ExpiresAfterDays   = request.ExpiresAfterDays,
       CreatedAt          = DateTime.UtcNow
   });
   ```
2. Map to `LessonBundleDto`. Return `Result.Ok(dto)`.

### 9.17 `UpdateBundleHandler`

Dependencies: `ILessonBundleRepository`

Accepts: `int bundleId`, `UpdateBundleRequest request`

Logic:
1. Load bundle. If null → `BUNDLE_NOT_FOUND`.
2. Update all fields from request.
3. Persist via `UpdateAsync`. Map and return.

### 9.18 `ToggleBundleHandler`

Dependencies: `ILessonBundleRepository`

Accepts: `int bundleId`

Logic:
1. Load bundle. If null → `BUNDLE_NOT_FOUND`.
2. Flip: `bundle.IsActive = !bundle.IsActive`.
3. Persist. Return `Result.Ok(true)`.

---

## SECTION 10 — INFRASTRUCTURE LAYER

### 10.1 `ModerationLogRepository`

File: `MusicApp.Infrastructure/Repositories/ModerationLogRepository.cs`

`GetPagedAsync`:
```csharp
var query = context.ModerationLogs
    .Include(l => l.Admin)
    .Include(l => l.TargetUser)
    .AsQueryable();

if (filtroAzione != null)
    query = query.Where(l => l.Azione == filtroAzione);
if (filtroAdminId.HasValue)
    query = query.Where(l => l.AdminId == filtroAdminId.Value);
if (dal.HasValue)
    query = query.Where(l =>
        DateOnly.FromDateTime(l.CreatedAt) >= dal.Value);
if (al.HasValue)
    query = query.Where(l =>
        DateOnly.FromDateTime(l.CreatedAt) <= al.Value);

query = query.OrderByDescending(l => l.CreatedAt);

var total = await query.CountAsync();
var items = await query
    .Skip((page - 1) * pageSize)
    .Take(pageSize)
    .AsNoTracking()
    .ToListAsync();

return (items, total);
```

### 10.2 `AdminStatsRepository`

File: `MusicApp.Infrastructure/Repositories/AdminStatsRepository.cs`

`GetPlatformOverviewAsync`:
```csharp
var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);

return new PlatformStatsDto(
    TotaleUtentiAttivi      : await context.Users.CountAsync(u => u.IsActive),
    TotaleUtentiBannati     : await context.Users.CountAsync(u => !u.IsActive),
    TotaleInsegnanti        : await context.Users
                                .CountAsync(u => u.Role.Nome == "Insegnante"),
    TotaleUtentiPro         : await context.Users
                                .CountAsync(u => u.Plan.Nome == "Pro"),
    TotalePost              : await context.Posts.CountAsync(),
    TotaleCommenti          : await context.Comments.CountAsync(),
    TotalePrenotazioni      : await context.LessonBookings.CountAsync(),
    TotaleTentativi         : await context.Attempts.CountAsync(),
    TotaleIscrizioniAttive  : await context.Subscriptions
                                .CountAsync(s => s.IsActive &&
                                    s.DataFine >= DateOnly.FromDateTime(DateTime.UtcNow)),
    EntrateUltimoMese       : await context.Payments
                                .Where(p => p.Stato == "completed"
                                         && p.CreatedAt >= thirtyDaysAgo)
                                .SumAsync(p => (decimal?)p.Importo) ?? 0m
);
```

Note: use `SumAsync(p => (decimal?)p.Importo) ?? 0m` to handle the case
where no matching rows exist (EF Core returns null for Sum on empty set).

`GetRevenueAsync`:
```csharp
var dalDt = dal.ToDateTime(TimeOnly.MinValue);
var alDt  = al.ToDateTime(TimeOnly.MaxValue);

var payments = await context.Payments
    .Where(p => p.CreatedAt >= dalDt && p.CreatedAt <= alDt)
    .ToListAsync();

var completed = payments.Where(p => p.Stato == "completed").ToList();
var byTipo    = completed
    .GroupBy(p => p.Tipo)
    .ToDictionary(g => g.Key, g => g.Sum(p => p.Importo));

return new RevenueStatsDto(
    PeriodoDal            : dal,
    PeriodoAl             : al,
    TotaleEntrate         : completed.Sum(p => p.Importo),
    EntratePerTipo        : byTipo,
    PagamentiCompletati   : completed.Count,
    PagamentiFalliti      : payments.Count(p => p.Stato == "failed"),
    PagamentiPending      : payments.Count(p => p.Stato == "pending")
);
```

### 10.3 `IUserRepository` implementation updates

Add to `UserRepository`:

```csharp
public async Task<(IReadOnlyList<User> Users, int TotalCount)>
    GetAdminPagedAsync(
        string? filtroRuolo,
        bool?   filtroAttivo,
        string? filtroPiano,
        string? searchQuery,
        int     page,
        int     pageSize)
{
    var query = context.Users
        .Include(u => u.Role)
        .Include(u => u.Plan)
        .AsQueryable();

    if (filtroRuolo != null)
        query = query.Where(u => u.Role.Nome == filtroRuolo);
    if (filtroAttivo.HasValue)
        query = query.Where(u => u.IsActive == filtroAttivo.Value);
    if (filtroPiano != null)
        query = query.Where(u => u.Plan.Nome == filtroPiano);
    if (searchQuery != null)
        query = query.Where(u =>
            u.Nickname.Contains(searchQuery) ||
            u.Email.Contains(searchQuery));

    query = query.OrderByDescending(u => u.CreatedAt);

    var total = await query.CountAsync();
    var users = await query
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .AsNoTracking()
        .ToListAsync();

    return (users, total);
}

public Task<User?> GetByIdWithDetailsAsync(int id)
    => context.Users
        .Include(u => u.Role)
        .Include(u => u.Plan)
        .FirstOrDefaultAsync(u => u.Id == id);
```

---

## SECTION 11 — WEB LAYER: CONTROLLERS

All five controllers carry `[Authorize(Policy = "IsAdmin")]` at class level.
None of the actions needs an additional `[Authorize]` attribute.

Extract adminId from JWT in all action methods:
```csharp
int adminId = int.Parse(User.FindFirstValue("sub")!);
```

### 11.1 `AdminUsersController`

File: `MusicApp.Web/Controllers/AdminUsersController.cs`
Route prefix: `/api/admin/users`

---

#### `GET /api/admin/users`

Query string bound to `AdminUserQuery`.

1. Clamp `PageSize` to 50.
2. Call `GetAdminUsersHandler(query)`.
3. Return `200 OK` with `AdminUserListResponse`.

---

#### `GET /api/admin/users/{id:int}`

1. Call `GetAdminUserDetailHandler(id)`.
2. On failure: `USER_NOT_FOUND` → 404.
3. Return `200 OK` with `AdminUserDto`.

---

#### `PATCH /api/admin/users/{id:int}/ban`

Body: `ModerationActionRequest` (with `Motivazione` required — FluentValidation).

1. Extract `adminId`.
2. Call `BanUserHandler(adminId, id, request.Motivazione!)`.
3. On failure: `ADMIN_CANNOT_TARGET_SELF` → 422,
   `USER_NOT_FOUND` → 404, `USER_ALREADY_BANNED` → 409.
4. Return `204 No Content`.

---

#### `PATCH /api/admin/users/{id:int}/unban`

No request body — pass `motivazione = null` directly.

1. Extract `adminId`.
2. Call `UnbanUserHandler(adminId, id)`.
3. On failure: `USER_NOT_FOUND` → 404, `USER_NOT_BANNED` → 409.
4. Return `204 No Content`.

---

#### `PATCH /api/admin/users/{id:int}/warn`

Body: `ModerationActionRequest` (Motivazione required).

1. Call `WarnUserHandler(adminId, id, request.Motivazione!)`.
2. On failure: `USER_NOT_FOUND` → 404.
3. Return `204 No Content`.

---

#### `PATCH /api/admin/users/{id:int}/role`

Body: `ChangeRoleRequest`.

1. Call `ChangeUserRoleHandler(adminId, id, request.NuovoRuolo)`.
2. On failure: `ADMIN_CANNOT_CHANGE_OWN_ROLE` → 422,
   `USER_NOT_FOUND` → 404, `INVALID_ROLE` → 422.
3. Return `204 No Content`.

---

#### `DELETE /api/admin/users/{id:int}`

Body: `ModerationActionRequest` (Motivazione required).

1. Call `DeleteAdminUserHandler(adminId, id, request.Motivazione!)`.
2. On failure: `ADMIN_CANNOT_TARGET_SELF` → 422, `USER_NOT_FOUND` → 404.
3. Return `204 No Content`.

---

### 11.2 `AdminContentController`

File: `MusicApp.Web/Controllers/AdminContentController.cs`

Uses explicit `[Route]` per action (no class-level route prefix) since
actions span `/api/admin/posts`, `/api/admin/comments`, and
`/api/admin/moderation-logs`.

---

#### `DELETE /api/admin/posts/{id:int}`

Body: `ModerationActionRequest` (Motivazione required).

1. Call `AdminDeletePostHandler(adminId, id, request.Motivazione!)`.
2. On failure: `POST_NOT_FOUND` → 404.
3. Return `204 No Content`.

---

#### `DELETE /api/admin/comments/{id:int}`

Body: `ModerationActionRequest` (Motivazione required).

1. Call `AdminDeleteCommentHandler(adminId, id, request.Motivazione!)`.
2. On failure: `COMMENT_NOT_FOUND` → 404.
3. Return `204 No Content`.

---

#### `GET /api/admin/moderation-logs`

Query string bound to `ModerationLogQuery`.

1. Call `GetModerationLogsHandler(query)`.
2. Return `200 OK` with `ModerationLogListResponse`.

---

### 11.3 `AdminTeachersController`

File: `MusicApp.Web/Controllers/AdminTeachersController.cs`
Route prefix: `/api/admin/teachers`

---

#### `GET /api/admin/teachers`

1. Call `GetAdminTeachersHandler()`.
2. Return `200 OK` with `AdminTeacherDto[]`.

---

#### `GET /api/admin/teachers/{id:int}/ratings`

`{id}` is `teacherProfileId`.

1. Call `GetTeacherRatingStatsHandler(id)`.
2. On failure: `TEACHER_PROFILE_NOT_FOUND` → 404.
3. Return `200 OK` with `TeacherRatingStatsDto`.

---

### 11.4 `AdminStatsController`

File: `MusicApp.Web/Controllers/AdminStatsController.cs`
Route prefix: `/api/admin/stats`

---

#### `GET /api/admin/stats/overview`

1. Call `GetPlatformOverviewHandler()`.
2. Return `200 OK` with `PlatformStatsDto`.

---

#### `GET /api/admin/stats/revenue`

Query string bound to `DateRangeQuery`.

1. Call `GetRevenueStatsHandler(query)`.
2. On failure: `INVALID_DATE_RANGE` → 422.
3. Return `200 OK` with `RevenueStatsDto`.

---

### 11.5 `AdminBundlesController`

File: `MusicApp.Web/Controllers/AdminBundlesController.cs`
Route prefix: `/api/admin/lesson-bundles`

---

#### `GET /api/admin/lesson-bundles`

1. Call `GetAdminBundlesHandler()`.
2. Return `200 OK` with `LessonBundleDto[]`.

---

#### `POST /api/admin/lesson-bundles`

1. Call `CreateBundleHandler(request)`.
2. Return `201 Created` with `LessonBundleDto`.

---

#### `PUT /api/admin/lesson-bundles/{id:int}`

1. Call `UpdateBundleHandler(id, request)`.
2. On failure: `BUNDLE_NOT_FOUND` → 404.
3. Return `200 OK` with `LessonBundleDto`.

---

#### `PATCH /api/admin/lesson-bundles/{id:int}/toggle`

No request body.

1. Call `ToggleBundleHandler(id)`.
2. On failure: `BUNDLE_NOT_FOUND` → 404.
3. Return `204 No Content`.

---

## SECTION 12 — DI REGISTRATION UPDATES

### Infrastructure DI extension (append to `AddInfrastructure`):

```csharp
services.AddScoped<IModerationLogRepository, ModerationLogRepository>();
services.AddScoped<IAdminStatsRepository, AdminStatsRepository>();
```

### Application DI extension (append to `AddApplication`):

```csharp
// Admin handlers
services.AddScoped<GetAdminUsersHandler>();
services.AddScoped<GetAdminUserDetailHandler>();
services.AddScoped<BanUserHandler>();
services.AddScoped<UnbanUserHandler>();
services.AddScoped<WarnUserHandler>();
services.AddScoped<ChangeUserRoleHandler>();
services.AddScoped<DeleteAdminUserHandler>();
services.AddScoped<AdminDeletePostHandler>();
services.AddScoped<AdminDeleteCommentHandler>();
services.AddScoped<GetModerationLogsHandler>();
services.AddScoped<GetAdminTeachersHandler>();
services.AddScoped<GetTeacherRatingStatsHandler>();
services.AddScoped<GetPlatformOverviewHandler>();
services.AddScoped<GetRevenueStatsHandler>();
services.AddScoped<GetAdminBundlesHandler>();
services.AddScoped<CreateBundleHandler>();
services.AddScoped<UpdateBundleHandler>();
services.AddScoped<ToggleBundleHandler>();
```

---

## SECTION 13 — RETROACTIVE ADDITIONS TO EXISTING REPOSITORIES

### 13.1 `LessonBookingRepository` — two new methods

Append implementations (interfaces already updated in Section 5):

```csharp
public Task<int> CountByTeacherAsync(int teacherId)
    => context.LessonBookings
        .CountAsync(b => b.TeacherId == teacherId);

public Task<int> CountCompletedByTeacherAsync(int teacherId)
    => context.LessonBookings
        .CountAsync(b => b.TeacherId == teacherId
                      && b.Stato == "completata");
```

### 13.2 `LessonBundleRepository` — three new methods

```csharp
public Task<IReadOnlyList<LessonBundle>> GetAllAsync()
    => context.LessonBundles
        .OrderByDescending(b => b.CreatedAt)
        .AsNoTracking()
        .ToListAsync()
        .ContinueWith(t => (IReadOnlyList<LessonBundle>)t.Result);

public async Task<LessonBundle> CreateAsync(LessonBundle bundle)
{
    context.LessonBundles.Add(bundle);
    await context.SaveChangesAsync();
    return bundle;
}

public async Task<LessonBundle> UpdateAsync(LessonBundle bundle)
{
    context.LessonBundles.Update(bundle);
    await context.SaveChangesAsync();
    return bundle;
}

public async Task<LessonBundle> UpdateIsActiveAsync(int bundleId, bool isActive)
{
    await context.LessonBundles
        .Where(b => b.Id == bundleId)
        .ExecuteUpdateAsync(s =>
            s.SetProperty(b => b.IsActive, isActive));
    return (await context.LessonBundles.FindAsync(bundleId))!;
}
```

### 13.3 `TeacherProfileRepository` — one new method

```csharp
public Task<IReadOnlyList<TeacherProfile>> GetAllWithUserAsync()
    => context.TeacherProfiles
        .Include(tp => tp.User)
        .Include(tp => tp.Categories)
        .AsNoTracking()
        .ToListAsync()
        .ContinueWith(t => (IReadOnlyList<TeacherProfile>)t.Result);
```

### 13.4 `LessonRatingRepository` — one new method

```csharp
public Task<IReadOnlyList<LessonRating>> GetByTeacherAsync(int teacherId)
    => context.LessonRatings
        .Where(r => r.TeacherId == teacherId)
        .AsNoTracking()
        .ToListAsync()
        .ContinueWith(t => (IReadOnlyList<LessonRating>)t.Result);
```

---

## SECTION 14 — VALIDATION CHECKLIST

Before declaring Phase 8 complete, verify every item:

- [ ] `dotnet build` passes with 0 errors across all 4 projects
- [ ] `GET /api/admin/users` without Admin JWT returns 403
- [ ] `GET /api/admin/users` with Standard user JWT returns 403
- [ ] `GET /api/admin/users` with Admin JWT returns 200 with paginated list
- [ ] `GET /api/admin/users?filtroRuolo=Insegnante` returns only teachers
- [ ] `GET /api/admin/users?filtroAttivo=false` returns only banned users
- [ ] `GET /api/admin/users?searchQuery=mario` matches nickname AND email
- [ ] `PATCH /api/admin/users/{id}/ban` without `Motivazione` returns 400
- [ ] `PATCH /api/admin/users/{id}/ban` on an already-banned user returns 409
- [ ] `PATCH /api/admin/users/{id}/ban` on the admin's own id returns 422
- [ ] After ban: `user.is_active = false` in DB, all sessions deleted,
      `moderazione_ricevuta` notification created in DB
- [ ] `PATCH /api/admin/users/{id}/unban` on an active user returns 409
- [ ] After unban: `user.is_active = true` in DB
- [ ] `PATCH /api/admin/users/{id}/warn` creates a ModerationLog row
      with `azione = "warn_user"` and sends notification
- [ ] `PATCH /api/admin/users/{id}/role` with `NuovoRuolo = "Insegnante"`
      creates a TeacherProfile if one does not exist
- [ ] `PATCH /api/admin/users/{id}/role` on admin's own id returns 422
- [ ] `PATCH /api/admin/users/{id}/role` with invalid role name returns 422
- [ ] `DELETE /api/admin/users/{id}` on self returns 422
- [ ] `DELETE /api/admin/posts/{id}` soft-deletes the post AND copies
      `contenuto_rimosso` to the log row
- [ ] `DELETE /api/admin/posts/{id}` called twice returns 204 (idempotent)
- [ ] `DELETE /api/admin/posts/{id}` sends `moderazione_ricevuta` to post author
- [ ] `DELETE /api/admin/comments/{id}` equivalent behavior for comments
- [ ] `GET /api/admin/moderation-logs` returns paginated logs ordered by
      `CreatedAt` descending
- [ ] `GET /api/admin/moderation-logs?filtroAzione=ban_user` filters correctly
- [ ] `GET /api/admin/teachers` returns all teachers with booking counts
      and average rating
- [ ] `GET /api/admin/teachers/{id}/ratings` with 0 ratings returns
      `TotaleValutazioni = 0`, `MediaPonderata = 0.00`,
      `Distribuzione = { 1: 0.00, 2: 0.00, 3: 0.00 }`
- [ ] Rating distribution sums to 1.00 (within floating point tolerance)
      when there are ratings
- [ ] `GET /api/admin/stats/overview` returns non-zero counts after data exists
- [ ] `GET /api/admin/stats/revenue?dal=2024-01-01&al=2024-12-31` returns
      revenue only from completed payments in that range
- [ ] `GET /api/admin/stats/revenue` with `dal > al` returns 422
- [ ] `GET /api/admin/lesson-bundles` returns both active and inactive bundles
- [ ] `POST /api/admin/lesson-bundles` creates a bundle with `is_active = true`
- [ ] `PUT /api/admin/lesson-bundles/{id}` updates all fields
- [ ] `PATCH /api/admin/lesson-bundles/{id}/toggle` flips `is_active`;
      calling it twice restores the original value

---

## SECTION 15 — OUT OF SCOPE FOR THIS PHASE

Do NOT implement any of the following:

- Admin Razor Pages (`/admin`, `/admin/users`, etc.) — page scaffolding
  is out of scope for all phases; all admin functionality is via REST API
- IP-based ban or rate limiting — not planned
- Bulk moderation actions (ban multiple users at once) — not planned
- Admin impersonation (login as another user) — not planned
- Export to CSV/Excel of user or stats data — not planned
- Audit log for admin login events — not planned (only moderation actions
  are logged, not admin authentication events)
- Background subscription/bundle expiry job — the `SendBundleInScadenzaAsync`
  and `SendAbbonamentoInScadenzaAsync` dispatch methods exist (Phase 7)
  but the scheduler is Phase 9
- Two-factor authentication for Admin accounts — not planned