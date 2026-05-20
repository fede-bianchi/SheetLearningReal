# SYSTEM PROMPT — Phase 4: Teachers, Slots, Bookings & Ratings
# Music Learning App

You are a senior .NET backend engineer continuing work on a solution built
across Phases 0–3. All previous phases are complete and must not be modified.

Your scope in this phase:
- Application layer: new repository interfaces, use-case handlers, DTOs,
  validators, and all resource-based authorization requirements for the 21
  endpoints listed below
- Infrastructure layer: implementations of all new repository interfaces,
  implementations of all new resource-based authorization handlers
- Web layer: `TeachersController`, `BookingsController`,
  `LessonBundlesController`; extension of `UsersController` with one new
  endpoint; `IsTeacher` policy and all six new resource-based policies
- Program.cs: register all new services introduced in this phase only

No frontend. Backend API only.

---

## SECTION 1 — PREREQUISITES & CONSTRAINTS

**Phases 0–3 outputs (already exist, do not touch):**
- All 22 EF Core entities, Fluent API configurations, migrations
- All Phase 1–3 interfaces, handlers, DTOs, validators, controllers
- `Result<T>`, `ErrorCodes` (phases 1–3), `ApiError`, `PublicUserDto`
- `IOwnedResource`, `OwnedResourceWrapper`, `OwnerOrAdminRequirement`,
  `OwnerOrAdminHandler` registered as singleton
- `DefaultPolicy`, `CanDeleteOwnAccount`, `OwnerOrAdmin` registered
  in `Program.cs`

**New ErrorCodes to append** to the existing `ErrorCodes` static class.
Do not replace the class — add only these lines:

```csharp
// Phase 4
public const string TeacherProfileNotFound    = "TEACHER_PROFILE_NOT_FOUND";
public const string TeacherNotVisible         = "TEACHER_NOT_VISIBLE";
public const string SlotNotFound              = "SLOT_NOT_FOUND";
public const string SlotNotAvailable          = "SLOT_NOT_AVAILABLE";
public const string SlotAlreadyBooked         = "SLOT_ALREADY_BOOKED";
public const string SlotTeacherMismatch       = "SLOT_TEACHER_MISMATCH";
public const string BookingNotFound           = "BOOKING_NOT_FOUND";
public const string BookingInvalidTransition  = "BOOKING_INVALID_TRANSITION";
public const string RatingWindowExpired       = "RATING_WINDOW_EXPIRED";
public const string RatingAlreadyExists       = "RATING_ALREADY_EXISTS";
public const string BundleNotFound            = "BUNDLE_NOT_FOUND";
public const string BundleInactive            = "BUNDLE_INACTIVE";
public const string BundleExhausted           = "BUNDLE_EXHAUSTED";
public const string BundleExpired             = "BUNDLE_EXPIRED";
public const string BundlePurchaseNotFound    = "BUNDLE_PURCHASE_NOT_FOUND";
public const string StudentNotFound           = "STUDENT_NOT_FOUND";
public const string TeacherStudentUnrelated   = "TEACHER_STUDENT_UNRELATED";
public const string CannotBookOwnSlot         = "CANNOT_BOOK_OWN_SLOT";
public const string InvalidCategoryCount      = "INVALID_CATEGORY_COUNT";
```

---

## SECTION 2 — DOMAIN RULES

### 2.1 Teacher visibility filtering

Three visibility levels control who can see a teacher profile:

| `visibile_a` | Who can see |
|---|---|
| `"tutti"` | Everyone — anonymous, Standard, Pro, Admin |
| `"solo_pro"` | Only users with `plan = "Pro"` OR `role = "Admin"` |
| `"nessuno"` | Nobody via public endpoints — Admin manages via `/api/admin/teachers` |

Visibility is applied in both the list endpoint and the detail endpoint.
A teacher with `visibile_a = "nessuno"` returns 404 on `GET /api/teachers/{id}`
for all callers including Admin (Admin uses `/api/admin/teachers` instead).
A teacher with `visibile_a = "solo_pro"` returns 404 for anonymous and
Standard-plan users.

The `GET /api/teachers` route is declared as `Anon` but visibility
filtering still applies. Extract plan and role from JWT claims if a JWT
is present; treat both as null if the request is anonymous.

### 2.2 Slot lifecycle

```
Created (is_available=true)
    │
    ├─→ Booked (is_available=false)   ← on CreateBooking
    │       │
    │       ├─→ Restored (is_available=true)  ← on CancelBooking
    │       │
    │       └─→ Remains unavailable   ← booking completed
    │
    └─→ Deleted                       ← only when is_available=true
```

Rules:
- A slot can only be deleted when `is_available = true`.
  If `is_available = false`, the handler returns `SLOT_ALREADY_BOOKED`.
- When a booking is created, set `slot.is_available = false`.
- When a booking is cancelled (from `proposta` or `confermata`), restore
  `slot.is_available = true`.
- When a booking is completed, `is_available` remains `false` — the slot
  is consumed.

### 2.3 Booking state machine

Valid transitions only — any other transition is rejected with
`BOOKING_INVALID_TRANSITION`:

```
proposta  ──[confirm]──→  confermata  ──[complete]──→  completata
    │                          │
    └────[cancel]──────────────┘
         (either party)
```

- `confermata → cancellata`: allowed.
- `completata → *`: no transitions allowed — terminal state.
- `cancellata → *`: no transitions allowed — terminal state.

### 2.4 Bundle consumption

When creating a booking with a `BundlePurchaseId`:
1. Verify the bundle purchase belongs to the requesting user.
2. Verify `lezioni_usate < lezioni_totali` (at least one lesson remaining).
3. Verify `expires_at` is null OR `expires_at > DateTime.UtcNow`.
4. After the booking entity is created: increment `bundle_purchase.lezioni_usate += 1`.

When a booking with a bundle is cancelled (either party cancels from
`proposta` or `confermata`): restore `bundle_purchase.lezioni_usate -= 1`
(down to a minimum of 0 — do not go negative).

Bundle restoration does NOT apply when cancelling from `completata` (which
is a terminal state — no cancellation possible).

### 2.5 Rating window

A rating can be submitted only when:
1. `booking.Stato == "completata"`
2. `DateTime.UtcNow <= booking.UpdatedAt.AddHours(48)`
3. No existing `LessonRating` for this `booking_id` (UNIQUE constraint
   enforced both at DB level and application level)

`booking.UpdatedAt` is automatically updated by MariaDB
`ON UPDATE CURRENT_TIMESTAMP` when stato changes to `completata`.

### 2.6 TeacherManagesStudent definition

An insegnante "manages" a student if and only if there exists at least one
`lesson_booking` row where:
- `teacher_id == teacherId (JWT sub)`
- `student_id == studentId (route param)`
- `stato IN ('confermata', 'completata')`

A `proposta` booking alone does not qualify.

### 2.7 Category constraints

An insegnante can set 1 to 3 categories. `SetCategoriesHandler` replaces
the full set atomically:
1. Delete all existing `TeacherCategory` rows for this teacher profile.
2. Insert the new set.
3. Both operations run in the same transaction.

Duplicate categories in the request (e.g., `["principiante", "principiante"]`)
must be deduplicated before saving. Only distinct values count toward the
1–3 limit.

### 2.8 Cross-validation: TeacherId in CreateBookingRequest

The `CreateBookingRequest` includes both `SlotId` and `TeacherId`. The handler
must verify that `slot.teacher_id == request.TeacherId`. This is a client-
side convenience field (avoids a round-trip to resolve the teacher from the
slot) but must be server-validated. Return `SLOT_TEACHER_MISMATCH` if they
differ.

### 2.9 Student cannot book own slot

