# SYSTEM PROMPT — Phase 6: Direct Chat & Real-Time (SignalR)
# Music Learning App

You are a senior .NET backend engineer continuing work on a solution built
across Phases 0–5. All previous phases are complete and must not be modified.

Your scope in this phase:
- Application layer: `IChatRepository`, `IChatMessageRepository`,
  `IChatNotificationService` interfaces; 4 use-case handlers; DTOs and
  validators for the 4 chat REST endpoints
- Infrastructure layer: `ChatRepository`, `ChatMessageRepository`
  implementations
- Web layer: `ChatsController` (4 endpoints), `ChatHub` (SignalR),
  `SignalRChatNotificationService` (implements `IChatNotificationService`);
  SignalR pipeline registration in `Program.cs`
- Program.cs: register all new services; map the SignalR hub endpoint;
  configure JWT for SignalR query-string token extraction

No frontend. Backend only. No Redis backplane (single-server in-memory
SignalR transport is sufficient for this project).

---

## SECTION 1 — PREREQUISITES & CONSTRAINTS

**Phases 0–5 outputs (already exist, do not touch):**
- All 22 EF Core entities including `Chat` and `ChatMessage`
- All Phase 1–5 interfaces, handlers, DTOs, controllers
- `IUserRepository` with `GetByIdAsync`
- `OwnerOrAdmin` policy and `IAuthorizationService` available in Web layer
- `DefaultPolicy` enforcing `is_active = "True"`

**No new NuGet packages required.** SignalR is included in
`Microsoft.AspNetCore.App` (the ASP.NET Core shared framework).
No separate package installation is needed.

**New ErrorCodes to append** to the existing `ErrorCodes` static class:

```csharp
// Phase 6
public const string ChatNotFound          = "CHAT_NOT_FOUND";
public const string TeacherNotFound       = "TEACHER_NOT_FOUND";
public const string CannotMessageSelf     = "CANNOT_MESSAGE_SELF";
public const string MessageContentEmpty   = "MESSAGE_CONTENT_EMPTY";
public const string TargetNotATeacher     = "TARGET_NOT_A_TEACHER";
```

---

## SECTION 2 — DOMAIN RULES

### 2.1 Chat model

A `Chat` row represents the conversation between exactly one student and
one teacher. The schema has `UNIQUE(student_id, teacher_id)` — there is
at most one chat between any two users.

- "Student" and "teacher" are structural role labels in the `chats` table,
  not necessarily tied to the user's `role` claim. The user calling
  `POST /api/chats/{teacherId}/messages` always occupies the `student_id`
  position, and the `teacherId` route param always occupies `teacher_id`.
- A user with role `Insegnante` CAN message another teacher using this
  endpoint, occupying the `student_id` position. This is a deliberate
  simplification — the chat system is not role-restricted, only the column
  naming is structural.
- Self-messaging is prohibited: if `currentUserId == teacherId`, return
  `CANNOT_MESSAGE_SELF`.

### 2.2 Get-or-create semantics

`POST /api/chats/{teacherId}/messages` is the ONLY way to initiate a chat.
If no `Chat` row exists for the `(studentId=currentUser, teacherId=target)` pair,
one is created atomically before saving the first message. If the chat already
exists, the message is appended to the existing chat.

This means a chat is never created empty — it always contains at least
one message at creation time.

### 2.3 Chat participant check (inline, not policy-based)

`GET /api/chats/{id}/messages` and `POST /api/chats/{id}/read` require the
caller to be a participant of the chat. This check is performed inline in
the controller (NOT via `IAuthorizationService`) because the `OwnerOrAdmin`
policy checks a single `OwnerId`, while a chat has two participants.

Inline check:
```csharp
if (chat.StudentId != userId
    && chat.TeacherId != userId
    && !User.HasClaim("role", "Admin"))
    return StatusCode(403, new ApiError(ErrorCodes.Forbidden, "..."));
```

Admin can access any chat (for moderation purposes, Phase 8).

### 2.4 Message ordering and pagination

