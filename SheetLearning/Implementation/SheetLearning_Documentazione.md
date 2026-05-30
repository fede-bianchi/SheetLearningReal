# SheetLearning — Documentazione Tecnica Completa

Piattaforma per l'apprendimento musicale con esercizi interattivi, lezioni con insegnanti, forum community e sistema di pagamento Stripe.

---

## Indice

1. [Architettura](#1-architettura)
2. [Stack Tecnologico](#2-stack-tecnologico)
3. [Autenticazione e Autorizzazione](#3-autenticazione-e-autorizzazione)
4. [API Endpoints (per area)](#4-api-endpoints)
5. [SignalR Hubs (Real-time)](#5-signalr-hubs)
6. [Background Jobs](#6-background-jobs)
7. [Database — Entità e Relazioni](#7-database)
8. [Sistema di Pagamento (Stripe)](#8-sistema-di-pagamento)
9. [Sistema di Chat](#9-sistema-di-chat)
10. [Sistema Notifiche](#10-sistema-notifiche)
11. [Esercizi e Algoritmo FSRS](#11-esercizi-e-fsrs)
12. [Rate Limiting e Middleware](#12-rate-limiting)
13. [Cache e Performance](#13-cache)
14. [Configurazione (appsettings.json)](#14-configurazione)
15. [Avvio Rapido (Sviluppo)](#15-avvio-rapido)
16. [Swagger (Test Endpoint)](#16-swagger)

---

## 1. Architettura

**Clean Architecture** con 4 progetti .NET 10:

```
MusicApp.sln
├── MusicApp.Domain/          # Entità (domain models, no dipendenze)
├── MusicApp.Application/     # Interfacce, DTO, Handler (Use Cases), Validatori
├── MusicApp.Infrastructure/  # Repository EF Core, JWT, Argon2, Stripe, Email, Job
└── MusicApp.Web/             # Controller API, Razor Pages, Hubs SignalR, Middleware
```

**Pattern**: CQRS-like con Handler monouso (`HandleAsync`). Ogni operazione ha la sua classe handler iniettata come Scoped.

---

## 2. Stack Tecnologico

| Layer | Tecnologia |
|-------|-----------|
| **Runtime** | .NET 10 |
| **Database** | MariaDB 11.x (via Pomelo.EntityFrameworkCore.MySql) |
| **Auth** | JWT Bearer (HS256) + Microsoft OAuth 2.0 |
| **Password Hashing** | Argon2id |
| **Frontend** | Razor Pages + Tailwind CSS CDN + Vanilla JS + Material Symbols |
| **Real-time** | SignalR (+ Redis backplane opzionale) |
| **Caching** | In-Memory (MemoryCache) |
| **Pagamenti** | Stripe.net 47.4.0 |
| **Email** | MailKit 4.11 (SMTP) |
| **Validazione** | FluentValidation |
| **Rate Limiting** | ASP.NET Built-in FixedWindow |

---

## 3. Autenticazione e Autorizzazione

### JWT Flow

```
POST /api/auth/login → JwtService.GenerateAccessToken() + GenerateRefreshToken()
                         → cookie HttpOnly "access_token" (15 min)
                         → cookie HttpOnly "refresh_token" (30 giorni)
POST /api/auth/refresh → ruota entrambi i token
POST /api/auth/logout  → cancella sessione DB + clear cookie
```

**Claims nell'access token**: `sub` (userId), `email`, `nickname`, `role`, `plan`, `is_active`, `jti`

### Microsoft OAuth (opzionale)

Richiede `Microsoft:ClientId` e `Microsoft:ClientSecret` in appsettings. Due entry point:
- `GET /api/auth/login-microsoft` — login utenti esistenti
- `GET /api/auth/register-microsoft?role=` — registrazione nuovi utenti

### Policy di Autorizzazione (11 policy)

| Policy | Come funziona |
|--------|-------------|
| `Default` | Autenticato + `is_active=True` |
| `IsTeacher` | Role claim = "Insegnante" |
| `IsAdmin` | Role claim = "Admin" |
| `OwnerOrAdmin` | Resource-based: userId match o Admin |
| `TeacherOwnsSlot` | Insegnante + proprietario dello slot |
| `TeacherOwnsBooking` | Insegnante + proprietario della prenotazione |
| `StudentOwnsBooking` | Studente + proprietario della prenotazione |
| `BookingParticipant` | Studente O insegnante della prenotazione |
| `TeacherManagesStudent` | Insegnante ha prenotazioni con lo studente |
| `RatingWindow` | Solo su lezioni completate entro 48h |
| `CanDeleteOwnAccount` | Qualsiasi ruolo tranne Admin |

---

## 4. API Endpoints

### 4.1 Auth (`/api/auth`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `POST` | `/register` | Anon | Registra nuovo utente (email+password) |
| `POST` | `/login` | Anon | Login con credenziali |
| `GET` | `/login-microsoft` | Anon | Avvia login Microsoft |
| `GET` | `/register-microsoft?role=` | Anon | Avvia registrazione Microsoft |
| `GET` | `/external-login-callback` | Anon | Callback OAuth Microsoft |
| `POST` | `/refresh` | Anon | Rinnova token JWT |
| `POST` | `/logout` | Auth | Logout singola sessione |
| `POST` | `/logout-all` | Auth | Logout tutte le sessioni |

### 4.2 Users (`/api/users`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/me` | Auth | Profilo completo |
| `PATCH` | `/me` | Auth | Modifica profilo |
| `PATCH` | `/me/password` | Auth | Cambia password |
| `DELETE` | `/me` | CanDelete | Elimina account |
| `GET` | `/{id}/public` | Anon | Profilo pubblico utente |
| `GET` | `/me/dashboard` | Auth | Dashboard (saldo, lezioni, piano) |
| `GET` | `/me/progress` | Auth | Progresso livelli |
| `GET` | `/me/best-scores` | Auth | Migliori punteggi |
| `GET` | `/me/attempts` | Auth | Storico tentativi |
| `GET` | `/me/bundle-purchases` | Auth | Pacchetti lezioni acquistati |
| `GET` | `/me/subscription` | Auth | Abbonamento attivo |
| `GET` | `/me/payments` | Auth | Storico pagamenti |
| `GET` | `/me/fsrs-analytics` | Auth | Statistiche algoritmo FSRS |

### 4.3 Levels (`/api/levels`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/` | Auth | Tutti i livelli con progresso |
| `GET` | `/exercise/{id}` | Auth | Livelli per tipo esercizio |
| `GET` | `/{id}` | Auth | Dettaglio singolo livello |

### 4.4 Attempts (`/api/attempts`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `POST` | `/` | Auth | Salva risultato tentativo |

### 4.5 Exercise Types (`/api/exercise-types`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/` | Anon | Lista tipi esercizio (Note, Accordi, Ritmo) |

### 4.6 Forum Posts

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/api/posts?page=&pageSize=&orderBy=` | Anon | Lista post (paginata) |
| `GET` | `/api/posts/{id}` | Anon | Dettaglio post + commenti |
| `POST` | `/api/posts` | Auth | Crea nuovo post |
| `PUT` | `/api/posts/{id}` | OwnerOrAdmin | Modifica post |
| `DELETE` | `/api/posts/{id}` | OwnerOrAdmin | Elimina post |

### 4.7 Comments

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/api/posts/{postId}/comments` | Anon | Commenti di un post |
| `POST` | `/api/posts/{postId}/comments` | Auth | Crea commento (o risposta) |
| `PUT` | `/api/comments/{id}` | OwnerOrAdmin | Modifica commento |
| `DELETE` | `/api/comments/{id}` | OwnerOrAdmin | Elimina commento |

### 4.8 Votes (`/api/votes`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `POST` | `/` | Auth | Vota (up/down) post o commento |
| `DELETE` | `/` | Auth | Rimuovi voto |

### 4.9 Teachers (`/api/teachers`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/` | Anon | Lista insegnanti (filtrabile) |
| `GET` | `/{id}` | Anon | Profilo pubblico insegnante |
| `GET` | `/me` | IsTeacher | Mio profilo insegnante |
| `PUT` | `/me` | IsTeacher | Aggiorna profilo insegnante |
| `PUT` | `/me/categories` | IsTeacher | Imposta categorie |
| `GET` | `/{id}/slots` | Auth | Slot disponibili insegnante |
| `GET` | `/me/slots` | IsTeacher | Miei slot |
| `POST` | `/me/slots` | IsTeacher | Crea nuovo slot |
| `DELETE` | `/me/slots/{id}` | TeacherOwnsSlot | Elimina slot |
| `GET` | `/me/students` | IsTeacher | Miei studenti |
| `GET` | `/me/students/{id}` | TeacherManagesStudent | Dettaglio studente |
| `GET` | `/me/students/{id}/bookings` | TeacherManagesStudent | Prenotazioni studente |

### 4.10 Bookings (`/api/bookings`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/` | Auth | Mie prenotazioni |
| `GET` | `/{id}` | BookingParticipant | Dettaglio prenotazione |
| `POST` | `/` | Auth | Crea prenotazione (consuma lezione) |
| `PATCH` | `/{id}/confirm` | TeacherOwnsBooking | Conferma prenotazione |
| `PATCH` | `/{id}/cancel` | Auth | Cancella prenotazione |
| `PATCH` | `/{id}/complete` | TeacherOwnsBooking | Completa lezione |
| `POST` | `/{id}/rating` | RatingWindow | Valuta lezione (1-5 stelle) |

### 4.11 Lesson Bundles (`/api/lesson-bundles`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/` | Anon | Pacchetti lezioni attivi |

### 4.12 Payments (`/api/payments`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `POST` | `/checkout/pro` | Auth | Checkout Stripe piano Pro (10 lezioni, €29.99) |
| `POST` | `/checkout/ultra` | Auth | Checkout Stripe piano Ultra (20 lezioni, €49.99) |
| `POST` | `/checkout/bundle/{id}` | Auth | Checkout Stripe pacchetto lezioni |
| `POST` | `/{id}/confirm` | Auth | Conferma manuale pagamento (fallback) |

### 4.13 Subscriptions (`/api/subscriptions`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `POST` | `/cancel` | Auth | Cancella abbonamento attivo |

### 4.14 Chat (`/api/chats`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/` | Auth | Mie chat |
| `GET` | `/{id}/messages` | Auth | Messaggi di una chat |
| `POST` | `/{teacherId}/messages` | Auth | Invia messaggio (crea chat se nuova) |
| `POST` | `/{id}/read` | Auth | Segna messaggi come letti |

### 4.15 Notifications (`/api/notifications`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/unread-count` | Auth | Conteggio non lette |
| `GET` | `/` | Auth | Lista notifiche (paginata) |
| `POST` | `/{id}/read` | Auth | Segna come letta |
| `POST` | `/read-all` | Auth | Segna tutte come lette |
| `POST` | `/{id}/archive` | Auth | Archivia notifica |

### 4.16 Webhooks (`/api/webhooks`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `POST` | `/stripe` | Anon | Riceve eventi Stripe (checkout.completed/expired) |

### 4.17 Admin Users (`/api/admin/users`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/` | IsAdmin | Lista utenti (admin view) |
| `GET` | `/{id}` | IsAdmin | Dettaglio utente |
| `PATCH` | `/{id}/ban` | IsAdmin | Ban utente |
| `PATCH` | `/{id}/unban` | IsAdmin | Sban utente |
| `PATCH` | `/{id}/warn` | IsAdmin | Warning utente |
| `PATCH` | `/{id}/role` | IsAdmin | Cambia ruolo |
| `DELETE` | `/{id}` | IsAdmin | Elimina utente |

### 4.18 Admin Content

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `DELETE` | `/api/admin/posts/{id}` | IsAdmin | Elimina post (moderazione) |
| `DELETE` | `/api/admin/comments/{id}` | IsAdmin | Elimina commento (moderazione) |
| `GET` | `/api/admin/moderation-logs` | IsAdmin | Log moderazione |

### 4.19 Admin Stats (`/api/admin/stats`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/overview` | IsAdmin | Panoramica piattaforma |
| `GET` | `/revenue` | IsAdmin | Statistiche ricavi |
| `GET` | `/level-completion` | IsAdmin | Completamento livelli |

### 4.20 Admin Bundles (`/api/admin/lesson-bundles`)

| Metodo | Route | Auth | Descrizione |
|--------|-------|------|-------------|
| `GET` | `/` | IsAdmin | Tutti i bundle |
| `POST` | `/` | IsAdmin | Crea bundle |
| `PUT` | `/{id}` | IsAdmin | Aggiorna bundle |
| `PATCH` | `/{id}/toggle` | IsAdmin | Attiva/disattiva bundle |

---

## 5. SignalR Hubs

### ChatHub (`/hubs/chat`)
- **Auth**: JWT via `access_token` query parameter
- **Gruppi**: `user_{userId}` (connessione), `chat_{chatId}` (chat room)
- **Metodi server**: `JoinChat`, `LeaveChat`, `StartTyping`, `StopTyping`
- **Eventi client**: `ReceiveMessage`, `MessagesRead`, `UserTyping`, `UserStoppedTyping`

### NotificationHub (`/hubs/notifications`)
- **Auth**: JWT via `access_token` query parameter
- **Gruppi**: `notif_user_{userId}`
- **Eventi client**: `ReceiveNotification`, `UnreadCountUpdated`

---

## 6. Background Jobs

### SubscriptionExpiryJob (ogni 24 ore)
1. Trova abbonamenti scaduti (`DataFine < oggi`) → li disattiva e degrada utente a `PlanId=1` (Standard)
2. Trova abbonamenti in scadenza tra 7 giorni → invia notifica "abbonamento in scadenza"

### BundleExpiryJob (ogni 24 ore)
Trova pacchetti lezioni in scadenza tra 7 giorni (con lezioni residue) → invia notifica "bundle in scadenza"

---

## 7. Database

### Schema Entità (27 tabelle)

**Utenti e Autenticazione:**
- `roles` — Ruoli (Id, Nome): Admin=1, Insegnante=2, Utente Pro=3, Utente=4, Utente Ultra=5
- `plans` — Piani (Id, Nome, PrezzoMensile, NumeroLezioni): Standard=1, Pro=2, Ultra=3
- `users` — Utenti (tutti i campi profilo)
- `sessions` — Sessioni refresh token

**Esercizi:**
- `exercise_types` — Tipi esercizio (Note Reading=1, Chord Reading=2, Rhythm=3)
- `clefs` — Chiavi musicali
- `levels` — Livelli (per tipo esercizio × chiave), con `PunteggioMinimoSblocco`
- `user_level_progress` — Progresso livelli per utente
- `attempts` — Tentativi esercizio (con tempo risposta, difficoltà, input source)
- `attempt_errors` — Errori individuali nei tentativi
- `best_scores` — Migliori punteggi per utente × tipo esercizio

**Forum:**
- `posts` — Post forum
- `comments` — Commenti (con `parent_comment_id` per risposte annidate)
- `votes` — Voti (upvote/downvote) su post o commenti

**Lezioni:**
- `teacher_profiles` — Profili insegnanti (bio, specializzazioni, visibilità)
- `teacher_categories` — Categorie insegnanti (Principiante/Intermedio/Avanzato)
- `lesson_slots` — Slot orari disponibili
- `lesson_bookings` — Prenotazioni lezioni (stati: proposta, confermata, completata, cancellata)
- `lesson_ratings` — Valutazioni lezioni (1-5)
- `lesson_bundles` — Pacchetti lezioni in vendita
- `lesson_bundle_purchases` — Acquisti pacchetti (con lezioni usate/rimanenti)

**Pagamenti:**
- `payments` — Storico pagamenti (con stato, metodo, riferimento esterno Stripe)
- `subscriptions` — Abbonamenti attivi (con data inizio/fine, rinnovo)

**Comunicazione:**
- `chats` — Chat studente↔insegnante
- `chat_messages` — Messaggi chat (con flag letto/non letto)
- `notifications` — Notifiche utente (con tipo, target, archiviazione)

**Admin:**
- `moderation_logs` — Log azioni moderazione

### Relazioni Chiave

```
User ──→ Role (FK role_id)
User ──→ Plan (FK plan_id)
User ──→ TeacherProfile (1:1)
User ──→ Session (1:N)
User ──→ Payment (1:N)
User ──→ Subscription (1:N)
User ──→ LessonBundlePurchase (1:N)
User ──→ Attempt (1:N)
User ──→ Post (1:N)
User ──→ Comment (1:N)

LessonBooking ──→ Student (FK student_id)
LessonBooking ──→ Teacher (FK teacher_id)
LessonBooking ──→ LessonSlot (FK slot_id)
LessonBooking ──→ LessonBundlePurchase (FK bundle_purchase_id)

Chat ──→ Student (FK)
Chat ──→ Teacher (FK)
ChatMessage ──→ Chat (FK chat_id)
ChatMessage ──→ Sender (FK sender_id)

Notification ──→ User (FK user_id)
```

---

## 8. Sistema di Pagamento (Stripe)

### Flusso Completo

```
1. Utente clicca "Compra Pro" → POST /api/payments/checkout/pro
2. CreateProCheckoutHandler:
   - Crea Payment (Stato=pending)
   - Chiama StripeService.CreateCheckoutSessionAsync()
     → Crea sessione Stripe con metadata: userId, tipo, bundleId
   - Salva sessionId come RiferimentoEsterno sul Payment
   - Ritorna URL di checkout Stripe
3. Utente paga su Stripe Checkout
4. Stripe invia webhook checkout.session.completed → POST /api/webhooks/stripe
5. HandleStripeWebhookHandler.ProcessCompletedSessionAsync():
   - Cerca Payment per RiferimentoEsterno (= session.Id)
   - Se completato ma senza subscription/bundle → riprocessa (recovery)
   - Estrae metadata (userId, tipo, bundleId) dalla sessione Stripe
   - Pro/Ultra: crea Subscription (30gg) + LessonBundlePurchase (10 o 20 lezioni)
     Aggiorna user.PlanId e user.RoleId
   - Bundle: crea LessonBundlePurchase + aggiunge lezioni al contatore
   - Segna Payment come "completed" DOPO il provisioning
6. Profilo mostra nuovo piano, lezioni disponibili
```

### Fallback Manuale
Se il webhook non arriva: `POST /api/payments/{id}/confirm` richiama `ProcessCompletedSessionAsync` direttamente.

### Prezzi (configurabili in appsettings.json)
| Piano | Prezzo | Lezioni |
|-------|--------|---------|
| Pro | €29.99 | 10 |
| Ultra | €49.99 | 20 |
| Guadagno insegnante | €15.00 | per lezione |

---

## 9. Sistema di Chat

### Flusso

```
1. Studente apre chat con insegnante → POST /api/chats/{teacherId}/messages
2. SendMessageHandler:
   - Cerca chat esistente (studente, insegnante)
   - Se non esiste → crea nuova Chat
   - Crea ChatMessage
   - Segna tutti i messaggi precedenti come letti (per il sender)
   - Invia notifica real-time via SignalR (ChatHub) e notifica push (NotificationHub)
3. ChatHub.JoinChat → unisce l'utente al gruppo chat_{chatId}
4. Messaggi in tempo reale via evento ReceiveMessage
5. Indicatore typing: StartTyping/StopTyping → evento UserTyping
6. Messaggi segnati come letti via POST /api/chats/{id}/read → evento MessagesRead
```

### Repository Chat
`ChatRepository.GetByParticipantsAsync` cerca in entrambe le direzioni (studente A, insegnante B) o (studente B, insegnante A) per evitare chat duplicate.

---

## 10. Sistema Notifiche

### Tipi di Notifica
Messaggi, prenotazioni (proposta/confermata/cancellata/completata), commenti, like, reply, nuovi post, valutazioni, moderazione, scadenza abbonamento/bundle.

### Flusso
```
1. Handler chiama NotificationService.SendAsync(...)
2. NotificationService crea record Notification nel DB
3. NotificationPushService (SignalR) invia evento ReceiveNotification al gruppo notif_user_{userId}
4. Frontend TopBar riceve evento → aggiorna badge contatore
```

---

## 11. Esercizi e FSRS

### Tipi Esercizio
1. **Note Reading** — Riconoscimento note sul pentagramma (chiave di Sol/Basso)
2. **Chord Reading** — Riconoscimento accordi (triadi, settime, estesi)
3. **Rhythm** — Riconoscimento pattern ritmici

### Livelli
Ogni tipo esercizio ha livelli (1-10+) con requisito di sblocco (`PunteggioMinimoSblocco`). I livelli si sbloccano raggiungendo il punteggio richiesto nel livello precedente.

### Algoritmo FSRS
Free Spaced Repetition Scheduler — algoritmo di ripetizione dilazionata per ottimizzare l'apprendimento. Gli endpoint `/me/fsrs-analytics` restituiscono statistiche (difficoltà, stabilità, recall probability).

### Modalità di Gioco
- **Classica**: pentagramma SVG, griglia bottoni nota, feedback immediato
- **Immersiva**: schermo intero, stesso motore di gioco
- **Difficoltà**: Facile (no timer), Medio (timer), Difficile (timer ridotto)

---

## 12. Rate Limiting

| Policy | Limite | Finestra | Uso |
|--------|--------|----------|-----|
| `AuthPolicy` | 10 req | 1 minuto | Endpoint auth |
| `GeneralPolicy` | 30 req | 1 minuto | Tutti gli altri endpoint |

Superamento → HTTP 429 + JSON `{"code":"RATE_LIMIT_EXCEEDED", "title":"Too many requests..."}`

---

## 13. Cache

Implementazione: `MemoryCacheService` (in-memory). Metodi:
- `GetOrCreateAsync<T>(key, factory, ttl)` — con scadenza configurabile
- `Invalidate(key)` — invalida entry singola
- `InvalidateByPrefix(prefix)` — invalida tutte le entry con un prefisso

---

## 14. Configurazione (appsettings.json)

```json
{
  "ConnectionStrings": {
    "Default": "Server=localhost;Port=3306;Database=musicapp;User=musicapp;Password=..."
  },
  "Jwt": {
    "Issuer": "SheetLearning",
    "Audience": "SheetLearning",
    "Secret": "chiave-lunga-almeno-32-caratteri",
    "AccessTokenExpiryMinutes": 15,
    "RefreshTokenExpiryDays": 30
  },
  "Stripe": {
    "SecretKey": "sk_test_...",
    "WebhookSecret": ""
  },
  "Plans": {
    "ProPriceEur": 29.99,
    "UltraPriceEur": 49.99,
    "ProLezioni": 10,
    "UltraLezioni": 20,
    "TeacherEarningPerLesson": 15.00
  },
  "Email": {
    "SmtpHost": "...",
    "SmtpPort": 587,
    "Username": "...",
    "Password": "...",
    "FromAddress": "support@sheetlearning.it"
  },
  "Microsoft": {
    "ClientId": "",
    "ClientSecret": ""
  }
}
```

---

## 15. Avvio Rapido (Sviluppo)

### Prerequisiti
- .NET 10 SDK
- MariaDB 11.x in esecuzione
- Stripe CLI (per test pagamenti)

### Database
```bash
dotnet ef database update --project src/MusicApp.Infrastructure
```

### Avvio App
```powershell
.\start_app.ps1
# oppure
dotnet run --project src/MusicApp.Web/MusicApp.Web.csproj --launch-profile http
```
App: `http://localhost:5254`

### Stripe CLI (per testare pagamenti)
```bash
stripe login
stripe listen --forward-to localhost:5254/api/webhooks/stripe --events checkout.session.completed,checkout.session.expired --skip-verify
```
Il `WebhookSecret` è lasciato vuoto in appsettings per lo sviluppo (salta la verifica della firma).

### Swagger
Vedi sezione successiva.

---

## 16. Swagger

Swagger è disponibile all'URL: **`http://localhost:5254/swagger`**

### Endpoint Swagger UI: `http://localhost:5254/swagger/index.html`

**Per autenticarti su Swagger:**
1. Fai login via `POST /api/auth/login` (si puo usare direttamente Swagger)
2. Copia il valore del campo `accessToken` dalla risposta
3. In alto a destra clicca **Authorize** (lucchetto)
4. Inserisci: `Bearer {il-tuo-token}` e clicca Authorize
5. Ora puoi testare tutti gli endpoint autenticati

**Alternativa**: prendi il cookie `access_token` dal browser dopo il login e usa Swagger UI del browser.

---

## Modello di Dominio Completo

```
┌──────────────────────────────────────────────────────────────┐
│                        SheetLearning                         │
├──────────────────────────────────────────────────────────────┤
│  AUTH       │  EXERCISES   │  FORUM      │  LESSONS          │
│  ─────────  │  ─────────── │  ─────────  │  ──────────────   │
│  Register   │  Note Read   │  Posts      │  Teachers         │
│  Login JWT  │  Chord Read  │  Comments   │  Slots            │
│  MS OAuth   │  Rhythm      │  Votes      │  Bookings         │
│  Refresh    │  Levels      │             │  Ratings          │
│  Sessions   │  Attempts    │             │  Bundles          │
├─────────────┼──────────────┼─────────────┼───────────────────┤
│  PAYMENTS   │  CHAT        │  NOTIFY     │  ADMIN            │
│  ─────────  │  ─────────   │  ─────────  │  ──────────────   │
│  Stripe     │  Real-time   │  Push       │  Users mgmt       │
│  Webhooks   │  SignalR     │  In-app     │  Moderation       │
│  Subscript. │  Typing ind. │  Archive    │  Stats            │
│  Recovery   │  Read status │             │  Bundles mgmt     │
└─────────────┴──────────────┴─────────────┴───────────────────┘
```