If the requesting user is the same person as the teacher of the slot
(`userId == slot.teacher_id`), return `CANNOT_BOOK_OWN_SLOT`.

---

## SECTION 3 — RESOURCE-BASED AUTHORIZATION

This phase introduces six new resource-based requirements and handlers.
All live in `MusicApp.Application/Authorization/` (requirements and resource
types) and `MusicApp.Infrastructure/Authorization/` (handler implementations).

### 3.1 New resource types

```csharp
// File: MusicApp.Application/Authorization/BookingParticipantResource.cs
public class BookingParticipantResource
{
    public int TeacherId { get; init; }
    public int StudentId { get; init; }
}

// File: MusicApp.Application/Authorization/TeacherStudentResource.cs
public class TeacherStudentResource
{
    public int TeacherId { get; init; }
    public int StudentId { get; init; }
}

// File: MusicApp.Application/Authorization/RatingWindowResource.cs
public class RatingWindowResource
{
    public int     StudentId { get; init; }
    public string  Stato     { get; init; } = string.Empty;
    public DateTime UpdatedAt { get; init; }
}
```

For `TeacherOwnsSlot`, `TeacherOwnsBooking`, and `StudentOwnsBooking`,
reuse the existing `OwnedResourceWrapper` from Phase 3 with the
appropriate `OwnerId` value.

### 3.2 New requirements

One file per requirement in `MusicApp.Application/Authorization/`:

```csharp
public class TeacherOwnsSlotRequirement    : IAuthorizationRequirement { }
public class TeacherOwnsBookingRequirement : IAuthorizationRequirement { }
public class StudentOwnsBookingRequirement : IAuthorizationRequirement { }
public class BookingParticipantRequirement : IAuthorizationRequirement { }
public class TeacherManagesStudentRequirement : IAuthorizationRequirement { }
public class RatingWindowRequirement       : IAuthorizationRequirement { }
```

### 3.3 Handler implementations

All handlers live in `MusicApp.Infrastructure/Authorization/`.

---

#### `TeacherOwnsSlotHandler`

```csharp
public class TeacherOwnsSlotHandler
    : AuthorizationHandler<TeacherOwnsSlotRequirement, IOwnedResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TeacherOwnsSlotRequirement requirement,
        IOwnedResource resource)
    {
        var sub = context.User.FindFirst("sub")?.Value;
        if (sub != null && int.TryParse(sub, out var userId)
            && userId == resource.OwnerId)
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
```

No Admin bypass — only the owning teacher can manage their own slots.

---

#### `TeacherOwnsBookingHandler`

Same structure as `TeacherOwnsSlotHandler` but typed for
`TeacherOwnsBookingRequirement`. No Admin bypass.

---

#### `StudentOwnsBookingHandler`

Same structure but typed for `StudentOwnsBookingRequirement`.
Resource `OwnerId` = `booking.StudentId`. No Admin bypass.

---

#### `BookingParticipantHandler`

```csharp
public class BookingParticipantHandler
    : AuthorizationHandler<BookingParticipantRequirement,
                           BookingParticipantResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        BookingParticipantRequirement requirement,
        BookingParticipantResource resource)
    {
        var sub = context.User.FindFirst("sub")?.Value;
        if (sub != null && int.TryParse(sub, out var userId)
            && (userId == resource.TeacherId || userId == resource.StudentId))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
```

---

#### `TeacherManagesStudentHandler`

This handler requires a database lookup and is therefore registered as
`Scoped` (not singleton). Inject `AppDbContext` directly (not a repository
interface) to avoid registering a scoped service inside a potentially
singleton scope.

```csharp
public class TeacherManagesStudentHandler
    : AuthorizationHandler<TeacherManagesStudentRequirement,
                           TeacherStudentResource>
{
    private readonly AppDbContext _context;

    public TeacherManagesStudentHandler(AppDbContext context)
        => _context = context;

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        TeacherManagesStudentRequirement requirement,
        TeacherStudentResource resource)
    {
        var sub = context.User.FindFirst("sub")?.Value;
        if (sub == null || !int.TryParse(sub, out var userId))
            return;

        // Verify the caller IS the teacher in the resource
        if (userId != resource.TeacherId)
            return;

        var hasRelationship = await _context.LessonBookings
            .AnyAsync(b =>
                b.TeacherId == resource.TeacherId &&
                b.StudentId == resource.StudentId &&
                (b.Stato == "confermata" || b.Stato == "completata"));

        if (hasRelationship)
            context.Succeed(requirement);
    }
}
```

---

#### `RatingWindowHandler`

Checks both student ownership and time window. The controller applies
`StudentOwnsBooking` first; this handler additionally enforces the window.

```csharp
public class RatingWindowHandler
    : AuthorizationHandler<RatingWindowRequirement, RatingWindowResource>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        RatingWindowRequirement requirement,
        RatingWindowResource resource)
    {
        var sub = context.User.FindFirst("sub")?.Value;
        if (sub == null || !int.TryParse(sub, out var userId))
            return Task.CompletedTask;

        if (userId != resource.StudentId)
            return Task.CompletedTask;

        if (resource.Stato != "completata")
            return Task.CompletedTask;

        if (DateTime.UtcNow <= resource.UpdatedAt.AddHours(48))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
```

### 3.4 Policy and handler registration in Program.cs

Add the following. Do not touch existing registrations:

```csharp
// Phase 4 — IsTeacher policy (claim-based, no resource handler)
// Add inside the existing AddAuthorization options lambda:
options.AddPolicy("IsTeacher", policy =>
    policy.RequireAuthenticatedUser()
          .RequireClaim("is_active", "True")
          .RequireClaim("role", "Insegnante"));

// Phase 4 — resource-based policies (add inside AddAuthorization options lambda)
options.AddPolicy("TeacherOwnsSlot", policy =>
    policy.RequireAuthenticatedUser()
          .RequireClaim("is_active", "True")
          .RequireClaim("role", "Insegnante")
          .AddRequirements(new TeacherOwnsSlotRequirement()));

options.AddPolicy("TeacherOwnsBooking", policy =>
    policy.RequireAuthenticatedUser()
          .RequireClaim("is_active", "True")
          .RequireClaim("role", "Insegnante")
          .AddRequirements(new TeacherOwnsBookingRequirement()));

options.AddPolicy("StudentOwnsBooking", policy =>
    policy.RequireAuthenticatedUser()
          .RequireClaim("is_active", "True")
          .AddRequirements(new StudentOwnsBookingRequirement()));

options.AddPolicy("BookingParticipant", policy =>
    policy.RequireAuthenticatedUser()
          .RequireClaim("is_active", "True")
          .AddRequirements(new BookingParticipantRequirement()));

options.AddPolicy("TeacherManagesStudent", policy =>
    policy.RequireAuthenticatedUser()
          .RequireClaim("is_active", "True")
          .RequireClaim("role", "Insegnante")
          .AddRequirements(new TeacherManagesStudentRequirement()));

options.AddPolicy("RatingWindow", policy =>
    policy.RequireAuthenticatedUser()
          .RequireClaim("is_active", "True")
          .AddRequirements(new RatingWindowRequirement()));
```

```csharp
// Phase 4 — authorization handler registrations (outside AddAuthorization)
builder.Services.AddSingleton<IAuthorizationHandler, TeacherOwnsSlotHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, TeacherOwnsBookingHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, StudentOwnsBookingHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, BookingParticipantHandler>();
builder.Services.AddScoped<IAuthorizationHandler, TeacherManagesStudentHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, RatingWindowHandler>();
```

Note: `TeacherManagesStudentHandler` is registered as `Scoped` (not singleton)
because it injects `AppDbContext` which is a scoped service. All other
handlers are registered as `Singleton` because they have no service
dependencies.

---

## SECTION 4 — APPLICATION LAYER: INTERFACES