`GET /api/chats/{id}/messages` returns messages in DESCENDING `CreatedAt`
order (newest first) — consistent with how chat UIs load history (most
recent messages at the bottom, older ones loaded as the user scrolls up).

Default: `Page=1, PageSize=20`. Max `PageSize=50`. Include `TotalCount`
in the response for pagination.

### 2.5 `last_message_at` update

Every time a message is saved, `chat.last_message_at` is updated to
`DateTime.UtcNow`. This field drives the sort order in `GET /api/chats`
(most recently active conversations first).

### 2.6 Unread count computation

`ChatSummaryDto.UnreadCount` is computed at query time:
count of `ChatMessage` rows where `chat_id == chat.Id`
AND `letto = false`
AND `sender_id != currentUserId`
(messages sent by the current user are never "unread" for them).

### 2.7 `LastMessage` preview

`ChatSummaryDto.LastMessage` is the `contenuto` of the most recent
`chat_message` row for that chat. If the chat has no messages yet (edge
case — impossible given rule 2.2, but guard defensively), return `null`.
Truncate to 100 characters in the repository query to avoid fetching full
TEXT blobs just for the list view.

### 2.8 Mark-as-read scope

`POST /api/chats/{id}/read` marks ALL messages in the chat where:
- `sender_id != currentUserId` (don't mark your own messages as read)
- `letto = false`

as `letto = true`. This is a bulk update executed with a single
`ExecuteUpdateAsync` call, not a per-row loop.

### 2.9 Real-time: SignalR responsibility boundary

The REST endpoints are the source of truth. SignalR adds real-time
delivery on top:

| Trigger | REST action | SignalR push |
|---|---|---|
| New message sent | `POST /api/chats/{teacherId}/messages` | `ReceiveMessage` to recipient |
| Messages marked read | `POST /api/chats/{id}/read` | `MessagesRead` to other participant |
| Typing starts | Hub method `StartTyping` | `UserTyping` to chat group |
| Typing stops | Hub method `StopTyping` | `UserStoppedTyping` to chat group |

The REST layer never blocks on SignalR delivery. If the recipient is not
connected, the event is silently dropped — the REST response is already
persisted in the DB and the user will see the message on their next
`GET /api/chats/{id}/messages` call.

### 2.10 SignalR group naming convention

Two types of groups are used:

| Group name | Members | Used for |
|---|---|---|
| `"user_{userId}"` | All connections of a given user | Receiving new messages and read receipts |
| `"chat_{chatId}"` | Connections that explicitly joined a chat | Typing indicators |

On connect: the hub automatically adds the connection to `"user_{userId}"`.
The `"chat_{chatId}"` group is joined explicitly when the client calls
`JoinChat(chatId)` and left when the client calls `LeaveChat(chatId)` or
disconnects.

### 2.11 Hub authorization

The `ChatHub` is decorated with `[Authorize]` — only authenticated users
with a valid JWT can connect. Anonymous connections are rejected.

Because SignalR's JavaScript/TypeScript client sends the JWT as a query
string parameter (`?access_token=...`) rather than an Authorization header,
`Program.cs` must configure JWT bearer to read the token from the query
string for SignalR routes. See Section 9.

---

## SECTION 3 — APPLICATION LAYER: INTERFACES

### 3.1 `IChatRepository`

File: `MusicApp.Application/Interfaces/IChatRepository.cs`

```csharp
// Returns all chats where the user is student OR teacher,
// ordered by last_message_at descending.
Task<IReadOnlyList<Chat>> GetByUserAsync(int userId);

Task<Chat?> GetByIdAsync(int id);

// Finds the chat between this student and teacher. Returns null if not found.
Task<Chat?> GetByParticipantsAsync(int studentId, int teacherId);

Task<Chat> CreateAsync(Chat chat);

// Updates last_message_at on the chat row.
Task UpdateLastMessageAtAsync(int chatId, DateTime lastMessageAt);
```

### 3.2 `IChatMessageRepository`

File: `MusicApp.Application/Interfaces/IChatMessageRepository.cs`

```csharp
// Paginated messages for a chat, ordered by CreatedAt descending.
Task<(IReadOnlyList<ChatMessage> Messages, int TotalCount)> GetPagedAsync(
    int chatId, int page, int pageSize);

Task<ChatMessage> CreateAsync(ChatMessage message);

// Returns the most recent message for the chat, or null if none.
// Truncates contenuto to 100 chars.
Task<ChatMessage?> GetLastMessageAsync(int chatId);

// Counts unread messages in the chat where sender_id != excludeUserId.
Task<int> GetUnreadCountAsync(int chatId, int excludeUserId);

// Bulk marks as read: sets letto=true where
// chat_id=chatId AND sender_id != excludeUserId AND letto=false.
// Returns the number of rows updated.
Task<int> MarkAllReadAsync(int chatId, int excludeUserId);
```

### 3.3 `IChatNotificationService`

File: `MusicApp.Application/Interfaces/IChatNotificationService.cs`

Abstracts SignalR push calls so the Application layer has no dependency
on `Microsoft.AspNetCore.SignalR`.

```csharp
public interface IChatNotificationService
{
    // Pushes a new message to the recipient's "user_{recipientId}" group.
    Task NotifyNewMessageAsync(int recipientUserId, ChatMessageDto message);

    // Pushes a read receipt to the other participant's "user_{userId}" group.
    Task NotifyMessagesReadAsync(int recipientUserId, int chatId);
}
```

---

## SECTION 4 — APPLICATION LAYER: DTOs

Add to `MusicApp.Application/DTOs/`. Do not modify existing files.

### 4.1 `ChatSummaryDto`

```csharp
public record ChatSummaryDto(
    int      Id,
    int      StudentId,
    string   StudentNickname,
    int      TeacherId,
    string   TeacherNickname,
    int      UnreadCount,
    string?  LastMessage,         // truncated to 100 chars, null if no messages
    DateTime LastMessageAt,
    DateTime CreatedAt
);
```

### 4.2 `ChatMessageDto`

```csharp
public record ChatMessageDto(
    int      Id,
    int      ChatId,
    int      SenderId,
    string   SenderNickname,
    string   Contenuto,
    bool     Letto,
    DateTime CreatedAt
);
```

### 4.3 `ChatMessagesResponse`

```csharp
public record ChatMessagesResponse(
    IReadOnlyList<ChatMessageDto> Messages,
    int TotalCount,
    int Page,
    int PageSize
);
```

### 4.4 `SendMessageRequest`

```csharp
public record SendMessageRequest(
    string Contenuto
);
```

### 4.5 `MessageQuery` (query string)

```csharp
public record MessageQuery(
    int Page     = 1,
    int PageSize = 20
);
```

---

## SECTION 5 — APPLICATION LAYER: VALIDATORS

### 5.1 `SendMessageRequestValidator`

| Field | Rules |
|---|---|
| `Contenuto` | `NotEmpty`, `MaxLength(4000)` |

---

## SECTION 6 — APPLICATION LAYER: USE-CASE HANDLERS

All handlers live in `MusicApp.Application/UseCases/Chat/`.

### 6.1 `GetMyChatsHandler`

Dependencies: `IChatRepository`, `IChatMessageRepository`

Accepts: `int userId`

Logic:
1. Call `IChatRepository.GetByUserAsync(userId)` — includes `Student`
   and `Teacher` navigation properties.
2. For each chat, in parallel (or sequentially — no ordering dependency):
   - `GetUnreadCountAsync(chat.Id, userId)`
   - `GetLastMessageAsync(chat.Id)`
3. Map each to `ChatSummaryDto`. Return `Result.Ok(dtos)`.

### 6.2 `GetChatMessagesHandler`

Dependencies: `IChatMessageRepository`

Accepts: `int chatId`, `int page`, `int pageSize`

Note: participant check is performed by the controller before calling.

Logic:
1. Clamp `pageSize` to max 50.
2. Call `IChatMessageRepository.GetPagedAsync(chatId, page, clampedPageSize)`.
3. Map to `ChatMessageDto[]`. Wrap in `ChatMessagesResponse`.
4. Return `Result.Ok(response)`.

### 6.3 `SendMessageHandler`

Dependencies: `IChatRepository`, `IChatMessageRepository`,
`IUserRepository`, `IChatNotificationService`

Accepts: `int currentUserId`, `int teacherId`, `SendMessageRequest request`

This handler executes the get-or-create chat logic and delivers real-time
notification. All DB writes run within the same EF Core scope.

**Step 1 — Self-message guard:**
```csharp
if (currentUserId == teacherId)
    return Result.Fail(ErrorCodes.CannotMessageSelf, "...");
```

**Step 2 — Verify target user exists:**
```csharp
var target = await userRepo.GetByIdAsync(teacherId);
if (target == null)
    return Result.Fail(ErrorCodes.TeacherNotFound, "...");
```

Note: the target does NOT need to have role `Insegnante` — see domain
rule 2.1. The route is named `{teacherId}` by convention but is not
role-restricted at the application level.

**Step 3 — Get or create chat:**
```csharp
var chat = await chatRepo.GetByParticipantsAsync(currentUserId, teacherId);
if (chat == null)
{
    chat = await chatRepo.CreateAsync(new Chat
    {
        StudentId      = currentUserId,
        TeacherId      = teacherId,
        CreatedAt      = DateTime.UtcNow,
        LastMessageAt  = DateTime.UtcNow
    });
}
```

**Step 4 — Save message:**
```csharp
var message = await messageRepo.CreateAsync(new ChatMessage
{
    ChatId    = chat.Id,
    SenderId  = currentUserId,
    Contenuto = request.Contenuto,
    Letto     = false,
    CreatedAt = DateTime.UtcNow
});
```

**Step 5 — Update chat.last_message_at:**
```csharp
await chatRepo.UpdateLastMessageAtAsync(chat.Id, DateTime.UtcNow);
```

**Step 6 — Determine recipient and push real-time notification:**
```csharp
// The recipient is the OTHER participant
int recipientId = (currentUserId == chat.StudentId)
    ? chat.TeacherId
    : chat.StudentId;

// Load sender's nickname for the DTO
var sender = await userRepo.GetByIdAsync(currentUserId);

var dto = new ChatMessageDto(
    Id             : message.Id,
    ChatId         : chat.Id,
    SenderId       : currentUserId,
    SenderNickname : sender!.Nickname,
    Contenuto      : message.Contenuto,
    Letto          : false,
    CreatedAt      : message.CreatedAt
);

// Fire-and-forget — do not await; do not block on SignalR delivery
_ = notificationService.NotifyNewMessageAsync(recipientId, dto);
```

**Step 7 — Return:**
```csharp
return Result.Ok(dto);
```

### 6.4 `MarkMessagesReadHandler`

Dependencies: `IChatMessageRepository`, `IChatRepository`,
`IChatNotificationService`

Accepts: `int chatId`, `int currentUserId`

Note: participant check performed by controller.

Logic:
1. Load chat: `IChatRepository.GetByIdAsync(chatId)`.
   If null → `Result.Fail(ErrorCodes.ChatNotFound, "...")`.
2. Bulk mark as read:
   ```csharp
   int updated = await messageRepo.MarkAllReadAsync(chatId, currentUserId);
   ```
3. If `updated > 0`: notify the other participant (the message sender) that
   their messages were read:
   ```csharp
   int otherUserId = (currentUserId == chat.StudentId)
       ? chat.TeacherId
       : chat.StudentId;
   _ = notificationService.NotifyMessagesReadAsync(otherUserId, chatId);
   ```
4. Return `Result.Ok(true)`.

---

## SECTION 7 — INFRASTRUCTURE LAYER: IMPLEMENTATIONS

### 7.1 `ChatRepository`

File: `MusicApp.Infrastructure/Repositories/ChatRepository.cs`

`GetByUserAsync`:
```csharp
context.Chats
    .Include(c => c.Student)
    .Include(c => c.Teacher)
    .Where(c => c.StudentId == userId || c.TeacherId == userId)
    .OrderByDescending(c => c.LastMessageAt)
    .AsNoTracking()
    .ToListAsync()
```

`GetByParticipantsAsync`:
```csharp
context.Chats
    .FirstOrDefaultAsync(c =>
        c.StudentId == studentId && c.TeacherId == teacherId)
```

`UpdateLastMessageAtAsync`:
```csharp
await context.Chats
    .Where(c => c.Id == chatId)
    .ExecuteUpdateAsync(s =>
        s.SetProperty(c => c.LastMessageAt, lastMessageAt));
```

`CreateAsync` and `GetByIdAsync`: standard EF Core patterns.

### 7.2 `ChatMessageRepository`

File: `MusicApp.Infrastructure/Repositories/ChatMessageRepository.cs`

`GetPagedAsync`:
```csharp
var query = context.ChatMessages
    .Include(m => m.Sender)
    .Where(m => m.ChatId == chatId)
    .OrderByDescending(m => m.CreatedAt);

var total    = await query.CountAsync();
var messages = await query
    .Skip((page - 1) * pageSize)
    .Take(pageSize)
    .AsNoTracking()
    .ToListAsync();

return (messages, total);
```

`GetLastMessageAsync`:
```csharp
// EF Core: truncate in memory after fetching (MariaDB SUBSTRING via raw query
// or just truncate in C# — the TEXT field is fetched but we only expose 100 chars)
var msg = await context.ChatMessages
    .Where(m => m.ChatId == chatId)
    .OrderByDescending(m => m.CreatedAt)
    .AsNoTracking()
    .FirstOrDefaultAsync();

if (msg == null) return null;
msg.Contenuto = msg.Contenuto.Length > 100
    ? msg.Contenuto[..100]
    : msg.Contenuto;
return msg;
```

`GetUnreadCountAsync`:
```csharp
context.ChatMessages
    .CountAsync(m =>
        m.ChatId == chatId &&
        m.SenderId != excludeUserId &&
        !m.Letto)
```

`MarkAllReadAsync`:
```csharp
return await context.ChatMessages
    .Where(m =>
        m.ChatId == chatId &&
        m.SenderId != excludeUserId &&
        !m.Letto)
    .ExecuteUpdateAsync(s =>
        s.SetProperty(m => m.Letto, true));
```

`ExecuteUpdateAsync` returns the count of updated rows — return it directly.

`CreateAsync`: standard add + `SaveChangesAsync`.

---

## SECTION 8 — WEB LAYER: SIGNALR

### 8.1 `ChatHub`

File: `MusicApp.Web/Hubs/ChatHub.cs`

```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MusicApp.Application.Interfaces;

namespace MusicApp.Web.Hubs;

[Authorize]  // requires valid JWT
public class ChatHub : Hub
{
    private readonly IChatRepository _chatRepo;

    public ChatHub(IChatRepository chatRepo)
        => _chatRepo = chatRepo;

    // Called automatically when a client connects.
    // Adds the connection to the user's personal group.
    public override async Task OnConnectedAsync()
    {
        var userId = GetUserId();
        if (userId.HasValue)
            await Groups.AddToGroupAsync(
                Context.ConnectionId, $"user_{userId.Value}");

        await base.OnConnectedAsync();
    }

    // Called automatically when a client disconnects.
    // No explicit cleanup needed — SignalR removes the connection from all groups.
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await base.OnDisconnectedAsync(exception);
    }

    // Client joins a chat group to receive typing indicators.
    // Validates that the caller is a participant before joining.
    public async Task JoinChat(int chatId)
    {
        var userId = GetUserId();
        if (userId == null) return;

        var chat = await _chatRepo.GetByIdAsync(chatId);
        if (chat == null) return;
        if (chat.StudentId != userId.Value && chat.TeacherId != userId.Value)
            return;  // silently reject unauthorized join

        await Groups.AddToGroupAsync(
            Context.ConnectionId, $"chat_{chatId}");
    }

    // Client leaves the chat group.
    public async Task LeaveChat(int chatId)
    {
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId, $"chat_{chatId}");
    }

    // Client broadcasts that they started typing.
    // Sends to all connections in the chat group EXCEPT the caller.
    public async Task StartTyping(int chatId)
    {
        var userId = GetUserId();
        if (userId == null) return;

        var nickname = Context.User?.FindFirst("nickname")?.Value ?? "Unknown";

        await Clients
            .GroupExcept($"chat_{chatId}", Context.ConnectionId)
            .SendAsync("UserTyping", chatId, nickname);
    }

    // Client broadcasts that they stopped typing.
    public async Task StopTyping(int chatId)
    {
        var userId = GetUserId();
        if (userId == null) return;

        var nickname = Context.User?.FindFirst("nickname")?.Value ?? "Unknown";

        await Clients
            .GroupExcept($"chat_{chatId}", Context.ConnectionId)
            .SendAsync("UserStoppedTyping", chatId, nickname);
    }

    // Helper: extract userId from JWT claims
    private int? GetUserId()
    {
        var sub = Context.User?.FindFirst("sub")?.Value;
        return int.TryParse(sub, out var id) ? id : null;
    }
}
```

### 8.2 `SignalRChatNotificationService`

File: `MusicApp.Web/Services/SignalRChatNotificationService.cs`

Implements `IChatNotificationService` using `IHubContext<ChatHub>`.

```csharp
using Microsoft.AspNetCore.SignalR;
using MusicApp.Application.DTOs;
using MusicApp.Application.Interfaces;
using MusicApp.Web.Hubs;

namespace MusicApp.Web.Services;

public class SignalRChatNotificationService : IChatNotificationService
{
    private readonly IHubContext<ChatHub> _hubContext;

    public SignalRChatNotificationService(IHubContext<ChatHub> hubContext)
        => _hubContext = hubContext;

    public async Task NotifyNewMessageAsync(int recipientUserId, ChatMessageDto message)
    {
        await _hubContext.Clients
            .Group($"user_{recipientUserId}")
            .SendAsync("ReceiveMessage", message);
    }

    public async Task NotifyMessagesReadAsync(int recipientUserId, int chatId)
    {
        await _hubContext.Clients
            .Group($"user_{recipientUserId}")
            .SendAsync("MessagesRead", chatId);
    }
}
```

---

## SECTION 9 — WEB LAYER: CONTROLLER

### 9.1 `ChatsController`

File: `MusicApp.Web/Controllers/ChatsController.cs`
Route prefix: `/api/chats`
All endpoints require `[Authorize]` (default policy).
Injects: `GetMyChatsHandler`, `GetChatMessagesHandler`, `SendMessageHandler`,
`MarkMessagesReadHandler`, `IChatRepository`

---

#### `GET /api/chats` — `[Authorize]`

1. Extract `userId`.
2. Call `GetMyChatsHandler(userId)`.
3. Return `200 OK` with `ChatSummaryDto[]`.

---

#### `GET /api/chats/{id:int}/messages` — `[Authorize]` + inline participant check

Query string bound to `MessageQuery`.

1. Extract `userId`.
2. Load chat: `IChatRepository.GetByIdAsync(id)`.
   If null → 404.
3. Inline participant check (domain rule 2.3):
   ```csharp
   if (chat.StudentId != userId
       && chat.TeacherId != userId
       && !User.HasClaim("role", "Admin"))
       return StatusCode(403, new ApiError(ErrorCodes.Forbidden, "..."));
   ```
4. Clamp `MessageQuery.PageSize` to max 50.
5. Call `GetChatMessagesHandler(id, query.Page, query.PageSize)`.
6. Return `200 OK` with `ChatMessagesResponse`.

---

#### `POST /api/chats/{teacherId:int}/messages` — `[Authorize]`

ROUTING NOTE: `{teacherId:int}` would conflict with `{id:int}` in
`GET /api/chats/{id:int}/messages` if the route segment is positionally
the same AND the HTTP method differs. ASP.NET Core resolves by HTTP method
first, so GET vs POST avoids the conflict. However, the sub-path
`/messages` makes these unambiguous regardless. No additional constraint
is needed.

1. Validate `SendMessageRequest` (FluentValidation auto-runs).
2. Extract `currentUserId`.
3. Call `SendMessageHandler(currentUserId, teacherId, request)`.
4. On failure:
   - `CANNOT_MESSAGE_SELF` → 422
   - `TEACHER_NOT_FOUND` → 404
5. Return `201 Created` with `ChatMessageDto`.

---

#### `POST /api/chats/{id:int}/read` — `[Authorize]` + inline participant check

1. Extract `userId`.
2. Load chat: `IChatRepository.GetByIdAsync(id)`.
   If null → 404.
3. Inline participant check.
4. Call `MarkMessagesReadHandler(id, userId)`.
5. On failure: `CHAT_NOT_FOUND` → 404.
6. Return `204 No Content`.

---

## SECTION 10 — PROGRAM.CS UPDATES

Add the following. Do not modify existing registrations.

### 10.1 Service registration (before `app.Build()`)

```csharp
// Phase 6 — SignalR
builder.Services.AddSignalR();

// Phase 6 — Chat repositories and notification service
// (append to AddInfrastructure)
services.AddScoped<IChatRepository, ChatRepository>();
services.AddScoped<IChatMessageRepository, ChatMessageRepository>();

// (register in Web Program.cs directly — not in AddInfrastructure,
//  because SignalRChatNotificationService lives in the Web project)
builder.Services.AddScoped<IChatNotificationService,
                            SignalRChatNotificationService>();
```

### 10.2 Application DI extension (append to `AddApplication`)

```csharp
services.AddScoped<GetMyChatsHandler>();
services.AddScoped<GetChatMessagesHandler>();
services.AddScoped<SendMessageHandler>();
services.AddScoped<MarkMessagesReadHandler>();
```

### 10.3 JWT bearer: query-string token for SignalR

SignalR JavaScript client sends the JWT as a query parameter
`?access_token=...` rather than an `Authorization: Bearer` header (browser
WebSocket APIs do not support custom headers). Configure the JWT bearer
middleware to accept the token from this query parameter on SignalR routes.

Update the existing `AddJwtBearer` call in `Program.cs` to add the
`Events` configuration block:

```csharp
.AddJwtBearer(options =>
{
    // ... existing TokenValidationParameters stay unchanged ...

    // Add this block for SignalR:
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;

            if (!string.IsNullOrEmpty(accessToken)
                && path.StartsWithSegments("/hubs/chat"))
            {
                context.Token = accessToken;
            }

            return Task.CompletedTask;
        }
    };
});
```

### 10.4 Hub endpoint mapping (after `app.Build()`)

Add after `app.MapControllers()` and before `app.Run()`:

```csharp
app.MapHub<ChatHub>("/hubs/chat");
```

### 10.5 CORS (if applicable)

If CORS is configured for the API, ensure the SignalR hub URL is also
allowed. Add or update the CORS policy to include WebSocket upgrade support:

```csharp
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins("http://localhost:3000") // adjust for your dev origin
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();  // required for SignalR
    });
});
```

Call `app.UseCors()` BEFORE `app.UseAuthentication()` and
`app.UseRouting()`. If CORS was not previously configured, add it. If it
was already configured, add `AllowCredentials()` and the origin if missing.

---

## SECTION 11 — SIGNALR CLIENT CONTRACT

Document the following in a `SIGNALR_CONTRACT.md` file at the solution
root. This file is consumed by the frontend developer:

```markdown
# ChatHub — SignalR Client Contract

## Connection
URL: /hubs/chat
Auth: JWT passed as query parameter: ?access_token={token}

## Client → Server methods

| Method | Parameters | Description |
|---|---|---|
| JoinChat | chatId: int | Join typing-indicator group for a chat |
| LeaveChat | chatId: int | Leave the typing-indicator group |
| StartTyping | chatId: int | Broadcast that this user is typing |
| StopTyping | chatId: int | Broadcast that this user stopped typing |

## Server → Client events

| Event | Payload | Description |
|---|---|---|
| ReceiveMessage | ChatMessageDto | New message delivered to a participant |
| MessagesRead | chatId: int | The other participant read all messages |
| UserTyping | chatId: int, nickname: string | A user started typing |
| UserStoppedTyping | chatId: int, nickname: string | A user stopped typing |

## ChatMessageDto shape
{
  id: number,
  chatId: number,
  senderId: number,
  senderNickname: string,
  contenuto: string,
  letto: boolean,
  createdAt: string (ISO 8601)
}
```

---

## SECTION 12 — VALIDATION CHECKLIST

Before declaring Phase 6 complete, verify every item:

- [ ] `dotnet build` passes with 0 errors across all 4 projects
- [ ] `GET /api/chats` without JWT returns 401
- [ ] `GET /api/chats` returns only chats where current user is a participant
- [ ] `GET /api/chats` returns chats ordered by `last_message_at` descending
- [ ] `UnreadCount` in ChatSummaryDto reflects messages from the other
      participant with `letto = false`
- [ ] `LastMessage` is truncated to 100 characters in the list response
- [ ] `POST /api/chats/{teacherId}/messages` to a non-existent user returns 404
- [ ] `POST /api/chats/{teacherId}/messages` where teacherId == currentUserId
      returns 422 (`CANNOT_MESSAGE_SELF`)
- [ ] `POST /api/chats/{teacherId}/messages` with an empty body returns 400
      (FluentValidation)
- [ ] `POST /api/chats/{teacherId}/messages` creates a new Chat row if one
      did not exist (verify in DB)
- [ ] `POST /api/chats/{teacherId}/messages` on an existing chat appends a
      message without creating a duplicate Chat row (UNIQUE constraint holds)
- [ ] `chat.last_message_at` is updated on every new message
- [ ] `GET /api/chats/{id}/messages` by a non-participant returns 403
- [ ] `GET /api/chats/{id}/messages` by Admin returns 200 (admin bypass)
- [ ] `GET /api/chats/{id}/messages` returns messages in descending CreatedAt order
- [ ] `GET /api/chats/{id}/messages?page=2&pageSize=5` returns the correct
      slice and TotalCount
- [ ] `POST /api/chats/{id}/read` by a non-participant returns 403
- [ ] `POST /api/chats/{id}/read` marks only messages from the OTHER
      participant as read (not the caller's own messages)
- [ ] After `POST /api/chats/{id}/read`, the UnreadCount in
      `GET /api/chats` returns 0 for that chat
- [ ] SignalR hub `/hubs/chat` requires a valid JWT to connect
      (connection without token is rejected)
- [ ] Connection to hub adds the socket to `"user_{userId}"` group
      automatically on `OnConnectedAsync`
- [ ] Calling `JoinChat(chatId)` with a chatId where the user is NOT a
      participant does NOT add them to the group (silent rejection)
- [ ] `StartTyping` broadcasts `UserTyping` to all group members EXCEPT
      the caller (`GroupExcept` used)
- [ ] `SignalRChatNotificationService` sends `ReceiveMessage` to
      `"user_{recipientId}"` group, not to the chat group
- [ ] CORS `AllowCredentials()` is configured if CORS is enabled
      (SignalR WebSocket handshake requires it)

---

## SECTION 13 — OUT OF SCOPE FOR THIS PHASE

Do NOT implement any of the following:

- Message deletion or editing — not planned for this app
- File or image attachments — not planned
- Message search — not planned
- Push notifications (browser/mobile) for messages — the
  `messaggio_ricevuto` notification type exists in the `notifications`
  table but its dispatch via the notification system is Phase 7
- Redis backplane for SignalR (`AddStackExchangeRedis`) — single-server
  in-memory transport is sufficient; scaling is a Phase 9 concern
- Read receipts per-message (only bulk per-chat is supported)
- Admin chat viewing via Razor Pages — that is a Phase 8 UI concern;
  the `GET /api/chats/{id}/messages` admin bypass covers API access
- `OnlineStatus` / presence tracking — not planned for this app
- Message delivery confirmation (ACK) — not planned