Create in `MusicApp.Application/Interfaces/`.

### 4.1 `ITeacherProfileRepository`

```csharp
Task<IReadOnlyList<TeacherProfile>> GetVisibleAsync(
    string? planClaim, string? roleClaim, string? filtroCategoria);

Task<TeacherProfile?> GetByUserIdAsync(int userId);       // includes Categories
Task<TeacherProfile?> GetByIdAsync(int teacherProfileId); // includes Categories + User

// Creates profile if not exists (called when IsTeacher user is created — Phase 8)
Task<TeacherProfile> CreateAsync(TeacherProfile profile);
Task<TeacherProfile> UpdateAsync(TeacherProfile profile);

// Replaces entire category set atomically
Task SetCategoriesAsync(int teacherProfileId, IEnumerable<string> categories);
```

`GetByUserIdAsync` and `GetByIdAsync` must include:
`.Include(tp => tp.Categories)` and `.Include(tp => tp.User)`.

### 4.2 `ILessonSlotRepository`

```csharp
// Available slots for a given teacher (is_available=true), optional date range
Task<IReadOnlyList<LessonSlot>> GetAvailableByTeacherAsync(
    int teacherId, DateOnly? dal, DateOnly? al);

// All slots for the teacher (available + unavailable), optional date range
Task<IReadOnlyList<LessonSlot>> GetAllByTeacherAsync(
    int teacherId, DateOnly? dal, DateOnly? al);

Task<LessonSlot?> GetByIdAsync(int id);
Task<LessonSlot> CreateAsync(LessonSlot slot);
Task<LessonSlot> UpdateAsync(LessonSlot slot);
Task DeleteAsync(LessonSlot slot);
```

### 4.3 `ILessonBookingRepository`

```csharp
// All bookings where user is student OR teacher, optional date/stato filter
Task<IReadOnlyList<LessonBooking>> GetByUserAsync(
    int userId, DateOnly? dal, DateOnly? al);

Task<LessonBooking?> GetByIdAsync(int id);  // includes Slot

// All bookings between a specific teacher and student
Task<IReadOnlyList<LessonBooking>> GetByTeacherAndStudentAsync(
    int teacherId, int studentId);

// Students linked to a teacher (distinct users with confermata/completata booking)
Task<IReadOnlyList<User>> GetStudentsByTeacherAsync(int teacherId);

// Count of completed bookings between teacher and student
Task<int> CountCompletedAsync(int teacherId, int studentId);

// Last completed booking between teacher and student
Task<LessonBooking?> GetLastCompletedAsync(int teacherId, int studentId);

Task<LessonBooking> CreateAsync(LessonBooking booking);
Task<LessonBooking> UpdateAsync(LessonBooking booking);
```

### 4.4 `ILessonBundleRepository`

```csharp
Task<IReadOnlyList<LessonBundle>> GetActiveAsync();
Task<LessonBundle?> GetByIdAsync(int id);
```

### 4.5 `ILessonBundlePurchaseRepository`

```csharp
Task<IReadOnlyList<LessonBundlePurchase>> GetByUserAsync(int userId);
Task<LessonBundlePurchase?> GetByIdAsync(int id);
Task<LessonBundlePurchase> UpdateAsync(LessonBundlePurchase purchase);
```

### 4.6 `ILessonRatingRepository`

```csharp
Task<LessonRating?> GetByBookingAsync(int bookingId);
Task<LessonRating> CreateAsync(LessonRating rating);
```

---

## SECTION 5 — APPLICATION LAYER: DTOs

Add to `MusicApp.Application/DTOs/`. Do not modify existing files.

### 5.1 `TeacherSummaryDto`

```csharp
public record TeacherSummaryDto(
    int      Id,           // teacher_profiles.id
    int      UserId,
    string   Nickname,
    string?  Strumento,
    string?  Bio,
    string?  Specializzazioni,
    string   VisibileA,
    string[] Categorie
);
```

### 5.2 `TeacherProfileDto`

```csharp
public record TeacherProfileDto(
    int      Id,           // teacher_profiles.id
    int      UserId,
    string   Nickname,
    string?  Strumento,
    string?  Descrizione,  // users.descrizione (user bio)
    string?  Bio,          // teacher_profiles.bio
    string?  Specializzazioni,
    string   VisibileA,
    string[] Categorie,
    DateTime CreatedAt
);
```

### 5.3 `LessonSlotDto`

```csharp
public record LessonSlotDto(
    int      Id,
    int      TeacherId,
    DateTime DataOraInizio,
    DateTime DataOraFine,
    bool     IsAvailable
);
```

### 5.4 `LessonBookingDto`

```csharp
public record LessonBookingDto(
    int      Id,
    int      StudentId,
    string   StudentNickname,
    int      TeacherId,
    string   TeacherNickname,
    int      SlotId,
    DateTime DataOraInizio,
    DateTime DataOraFine,
    int?     BundlePurchaseId,
    string   Stato,
    string?  NoteStudente,
    string?  NoteInsegnante,
    DateTime CreatedAt,
    DateTime UpdatedAt
);
```

Slot timing (`DataOraInizio`, `DataOraFine`) is read from
`booking.Slot.DataOraInizio` and `booking.Slot.DataOraFine`. The
`ILessonBookingRepository.GetByIdAsync` must include the `Slot` navigation.

### 5.5 `StudentSummaryDto`

```csharp
public record StudentSummaryDto(
    int     Id,
    string  Nickname,
    string  Nome,
    string  Cognome,
    string? Strumento
);
```

### 5.6 `TeacherStudentDetailDto`

```csharp
public record TeacherStudentDetailDto(
    int      Id,
    string   Nickname,
    string   Nome,
    string   Cognome,
    string?  Strumento,
    int      TotaleLezioni,    // completed bookings between this teacher and student
    DateTime? UltimaLezioneAt  // UpdatedAt of last completed booking
);
```

### 5.7 `LessonBundleDto`

```csharp
public record LessonBundleDto(
    int     Id,
    string  Nome,
    int     NumeroLezioni,
    decimal Prezzo,
    decimal ScontoPercentuale,
    bool    IsActive,
    int?    ExpiresAfterDays
);
```

### 5.8 `BundlePurchaseDto`

```csharp
public record BundlePurchaseDto(
    int       Id,
    int       BundleId,
    string    NomeBundle,
    int       LezioniTotali,
    int       LezioniUsate,
    int       LezioniRimanenti,   // LezioniTotali - LezioniUsate
    DateTime  CreatedAt,
    DateTime? ExpiresAt
);
```

### 5.9 Request DTOs

```csharp
public record UpdateTeacherProfileRequest(
    string?  Bio,
    string?  Specializzazioni,
    string   VisibileA           // required — "tutti" / "solo_pro" / "nessuno"
);

public record SetCategoriesRequest(
    string[] Categorie           // 1–3 values from "principiante","intermedio","avanzato"
);

public record CreateSlotRequest(
    DateTime DataOraInizio,
    DateTime DataOraFine
);

public record CreateBookingRequest(
    int      SlotId,
    int      TeacherId,          // cross-validated with slot.teacher_id
    int?     BundlePurchaseId,
    string?  NoteStudente
);

public record CancelBookingRequest(
    string?  MotivazioneCancel
);

public record CreateRatingRequest(
    byte Valutazione             // 1 / 2 / 3
);
```

### 5.10 Query DTOs

```csharp
public record SlotQuery(
    DateOnly? Dal,
    DateOnly? Al
);

public record BookingListQuery(
    DateOnly? Dal,
    DateOnly? Al
);

public record TeacherListQuery(
    string? FiltroCategoria      // null = no filter; one of the three categoria values
);
```

---

## SECTION 6 — APPLICATION LAYER: VALIDATORS

Add to `MusicApp.Application/Validators/`.

### 6.1 `UpdateTeacherProfileRequestValidator`

| Field | Rules |
|---|---|
| `VisibileA` | `NotEmpty`, must be `"tutti"`, `"solo_pro"`, or `"nessuno"` |
| `Bio` | Optional, `MaxLength(2000)` when provided |
| `Specializzazioni` | Optional, `MaxLength(2000)` when provided |

### 6.2 `SetCategoriesRequestValidator`

| Field | Rules |
|---|---|
| `Categorie` | `NotNull`, length after deduplication `InclusiveBetween(1, 3)` |
| `Categorie[*]` | Each value must be `"principiante"`, `"intermedio"`, or `"avanzato"` |

Note: deduplication happens in the handler (domain rule 2.7). The validator
checks the raw array length (before dedup) as a loose guard: reject if
`Categorie.Length == 0` or `Categorie.Length > 3` even before deduplication.
Fine-grained dedup enforcement is in the handler.

### 6.3 `CreateSlotRequestValidator`

| Field | Rules |
|---|---|
| `DataOraInizio` | `NotEmpty`, must be in the future: `> DateTime.UtcNow` |
| `DataOraFine` | `NotEmpty`, must be `> DataOraInizio` |
| Minimum duration | `DataOraFine - DataOraInizio >= TimeSpan.FromMinutes(15)` |

### 6.4 `CreateBookingRequestValidator`

| Field | Rules |
|---|---|
| `SlotId` | `GreaterThan(0)` |
| `TeacherId` | `GreaterThan(0)` |
| `BundlePurchaseId` | When not null: `GreaterThan(0)` |
| `NoteStudente` | Optional, `MaxLength(1000)` when provided |

### 6.5 `CancelBookingRequestValidator`

| Field | Rules |
|---|---|
| `MotivazioneCancel` | Optional, `MaxLength(500)` when provided |

### 6.6 `CreateRatingRequestValidator`

| Field | Rules |
|---|---|
| `Valutazione` | `InclusiveBetween(1, 3)` |

---

## SECTION 7 — APPLICATION LAYER: USE-CASE HANDLERS

All handlers live in `MusicApp.Application/UseCases/`. Subfolders:
`Teachers/`, `Slots/`, `Bookings/`, `Bundles/`.

### 7.1 `GetTeachersHandler`

File: `UseCases/Teachers/GetTeachersHandler.cs`
Dependencies: `ITeacherProfileRepository`
Accepts: `TeacherListQuery query`, `string? planClaim`, `string? roleClaim`

Logic:
1. Call `GetVisibleAsync(planClaim, roleClaim, query.FiltroCategoria)`.
2. Map each `TeacherProfile` to `TeacherSummaryDto`.
3. Return `Result.Ok(dtos)`.

### 7.2 `GetTeacherPublicProfileHandler`

File: `UseCases/Teachers/GetTeacherPublicProfileHandler.cs`
Dependencies: `ITeacherProfileRepository`
Accepts: `int teacherProfileId`, `string? planClaim`, `string? roleClaim`

Logic:
1. Load profile by id (includes User, Categories).
   If null → `Result.Fail(ErrorCodes.TeacherProfileNotFound, "...")`.
2. Apply visibility check per domain rule 2.1:
   - `"nessuno"` → `Result.Fail(ErrorCodes.TeacherNotVisible, "...")`
   - `"solo_pro"` AND (planClaim != "Pro" AND roleClaim != "Admin")
     → `Result.Fail(ErrorCodes.TeacherNotVisible, "...")`
3. Map to `TeacherProfileDto`.
4. Return `Result.Ok(dto)`.

### 7.3 `GetMyTeacherProfileHandler`

File: `UseCases/Teachers/GetMyTeacherProfileHandler.cs`
Dependencies: `ITeacherProfileRepository`
Accepts: `int userId`

Logic:
1. Load profile by `userId`. If null →
   `Result.Fail(ErrorCodes.TeacherProfileNotFound, "...")`.
2. Map to `TeacherProfileDto` (full profile — no visibility restriction
   for the owner).
3. Return `Result.Ok(dto)`.

### 7.4 `UpdateMyTeacherProfileHandler`

File: `UseCases/Teachers/UpdateMyTeacherProfileHandler.cs`
Dependencies: `ITeacherProfileRepository`
Accepts: `int userId`, `UpdateTeacherProfileRequest request`

Logic:
1. Load profile by `userId`. If null →
   `Result.Fail(ErrorCodes.TeacherProfileNotFound, "...")`.
2. Apply non-null fields: `Bio`, `Specializzazioni`, `VisibileA`.
3. Persist. Map to `TeacherProfileDto`. Return `Result.Ok(dto)`.

### 7.5 `SetMyCategoriesHandler`

File: `UseCases/Teachers/SetMyCategoriesHandler.cs`
Dependencies: `ITeacherProfileRepository`
Accepts: `int userId`, `SetCategoriesRequest request`

Logic:
1. Load profile by `userId`. If null →
   `Result.Fail(ErrorCodes.TeacherProfileNotFound, "...")`.
2. Deduplicate `request.Categorie`.
3. Validate deduplicated count is 1–3. If not →
   `Result.Fail(ErrorCodes.InvalidCategoryCount, "...")`.
4. Call `ITeacherProfileRepository.SetCategoriesAsync(profile.Id, deduped)`.
5. Return `Result.Ok(true)`.

### 7.6 `GetTeacherSlotsHandler`

File: `UseCases/Slots/GetTeacherSlotsHandler.cs`
Dependencies: `ILessonSlotRepository`
Accepts: `int teacherId`, `SlotQuery query`

Returns only `is_available = true` slots. Used by students to browse
available times for booking.

Logic:
1. Call `GetAvailableByTeacherAsync(teacherId, query.Dal, query.Al)`.
2. Map to `LessonSlotDto[]`. Return `Result.Ok(dtos)`.

### 7.7 `GetMyTeacherSlotsHandler`

File: `UseCases/Slots/GetMyTeacherSlotsHandler.cs`
Dependencies: `ILessonSlotRepository`
Accepts: `int teacherId`, `SlotQuery query`

Returns ALL slots (available + unavailable). Used by the teacher to manage
their own calendar.

Logic:
1. Call `GetAllByTeacherAsync(teacherId, query.Dal, query.Al)`.
2. Map to `LessonSlotDto[]`. Return `Result.Ok(dtos)`.

### 7.8 `CreateSlotHandler`

File: `UseCases/Slots/CreateSlotHandler.cs`
Dependencies: `ILessonSlotRepository`
Accepts: `int teacherId`, `CreateSlotRequest request`

Logic:
1. Create `LessonSlot` entity: `TeacherId = teacherId`,
   `DataOraInizio`, `DataOraFine`, `IsAvailable = true`.
2. Persist. Map to `LessonSlotDto`. Return `Result.Ok(dto)`.

### 7.9 `DeleteSlotHandler`

File: `UseCases/Slots/DeleteSlotHandler.cs`
Dependencies: `ILessonSlotRepository`
Accepts: `int slotId`

Note: ownership check performed by controller before calling.

Logic:
1. Load slot. If null → `Result.Fail(ErrorCodes.SlotNotFound, "...")`.
2. If `!slot.IsAvailable` →
   `Result.Fail(ErrorCodes.SlotAlreadyBooked,
   "Cannot delete a slot that has been booked.")`.
3. Call `DeleteAsync(slot)`. Return `Result.Ok(true)`.

### 7.10 `GetMyBookingsHandler`

File: `UseCases/Bookings/GetMyBookingsHandler.cs`
Dependencies: `ILessonBookingRepository`
Accepts: `int userId`, `BookingListQuery query`

Returns all bookings where the user is either student or teacher.

Logic:
1. Call `GetByUserAsync(userId, query.Dal, query.Al)`.
2. Map each to `LessonBookingDto`. Return `Result.Ok(dtos)`.

### 7.11 `GetBookingDetailHandler`

File: `UseCases/Bookings/GetBookingDetailHandler.cs`
Dependencies: `ILessonBookingRepository`
Accepts: `int bookingId`

Note: participant check performed by controller.

Logic:
1. Load booking with Slot, Student (User), Teacher (User).
   If null → `Result.Fail(ErrorCodes.BookingNotFound, "...")`.
2. Map to `LessonBookingDto`. Return `Result.Ok(dto)`.

### 7.12 `CreateBookingHandler`

File: `UseCases/Bookings/CreateBookingHandler.cs`
Dependencies: `ILessonSlotRepository`, `ILessonBookingRepository`,
              `ILessonBundlePurchaseRepository`
Accepts: `int studentId`, `CreateBookingRequest request`

Logic:

**Step 1 — Load and validate slot:**
Load slot by `request.SlotId`. If null →
`Result.Fail(ErrorCodes.SlotNotFound, "...")`.
If `!slot.IsAvailable` →
`Result.Fail(ErrorCodes.SlotNotAvailable, "...")`.

**Step 2 — Cross-validate TeacherId:**
If `slot.TeacherId != request.TeacherId` →
`Result.Fail(ErrorCodes.SlotTeacherMismatch, "...")`.

**Step 3 — Prevent self-booking:**
If `studentId == slot.TeacherId` →
`Result.Fail(ErrorCodes.CannotBookOwnSlot, "...")`.

**Step 4 — Validate bundle purchase (if provided):**
If `request.BundlePurchaseId != null`:
- Load `LessonBundlePurchase`. If null or `purchase.UserId != studentId` →
  `Result.Fail(ErrorCodes.BundlePurchaseNotFound, "...")`.
- If `purchase.LezioniUsate >= purchase.LezioniTotali` →
  `Result.Fail(ErrorCodes.BundleExhausted, "...")`.
- If `purchase.ExpiresAt != null && purchase.ExpiresAt <= DateTime.UtcNow` →
  `Result.Fail(ErrorCodes.BundleExpired, "...")`.

**Step 5 — Create booking:**
```csharp
var booking = new LessonBooking
{
    StudentId        = studentId,
    TeacherId        = slot.TeacherId,
    SlotId           = slot.Id,
    BundlePurchaseId = request.BundlePurchaseId,
    Stato            = "proposta",
    NoteStudente     = request.NoteStudente,
    CreatedAt        = DateTime.UtcNow,
    UpdatedAt        = DateTime.UtcNow
};
booking = await bookingRepo.CreateAsync(booking);
```

**Step 6 — Mark slot as unavailable:**
```csharp
slot.IsAvailable = false;
await slotRepo.UpdateAsync(slot);
```

**Step 7 — Consume bundle lesson:**
If `request.BundlePurchaseId != null`:
```csharp
purchase.LezioniUsate += 1;
await bundlePurchaseRepo.UpdateAsync(purchase);
```

All steps 5–7 run within the same EF Core scope (single `SaveChangesAsync`
at the end, or wrapped in a transaction if using multiple contexts).

**Step 8 — Return:**
Reload booking with Slot, Student, Teacher for DTO mapping.
Return `Result.Ok(dto)`.

### 7.13 `ConfirmBookingHandler`

File: `UseCases/Bookings/ConfirmBookingHandler.cs`
Dependencies: `ILessonBookingRepository`
Accepts: `int bookingId`

Note: ownership (TeacherOwnsBooking) checked by controller.

Logic:
1. Load booking. If null → `BOOKING_NOT_FOUND`.
2. If `booking.Stato != "proposta"` →
   `Result.Fail(ErrorCodes.BookingInvalidTransition,
   "Can only confirm a booking in 'proposta' state.")`.
3. Set `booking.Stato = "confermata"`, `booking.UpdatedAt = DateTime.UtcNow`.
4. Persist. Map to `LessonBookingDto`. Return `Result.Ok(dto)`.

### 7.14 `CancelBookingHandler`

File: `UseCases/Bookings/CancelBookingHandler.cs`
Dependencies: `ILessonBookingRepository`, `ILessonSlotRepository`,
              `ILessonBundlePurchaseRepository`
Accepts: `int bookingId`, `CancelBookingRequest request`

Note: participant check (BookingParticipant) checked by controller.

Logic:
1. Load booking with Slot. If null → `BOOKING_NOT_FOUND`.
2. If `booking.Stato` is NOT `"proposta"` or `"confermata"` →
   `Result.Fail(ErrorCodes.BookingInvalidTransition,
   "Can only cancel a booking in 'proposta' or 'confermata' state.")`.
3. Set `booking.Stato = "cancellata"`, `booking.UpdatedAt = DateTime.UtcNow`.
   (Store `request.MotivazioneCancel` in `NoteInsegnante` if the canceller
   is the teacher, or append to `NoteStudente` if the student. Since the
   handler does not know who is cancelling, the controller must pass the
   `cancellerId` and the handler appends appropriately. Add parameter
   `int cancellerId` to the handler signature.)
4. Restore slot: `slot.IsAvailable = true`. Persist slot.
5. Restore bundle lesson if `booking.BundlePurchaseId != null`:
   Load purchase. `purchase.LezioniUsate = Math.Max(0, purchase.LezioniUsate - 1)`.
   Persist.
6. Persist booking. Return `Result.Ok(true)`.

### 7.15 `CompleteBookingHandler`

File: `UseCases/Bookings/CompleteBookingHandler.cs`
Dependencies: `ILessonBookingRepository`
Accepts: `int bookingId`

Note: TeacherOwnsBooking checked by controller.

Logic:
1. Load booking. If null → `BOOKING_NOT_FOUND`.
2. If `booking.Stato != "confermata"` →
   `Result.Fail(ErrorCodes.BookingInvalidTransition,
   "Can only complete a booking in 'confermata' state.")`.
3. Set `booking.Stato = "completata"`, `booking.UpdatedAt = DateTime.UtcNow`.
   (This timestamp starts the 48h rating window.)
4. Persist. Return `Result.Ok(true)`.

### 7.16 `CreateRatingHandler`

File: `UseCases/Bookings/CreateRatingHandler.cs`
Dependencies: `ILessonBookingRepository`, `ILessonRatingRepository`
Accepts: `int bookingId`, `int studentId`, `CreateRatingRequest request`

Note: StudentOwnsBooking + RatingWindow checked by controller.

Logic:
1. Load booking. If null → `BOOKING_NOT_FOUND`.
2. Check no existing rating: `ILessonRatingRepository.GetByBookingAsync(bookingId)`.
   If not null → `Result.Fail(ErrorCodes.RatingAlreadyExists, "...")`.
3. Create `LessonRating`:
   `BookingId`, `StudentId = studentId`, `TeacherId = booking.TeacherId`,
   `Valutazione = request.Valutazione`, `CreatedAt = DateTime.UtcNow`.
4. Persist. Return `Result.Ok(true)`.

### 7.17 `GetMyStudentsHandler`

File: `UseCases/Teachers/GetMyStudentsHandler.cs`
Dependencies: `ILessonBookingRepository`
Accepts: `int teacherId`

Logic:
1. Call `GetStudentsByTeacherAsync(teacherId)` — returns distinct users with
   at least one `confermata` or `completata` booking with this teacher.
2. Map each `User` to `StudentSummaryDto`. Return `Result.Ok(dtos)`.

### 7.18 `GetStudentDetailHandler`

File: `UseCases/Teachers/GetStudentDetailHandler.cs`
Dependencies: `ILessonBookingRepository`, `IUserRepository`
Accepts: `int teacherId`, `int studentId`

Note: TeacherManagesStudent checked by controller.

Logic:
1. Load student user by id via `IUserRepository.GetByIdAsync`.
   If null → `Result.Fail(ErrorCodes.StudentNotFound, "...")`.
2. Count completed bookings: `CountCompletedAsync(teacherId, studentId)`.
3. Get last completed booking: `GetLastCompletedAsync(teacherId, studentId)`.
4. Map to `TeacherStudentDetailDto`. Return `Result.Ok(dto)`.

### 7.19 `GetStudentBookingsHandler`

File: `UseCases/Teachers/GetStudentBookingsHandler.cs`
Dependencies: `ILessonBookingRepository`
Accepts: `int teacherId`, `int studentId`

Note: TeacherManagesStudent checked by controller.

Logic:
1. Call `GetByTeacherAndStudentAsync(teacherId, studentId)`.
2. Map to `LessonBookingDto[]`. Return `Result.Ok(dtos)`.

### 7.20 `GetActiveBundlesHandler`

File: `UseCases/Bundles/GetActiveBundlesHandler.cs`
Dependencies: `ILessonBundleRepository`

Logic:
1. Call `GetActiveAsync()`.
2. Map to `LessonBundleDto[]`. Return `Result.Ok(dtos)`.

### 7.21 `GetMyBundlePurchasesHandler`

File: `UseCases/Bundles/GetMyBundlePurchasesHandler.cs`
Dependencies: `ILessonBundlePurchaseRepository`, `ILessonBundleRepository`
Accepts: `int userId`

Logic:
1. Load purchases via `GetByUserAsync(userId)`.
2. For each purchase, load the bundle (or join in the repo query).
3. Map to `BundlePurchaseDto[]` including `NomeBundle` and `LezioniRimanenti`.
4. Return `Result.Ok(dtos)`.

---

## SECTION 8 — INFRASTRUCTURE LAYER: IMPLEMENTATIONS

All repositories in `MusicApp.Infrastructure/Repositories/`.

### 8.1 `TeacherProfileRepository`

`GetVisibleAsync`:
```csharp
var query = context.TeacherProfiles
    .Include(tp => tp.User)
    .Include(tp => tp.Categories)
    .AsQueryable();

// Apply visibility filter
bool isPro   = planClaim == "Pro";
bool isAdmin = roleClaim == "Admin";

if (isAdmin)
{
    // Admin sees tutti + solo_pro but still excludes nessuno on public endpoint
    query = query.Where(tp => tp.VisibileA != "nessuno");
}
else if (isPro)
{
    query = query.Where(tp =>
        tp.VisibileA == "tutti" || tp.VisibileA == "solo_pro");
}
else
{
    // Anonymous or Standard
    query = query.Where(tp => tp.VisibileA == "tutti");
}

// Apply category filter
if (filtroCategoria != null)
{
    query = query.Where(tp =>
        tp.Categories.Any(c => c.Categoria == filtroCategoria));
}

return await query.AsNoTracking().ToListAsync();
```

`SetCategoriesAsync`:
```csharp
// Delete existing
var existing = await context.TeacherCategories
    .Where(tc => tc.TeacherId == teacherProfileId)
    .ToListAsync();
context.TeacherCategories.RemoveRange(existing);

// Insert new
foreach (var cat in categories.Distinct())
{
    context.TeacherCategories.Add(new TeacherCategory
    {
        TeacherId = teacherProfileId,
        Categoria = cat
    });
}
await context.SaveChangesAsync();
```

### 8.2 `LessonSlotRepository`

`GetAvailableByTeacherAsync`:
```csharp
var query = context.LessonSlots
    .Where(s => s.TeacherId == teacherId && s.IsAvailable);

if (dal.HasValue)
    query = query.Where(s =>
        DateOnly.FromDateTime(s.DataOraInizio) >= dal.Value);
if (al.HasValue)
    query = query.Where(s =>
        DateOnly.FromDateTime(s.DataOraInizio) <= al.Value);

return await query
    .OrderBy(s => s.DataOraInizio)
    .AsNoTracking()
    .ToListAsync();
```

`GetAllByTeacherAsync`: same without the `IsAvailable` filter.

`DeleteAsync`:
```csharp
context.LessonSlots.Remove(slot);
await context.SaveChangesAsync();
```

### 8.3 `LessonBookingRepository`

`GetByUserAsync`:
```csharp
var query = context.LessonBookings
    .Include(b => b.Slot)
    .Include(b => b.Student)
    .Include(b => b.Teacher)
    .Where(b => b.StudentId == userId || b.TeacherId == userId);

if (dal.HasValue)
    query = query.Where(b =>
        DateOnly.FromDateTime(b.Slot.DataOraInizio) >= dal.Value);
if (al.HasValue)
    query = query.Where(b =>
        DateOnly.FromDateTime(b.Slot.DataOraInizio) <= al.Value);

return await query
    .OrderByDescending(b => b.Slot.DataOraInizio)
    .AsNoTracking()
    .ToListAsync();
```

`GetStudentsByTeacherAsync`:
```csharp
return await context.LessonBookings
    .Where(b => b.TeacherId == teacherId
             && (b.Stato == "confermata" || b.Stato == "completata"))
    .Select(b => b.Student)
    .Distinct()
    .AsNoTracking()
    .ToListAsync();
```

`CountCompletedAsync`:
```csharp
return await context.LessonBookings
    .CountAsync(b =>
        b.TeacherId == teacherId &&
        b.StudentId == studentId &&
        b.Stato == "completata");
```

`GetLastCompletedAsync`:
```csharp
return await context.LessonBookings
    .Where(b =>
        b.TeacherId == teacherId &&
        b.StudentId == studentId &&
        b.Stato == "completata")
    .OrderByDescending(b => b.UpdatedAt)
    .AsNoTracking()
    .FirstOrDefaultAsync();
```

### 8.4 `LessonBundlePurchaseRepository`

`GetByUserAsync`:
```csharp
context.LessonBundlePurchases
    .Include(p => p.Bundle)
    .Where(p => p.UserId == userId)
    .OrderByDescending(p => p.CreatedAt)
    .AsNoTracking()
    .ToListAsync()
```

---

## SECTION 9 — DI REGISTRATION UPDATES

### Infrastructure DI extension (append to `AddInfrastructure`):

```csharp
services.AddScoped<ITeacherProfileRepository, TeacherProfileRepository>();
services.AddScoped<ILessonSlotRepository, LessonSlotRepository>();
services.AddScoped<ILessonBookingRepository, LessonBookingRepository>();
services.AddScoped<ILessonBundleRepository, LessonBundleRepository>();
services.AddScoped<ILessonBundlePurchaseRepository, LessonBundlePurchaseRepository>();
services.AddScoped<ILessonRatingRepository, LessonRatingRepository>();
```

### Application DI extension (append to `AddApplication`):

```csharp
// Teachers
services.AddScoped<GetTeachersHandler>();
services.AddScoped<GetTeacherPublicProfileHandler>();
services.AddScoped<GetMyTeacherProfileHandler>();
services.AddScoped<UpdateMyTeacherProfileHandler>();
services.AddScoped<SetMyCategoriesHandler>();
services.AddScoped<GetMyStudentsHandler>();
services.AddScoped<GetStudentDetailHandler>();
services.AddScoped<GetStudentBookingsHandler>();
// Slots
services.AddScoped<GetTeacherSlotsHandler>();
services.AddScoped<GetMyTeacherSlotsHandler>();
services.AddScoped<CreateSlotHandler>();
services.AddScoped<DeleteSlotHandler>();
// Bookings
services.AddScoped<GetMyBookingsHandler>();
services.AddScoped<GetBookingDetailHandler>();
services.AddScoped<CreateBookingHandler>();
services.AddScoped<ConfirmBookingHandler>();
services.AddScoped<CancelBookingHandler>();
services.AddScoped<CompleteBookingHandler>();
services.AddScoped<CreateRatingHandler>();
// Bundles
services.AddScoped<GetActiveBundlesHandler>();
services.AddScoped<GetMyBundlePurchasesHandler>();
```

---

## SECTION 10 — WEB LAYER: CONTROLLERS

### 10.1 Routing note: `me` vs `{id:int}`

`TeachersController` has routes where `"me"` would conflict with `{id}`.
Use integer route constraints to prevent this:

```csharp
[HttpGet("{id:int}")]          // matches /api/teachers/5
[HttpGet("{id:int}/slots")]    // matches /api/teachers/5/slots
```

The `"me"` routes will never match `{id:int}` because `"me"` is not an integer.
This is the idiomatic resolution — do NOT add manual string parsing.

### 10.2 Anonymous optional JWT extraction (same pattern as Phase 3)

For `GET /api/teachers` and `GET /api/teachers/{id:int}`:
```csharp
var planClaim = User.FindFirstValue("plan");
var roleClaim = User.FindFirstValue("role");
```

These return null for unauthenticated requests (no JWT).

### 10.3 `TeachersController`

File: `MusicApp.Web/Controllers/TeachersController.cs`
Route prefix: `/api/teachers`
Injects: all relevant handlers, `ILessonSlotRepository`,
`ILessonBookingRepository`, `IAuthorizationService`

---

#### `GET /api/teachers` — anonymous

1. Extract optional `planClaim`, `roleClaim` from JWT.
2. Bind `TeacherListQuery` from query string.
3. Call `GetTeachersHandler(query, planClaim, roleClaim)`.
4. Return `200 OK` with `TeacherSummaryDto[]`.

---

#### `GET /api/teachers/{id:int}` — anonymous

1. Extract optional `planClaim`, `roleClaim`.
2. Call `GetTeacherPublicProfileHandler(id, planClaim, roleClaim)`.
3. On failure: `TEACHER_PROFILE_NOT_FOUND` → 404,
   `TEACHER_NOT_VISIBLE` → 404 (do NOT return 403 — do not confirm existence).
4. Return `200 OK` with `TeacherProfileDto`.

---

#### `GET /api/teachers/me` — `[Authorize(Policy = "IsTeacher")]`

1. Extract `userId`.
2. Call `GetMyTeacherProfileHandler(userId)`.
3. On failure: `TEACHER_PROFILE_NOT_FOUND` → 404.
4. Return `200 OK` with `TeacherProfileDto`.

---

#### `PUT /api/teachers/me` — `[Authorize(Policy = "IsTeacher")]`

1. Extract `userId`.
2. Call `UpdateMyTeacherProfileHandler(userId, request)`.
3. On failure: `TEACHER_PROFILE_NOT_FOUND` → 404.
4. Return `200 OK` with `TeacherProfileDto`.

---

#### `PUT /api/teachers/me/categories` — `[Authorize(Policy = "IsTeacher")]`

1. Extract `userId`.
2. Call `SetMyCategoriesHandler(userId, request)`.
3. On failure: `TEACHER_PROFILE_NOT_FOUND` → 404,
   `INVALID_CATEGORY_COUNT` → 422.
4. Return `204 No Content`.

---

#### `GET /api/teachers/{id:int}/slots` — `[Authorize]`

Returns only available slots for a given teacher (for booking).

1. Bind `SlotQuery` from query string.
2. Call `GetTeacherSlotsHandler(id, query)`.
3. Return `200 OK` with `LessonSlotDto[]`.

---

#### `GET /api/teachers/me/slots` — `[Authorize(Policy = "IsTeacher")]`

Returns all own slots (available + occupied).

1. Extract `userId`.
2. Bind `SlotQuery` from query string.
3. Call `GetMyTeacherSlotsHandler(userId, query)`.
4. Return `200 OK` with `LessonSlotDto[]`.

---

#### `POST /api/teachers/me/slots` — `[Authorize(Policy = "IsTeacher")]`

1. Extract `userId`.
2. Call `CreateSlotHandler(userId, request)`.
3. Return `201 Created` with `LessonSlotDto`.

---

#### `DELETE /api/teachers/me/slots/{slotId:int}` — `[Authorize(Policy = "IsTeacher")]` + TeacherOwnsSlot

Note: route param named `slotId` to avoid shadowing the teacher `id` param.

1. Extract `userId`.
2. Load slot: `ILessonSlotRepository.GetByIdAsync(slotId)`.
   If null → 404.
3. TeacherOwnsSlot check:
   ```csharp
   var authResult = await _authorizationService.AuthorizeAsync(
       User, new OwnedResourceWrapper(slot.TeacherId), "TeacherOwnsSlot");
   if (!authResult.Succeeded) return StatusCode(403, new ApiError(...));
   ```
4. Call `DeleteSlotHandler(slotId)`.
5. On failure: `SLOT_NOT_FOUND` → 404, `SLOT_ALREADY_BOOKED` → 409.
6. Return `204 No Content`.

---

#### `GET /api/teachers/me/students` — `[Authorize(Policy = "IsTeacher")]`

1. Extract `userId`.
2. Call `GetMyStudentsHandler(userId)`.
3. Return `200 OK` with `StudentSummaryDto[]`.

---

#### `GET /api/teachers/me/students/{studentId:int}` — `[Authorize(Policy = "IsTeacher")]` + TeacherManagesStudent

1. Extract `userId` (the teacher).
2. TeacherManagesStudent check:
   ```csharp
   var resource = new TeacherStudentResource
       { TeacherId = userId, StudentId = studentId };
   var authResult = await _authorizationService.AuthorizeAsync(
       User, resource, "TeacherManagesStudent");
   if (!authResult.Succeeded) return StatusCode(403, ...);
   ```
3. Call `GetStudentDetailHandler(userId, studentId)`.
4. On failure: `STUDENT_NOT_FOUND` → 404.
5. Return `200 OK` with `TeacherStudentDetailDto`.

---

#### `GET /api/teachers/me/students/{studentId:int}/bookings` — `[Authorize(Policy = "IsTeacher")]` + TeacherManagesStudent

1. Extract `userId`. TeacherManagesStudent check (same as above).
2. Call `GetStudentBookingsHandler(userId, studentId)`.
3. Return `200 OK` with `LessonBookingDto[]`.

---

### 10.4 `BookingsController`

File: `MusicApp.Web/Controllers/BookingsController.cs`
Route prefix: `/api/bookings`
Injects: all booking handlers, `ILessonBookingRepository`, `IAuthorizationService`

---

#### `GET /api/bookings` — `[Authorize]`

1. Extract `userId`. Bind `BookingListQuery`.
2. Call `GetMyBookingsHandler(userId, query)`.
3. Return `200 OK` with `LessonBookingDto[]`.

---

#### `GET /api/bookings/{id:int}` — `[Authorize]` + BookingParticipant

1. Load booking: `ILessonBookingRepository.GetByIdAsync(id)`.
   If null → 404.
2. BookingParticipant check:
   ```csharp
   var resource = new BookingParticipantResource
       { TeacherId = booking.TeacherId, StudentId = booking.StudentId };
   var authResult = await _authorizationService.AuthorizeAsync(
       User, resource, "BookingParticipant");
   if (!authResult.Succeeded) return StatusCode(403, ...);
   ```
3. Call `GetBookingDetailHandler(id)`.
4. Return `200 OK` with `LessonBookingDto`.

---

#### `POST /api/bookings` — `[Authorize]`

1. Extract `userId`.
2. Call `CreateBookingHandler(userId, request)`.
3. On failure: `SLOT_NOT_FOUND` → 404, `SLOT_NOT_AVAILABLE` → 409,
   `SLOT_TEACHER_MISMATCH` → 422, `CANNOT_BOOK_OWN_SLOT` → 422,
   `BUNDLE_PURCHASE_NOT_FOUND` → 404, `BUNDLE_EXHAUSTED` → 422,
   `BUNDLE_EXPIRED` → 422.
4. Return `201 Created` with `LessonBookingDto`.

---

#### `PATCH /api/bookings/{id:int}/confirm` — `[Authorize(Policy = "IsTeacher")]` + TeacherOwnsBooking

1. Load booking. If null → 404.
2. TeacherOwnsBooking check:
   ```csharp
   var authResult = await _authorizationService.AuthorizeAsync(
       User, new OwnedResourceWrapper(booking.TeacherId), "TeacherOwnsBooking");
   ```
3. Call `ConfirmBookingHandler(id)`.
4. On failure: `BOOKING_INVALID_TRANSITION` → 422.
5. Return `200 OK` with `LessonBookingDto`.

---

#### `PATCH /api/bookings/{id:int}/cancel` — `[Authorize]` + BookingParticipant

1. Load booking. If null → 404.
2. BookingParticipant check.
3. Extract `userId` (the canceller).
4. Call `CancelBookingHandler(id, request, userId)`.
5. On failure: `BOOKING_INVALID_TRANSITION` → 422.
6. Return `204 No Content`.

---

#### `PATCH /api/bookings/{id:int}/complete` — `[Authorize(Policy = "IsTeacher")]` + TeacherOwnsBooking

1. Load booking. If null → 404.
2. TeacherOwnsBooking check.
3. Call `CompleteBookingHandler(id)`.
4. On failure: `BOOKING_INVALID_TRANSITION` → 422.
5. Return `204 No Content`.

---

#### `POST /api/bookings/{id:int}/rating` — `[Authorize]` + StudentOwnsBooking + RatingWindow

Two sequential authorization checks. If either fails → 403.

1. Load booking. If null → 404.
2. StudentOwnsBooking check:
   ```csharp
   var authResult = await _authorizationService.AuthorizeAsync(
       User, new OwnedResourceWrapper(booking.StudentId), "StudentOwnsBooking");
   if (!authResult.Succeeded) return StatusCode(403, ...);
   ```
3. RatingWindow check:
   ```csharp
   var ratingResource = new RatingWindowResource
   {
       StudentId = booking.StudentId,
       Stato     = booking.Stato,
       UpdatedAt = booking.UpdatedAt
   };
   var windowResult = await _authorizationService.AuthorizeAsync(
       User, ratingResource, "RatingWindow");
   if (!windowResult.Succeeded)
       return StatusCode(403, new ApiError(ErrorCodes.RatingWindowExpired,
           "Rating window has expired or booking is not completed."));
   ```
4. Extract `userId`.
5. Call `CreateRatingHandler(id, userId, request)`.
6. On failure: `BOOKING_NOT_FOUND` → 404,
   `RATING_ALREADY_EXISTS` → 409,
   `RATING_WINDOW_EXPIRED` → 403.
7. Return `204 No Content`.

---

### 10.5 `LessonBundlesController`

File: `MusicApp.Web/Controllers/LessonBundlesController.cs`
Route prefix: `/api/lesson-bundles`

#### `GET /api/lesson-bundles` — anonymous

1. Call `GetActiveBundlesHandler()`.
2. Return `200 OK` with `LessonBundleDto[]`.

---

### 10.6 Addition to `UsersController` (Phase 1 file — append only)

#### `GET /api/users/me/bundle-purchases` — `[Authorize]`

1. Extract `userId`.
2. Call `GetMyBundlePurchasesHandler(userId)`.
3. Return `200 OK` with `BundlePurchaseDto[]`.

---

## SECTION 11 — VALIDATION CHECKLIST

Before declaring Phase 4 complete, verify every item:

- [ ] `dotnet build` passes with 0 errors across all 4 projects
- [ ] `GET /api/teachers` without JWT returns only `visibile_a = "tutti"` teachers
- [ ] `GET /api/teachers` with a Pro-plan JWT also returns `"solo_pro"` teachers
- [ ] `GET /api/teachers/{id}` for a `"nessuno"` teacher returns 404 for everyone
- [ ] `GET /api/teachers/{id}` for a `"solo_pro"` teacher returns 404 for
      anonymous users
- [ ] `GET /api/teachers/me` without `role = "Insegnante"` returns 403
- [ ] `PUT /api/teachers/me/categories` with 0 categories returns 400
- [ ] `PUT /api/teachers/me/categories` with 4 categories returns 400
- [ ] `PUT /api/teachers/me/categories` with duplicates deduplicates correctly
- [ ] `POST /api/teachers/me/slots` with DataOraFine <= DataOraInizio returns 400
- [ ] `POST /api/teachers/me/slots` with past DataOraInizio returns 400
- [ ] `DELETE /api/teachers/me/slots/{id}` by a different teacher returns 403
- [ ] `DELETE /api/teachers/me/slots/{id}` for a booked slot returns 409
- [ ] `GET /api/teachers/{id}/slots` returns only `is_available = true` slots
- [ ] `POST /api/bookings` with a non-available slot returns 409
- [ ] `POST /api/bookings` where TeacherId != slot.teacher_id returns 422
- [ ] `POST /api/bookings` by the teacher of the slot returns 422
- [ ] `POST /api/bookings` with an exhausted bundle returns 422
- [ ] `POST /api/bookings` with an expired bundle returns 422
- [ ] After `POST /api/bookings`, `slot.is_available` is false in DB
- [ ] After `POST /api/bookings` with bundle, `lezioni_usate` incremented in DB
- [ ] `PATCH /api/bookings/{id}/confirm` by the student returns 403
- [ ] `PATCH /api/bookings/{id}/confirm` on an already-confirmed booking returns 422
- [ ] `PATCH /api/bookings/{id}/cancel` by either party cancels the booking
- [ ] After cancellation, `slot.is_available` restored to true
- [ ] After cancellation with bundle, `lezioni_usate` decremented in DB
- [ ] `PATCH /api/bookings/{id}/complete` on a `proposta` booking returns 422
- [ ] `PATCH /api/bookings/{id}/complete` transitions `confermata → completata`
- [ ] `POST /api/bookings/{id}/rating` within 48h returns 204
- [ ] `POST /api/bookings/{id}/rating` after 48h returns 403
- [ ] `POST /api/bookings/{id}/rating` called twice returns 409
- [ ] `GET /api/bookings/{id}` by a third-party user returns 403
- [ ] `GET /api/teachers/me/students` returns only users with
      confermata/completata bookings
- [ ] `GET /api/teachers/me/students/{studentId}` for an unrelated student returns 403
- [ ] `TeacherManagesStudentHandler` is registered as Scoped (not Singleton)

---

## SECTION 12 — OUT OF SCOPE FOR THIS PHASE

Do NOT implement any of the following:

- Notification dispatch for `lezione_proposta`, `lezione_confermata`,
  `lezione_cancellata`, `lezione_completata` — the booking state transitions
  are implemented here, but notification dispatch is Phase 7
- Stripe payment flow — bundle purchases exist in the DB from Phase 0 but
  the payment flow to CREATE a `lesson_bundle_purchase` row belongs to Phase 5
- Admin bundle management (`/api/admin/lesson-bundles`) — Phase 8
- Admin teacher ratings view (`/api/admin/teachers/{id}/ratings`) — Phase 8
- Chat between student and teacher — Phase 6
- Teacher profile auto-creation on user registration — for this phase,
  assume teacher profiles are created manually or by admin; auto-creation
  on role assignment is a Phase 8 concern