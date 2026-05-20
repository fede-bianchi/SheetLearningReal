# SheetLearning — Riassunto Estetico Pagine

## Design System Globale (Tailwind Config)

**Colori chiave** (definiti in `_TailwindConfigPartial.cshtml`):
- `primary`: #5341cd — `primary-container`: #6c5ce7 — `on-primary-container`: #faf6ff
- `secondary`: #5952af — `secondary-container`: #a19afd
- `tertiary`: #535776 — `tertiary-container`: #6c6f90
- `error`: #ba1a1a — `error-container`: #ffdad6
- `surface`: #f8f9fd — `surface-container-lowest`: #ffffff — `surface-container-low`: #f2f3f7 — `surface-variant`: #e1e2e6
- `background`: #f8f9fd — `on-surface`: #191c1f — `on-surface-variant`: #474554
- `outline`: #787586 — `outline-variant`: #c8c4d7
- `sidebar`: #1B1F3B (blu scuro)

**Tipografia**:
- Display: Plus Jakarta Sans, 48px/32px (mobile), weight 800, letter-spacing -0.03em
- Headline: Plus Jakarta Sans, 24px (md) / 20px (sm), weight 700
- Body: Inter, 16px (lg) / 14px (md), weight 400-500
- Label: Inter, 12px, weight 600, letter-spacing 0.05em

**Bordi**: arrotondati 0.5rem (lg), 0.75rem (xl), 9999px (full — pillole/filtri)

**Spacing**: margin-mobile: 16px, margin-desktop: 40px, gutter: 24px

**Dark mode**: via classe `dark` su `<html>`, toggle salva in localStorage `"theme"`

**Icone**: Material Symbols Outlined (Google Fonts)

**Sidebar**: fissa a sinistra, 280px, bg `#1B1F3B` (sidebar), testo `on-primary-fixed` / `secondary-container`

---

## Layout Principali

### `_Layout.cshtml` (utenti autenticati — studenti e insegnanti)

Struttura:
```
┌─────────────────────────────────────────────────────┐
│ [Sidebar 280px] │ [TopBar sticky]                    │
│   - SheetLearning│   - hamburger (mobile)            │
│   - nav links    │   - search bar                    │
│   - profile      │   - notifiche (dropdown 360px)    │
│                  │   - settings gear                 │
│                  │   - avatar utente (dropdown menu) │
│                  ├───────────────────────────────────┤
│                  │ <main> p-margin-desktop           │
│                  │   @RenderBody()                   │
│                  ├───────────────────────────────────┤
│                  │ <footer>                          │
│                  │   © SheetLearning | Privacy |     │
│                  │   support@sheetlearning.it        │
└─────────────────────────────────────────────────────┘
```

- Body: flex min-h-screen, bg-background, antialiased
- Sidebar dinamicamente scelta: `_SidebarStudent` o `_SidebarTeacher` in base al ruolo
- Main content area: `ml-[280px]` su desktop
- Footer: `bg-surface-container-low`, bordo superiore `outline-variant`, opacità 80%
- Include `auth.js`, SignalR, Tailwind CDN

### `_LayoutPublic.cshtml` (pagine pubbliche: Index, Login, Register)

Struttura:
```
┌───────────────────────────────────────────────────┐
│ <header> sticky, h-14, bg-surface, bordo bottom    │
│   [SheetLearning] [nav link] ... [Login][Register] │
├───────────────────────────────────────────────────┤
│ <main> flex-grow                                   │
│   @RenderBody()                                   │
├───────────────────────────────────────────────────┤
│ <footer>                                          │
│   SheetLearning | Privacy | contact email         │
│   © SheetLearning. Precision Minimalism...        │
└───────────────────────────────────────────────────┘
```

- Max width contenuto: 1440px centrato
- Toggle tema dark/light nell'header (icona `dark_mode`/`light_mode`)
- Stesso sistema colori del layout autenticato

### `_LayoutImmersive.cshtml` (esercizio lettura note immersiva)

- Minimal: solo un `<main>` a schermo intero (h-screen, overflow-hidden)
- Nessuna sidebar, nessuna topbar
- Body: `bg-surface`, `flex`
- Main: `flex-1 w-full h-screen overflow-y-auto`, centrato, padding 16px/40px

### `_SidebarStudent.cshtml`

- 6 voci: Dashboard, Exercises, Forum, Teachers (icona `person_search`), Le Mie Lezioni (icona `school`), Chat
- Footer: Profile (icona `person`)

### `_SidebarTeacher.cshtml`

- 5 voci: Dashboard, My Lessons (icona `calendar_month`), Teacher Profile (icona `badge`), Forum, Chat
- Footer: Profile

### `_SidebarPartial.cshtml` (sidebar generica, non usata direttamente — riferimento)

- 8 voci + Settings: Dashboard, Exercises, Progression, Forum, Teachers, Lessons, Chat, Subscription + Settings

### `_TopBarPartial.cshtml`

- Header: sticky top, h-16, `bg-surface-container-lowest`, bordo inferiore `outline-variant`, z-40
- Barra di ricerca: arrotondata full, icona search dentro, visibile solo sm+
- Campanella notifiche: badge rosso (`bg-error`) con counter, dropdown 360px
- Dropdown notifiche: `rounded-2xl shadow-2xl`, header con "Segna tutte come lette", lista scrollabile max-h-[400px], ogni notifica ha icona in cerchio, titolo, corpo, timestamp, pallino blu se non letta
- Icona impostazioni (gear) → /settings
- Avatar utente: cerchio `bg-secondary-container text-on-secondary-container`, iniziale del nickname, hover ring-2
- Dropdown profilo: 48px sotto l'avatar, mostra nickname + ruolo, link a Profile, Impostazioni, Logout (rosso)

---

## Pagine Pubbliche

### Index.cshtml (Homepage) — Layout: `_LayoutPublic`

**Hero Section**
- Gradient: `from-surface-container-lowest to-background`, pt-20 pb-24
- Badge pill: `bg-secondary-container/20 text-on-secondary-container`, bordo `secondary-container/30`
- Titolo: "Impara la musica con precisione" — display-lg (48px) / display-lg-mobile (32px)
- Sottotitolo: body-lg, text-on-surface-variant, max-w-2xl
- 2 CTA button:
  - "Inizia Gratis": `bg-primary-container text-on-primary-container`, rounded-lg, shadow doppia, icona arrow_forward
  - "Accedi": border `outline-variant`, `text-on-surface`, icona login

**How It Works (3 step)**
- Sfondo: `bg-surface-container-lowest`, border-y `outline-variant`
- Badge: "Come Funziona" — `bg-primary-container/10 text-primary`
- 3 card in grid md:grid-cols-3:
  - Ogni card: `bg-surface-container-lowest`, border, rounded-xl, p-8, hover shadow
  - Icona in cerchio 56px con background colorato (primary/secondary/tertiary)
  - Label colorata, titolo headline-sm, descrizione body-md

**For Students / For Teachers** (2 sezioni alternate)
- Layout: lg:grid-cols-2, items-center, gap-16
- Feature list: flex gap-4, icona 40px in quadrato colorato, titolo headline-sm, testo body-md
- Card laterale: `bg-surface-container-lowest`, border, rounded-2xl, p-8, shadow-lg
- CTA button con icona

**CTA finale**
- Sfondo: `bg-primary-container` (viola pieno)
- Titolo: display-lg bianco
- 2 button: bianco con testo primary | outline bianco/30 con testo bianco

### Login.cshtml — Layout: `_LayoutPublic`

- Centrato verticalmente: `flex items-center justify-center`, mt-14
- Card: max-w-[440px], `bg-surface-container-lowest`, border, rounded-xl, shadow doppia, p-6 md:p-8
- Titolo: "Bentornato", headline-md, mb-2
- Sottotitolo: body-md, text-on-surface-variant
- Error message: hidden, `bg-error-container/30`, border, rounded-lg, testo `on-error-container`
- Bottone Microsoft: `bg-surface`, border, rounded-lg, con logo SVG colorato (4 quadrati MS), "Sign in with Microsoft"
- Divider: linea `outline-variant` + "OR" uppercase
- Form: flex flex-col gap-5
  - Label: font-label-md, mb-1
  - Input: `bg-surface-container-lowest`, border, rounded-lg, py-2.5 px-3, focus:border-primary focus:ring-3
  - Password con toggle visibilità (icona `visibility`/`visibility_off`)
- Submit: `bg-primary-container text-on-primary-container`, py-3, rounded-lg, hover:brightness-110, active:scale-[0.98]
- Link: "Non hai un account? Registrati" — `text-primary font-bold hover:underline`

### Register.cshtml — Layout: `_LayoutPublic`

- Simile a Login, card max-w-[480px]
- Titolo: "Crea il tuo account"
- Campi: Nome, Cognome, Nickname, Email, Password (con toggle), Data di Nascita (input date)
- Strumento: select con lista strumenti popolata via JS
- Ruolo: radio button "Studente" (default checked) / "Insegnante"
- Bottone Microsoft (come Login): "Registrati con Microsoft"
- Divider "OR"
- Submit: "Registrati" con spinner
- Footer: "Hai gia un account? Login"

### Privacy.cshtml — Layout pubblico semplice

- max-w-3xl centrato, py-12
- Titolo: display-lg, data "Ultimo aggiornamento"
- Card: `bg-surface-container-lowest`, border, rounded-xl, p-6 md:p-8
- 6 sezioni con h2 headline-sm + paragrafi body-md, spazio aumentato, leading-relaxed
- Link email: `text-primary hover:underline`
- Torna alla Home: `text-primary hover:underline`

### Error.cshtml

- Minimal: titolo h1 `text-error`, sottotitolo body-lg, Request ID in `<code>`

---

## Pagine Autenticate

### Dashboard.cshtml — Layout: `_Layout`

- Header: display-lg "Bentornato, [nickname]" + sottotitolo body-lg (diverso per studente/insegnante)
- Spinner loading: animato `progress_activity`, centrato
- Error message: hidden, `bg-error-container/30`, border

**Dashboard Studente:**
- 4 KPI card in grid md:grid-cols-4, `bg-surface-container-lowest`, border, rounded-xl, p-6:
  - Esercizi Completati (icona `trending_up`, primary)
  - Lezioni Rimanenti (icona `school`, secondary)
  - Best Score (icona `military_tech`, secondary)
  - Ultimo Allenamento (icona `calendar_today`, surface-variant)
- Suggested card: `lg:col-span-2 bg-primary-container text-on-primary-container`, rounded-xl, p-8, pallino blur decorativo
- Statistiche Rapide: `bg-surface-container-lowest`, border, rounded-xl, p-6, mini bar chart orizzontale
- Attività Recente: `lg:col-span-3`, card con lista scrollabile

**Dashboard Insegnante:**
- 3 KPI card in grid md:grid-cols-3:
  - Lezioni Questa Settimana (icona `calendar_today`, primary)
  - Studenti Attivi (icona `groups`, secondary)
  - Saldo (icona `euro`, surface-variant)
- Griglia lg:grid-cols-2:
  - Prossime Lezioni: card con lista
  - I Miei Studenti: card con avatar iniziali

### Profile.cshtml (Impostazioni Profilo)

- max-w-[1440px] centrato
- Header: display-lg "Impostazioni Profilo" + sottotitolo body-lg
- Griglia lg:grid-cols-3:

**Colonna sinistra (1/3):**
- Card avatar: `bg-surface-container-lowest`, border, rounded-xl, p-6, centrata
  - Avatar: cerchio 128px, `bg-surface-variant`, iniziale nome, border-4 `surface-bright`, shadow
  - Nome (headline-md), Ruolo (body-md), Email (label-md)
  - Info: Iscritto (data), Piano (nome piano)
  - **Sezione upgrade (nascosta se non Standard):**
    - Bottone Pro: `bg-primary-container`, icona `workspace_premium`, "Passa a Pro — 10 Lezioni (€29.99)"
    - Bottone Ultra: `bg-secondary-container`, icona `diamond`, "Passa a Ultra — 20 Lezioni (€49.99)"
  - **Sezione extra (visibile se già Pro/Ultra):**
    - Bottone "Acquista altre lezioni": border, icona `add_shopping_cart`

**Colonna destra (2/3):**
- Card "Informazioni Personali": form grid md:grid-cols-2
  - Nome, Cognome, Nickname, Strumento, Email (disabilitata, opacità 65%), Descrizione (textarea)
  - Bottone "Salva Modifiche": `bg-primary-container`, icona `save`
- Sotto-griglia md:grid-cols-2:
  - Card "Cambia Password": icona `lock` rossa, campi password attuale/nuova, bottone "Aggiorna Password" (border)
  - Card "Account": Stato (badge verde/rosso "Attivo"/"Inattivo"), Data di Nascita

### Settings.cshtml

- max-w-2xl centrato
- h2 headline-md "Impostazioni"
- Sezioni (`bg-surface-container-lowest`, border, rounded-xl, p-6, mb-6):
  - **Profilo**: avatar 56px + nickname + ruolo
  - **Tema**: toggle switch (bg-surface-variant, knob `bg-primary-container`), icona `dark_mode`/`light_mode`
  - **Tasti Esercizi**: grid grid-cols-2, ogni riga ha nota + input 1 carattere uppercase, bottoni "Ripristina default" / "Salva"
  - **Logout**: border rosso, bottone `bg-red-100 text-red-700`, icona `logout`
- Link "Torna alla Dashboard": `text-primary hover:underline`

### Chat.cshtml

- Layout: flex row con height `calc(100vh - 160px)`, gap gutter, overflow hidden

**Pannello sinistro (aside, 340px):**
- `bg-surface-container-lowest`, rounded-xl, border, shadow-sm
- Header: "Chat" headline-sm + input ricerca + bottone `add_comment`
- Lista chat: overflow-y-auto custom-scrollbar
  - Ogni item: p-4, flex items-start gap-3, hover:bg-surface-bright, border-b
  - Avatar: cerchio 48px `bg-surface-variant`, iniziale
  - Nome (label-md), anteprima messaggio (body-md [13px]), orario
  - Badge unread: `bg-primary-container text-white` pill

**Pannello destro (section, flex-1):**
- Stato vuoto: icona `forum` 64px, "Seleziona una chat", "Scegli una conversazione dalla lista"
- Chat attiva:
  - Header: avatar 40px, nome, bottone back (mobile)
  - Messaggi: `bg-[#FAFAFC]` (dark:bg-surface), flex-col gap-4, p-6
    - Messaggi propri: allineati a destra, `bg-primary-container text-on-primary`, rounded-2xl rounded-br-none, p-3.5, shadow-sm
    - Messaggi altrui: allineati a sinistra, avatar 32px, `bg-surface-container-lowest`, border, rounded-2xl rounded-bl-none, p-3.5
    - Date divider: centrato, `bg-surface-container-low`, label [11px], pill con bordo
    - Timestamp [10px] sotto ogni messaggio
  - Indicatore typing: italic, nascosto
  - Input area: `bg-surface-container-lowest`, bordo superiore
    - Textarea + bottone send: `bg-surface-bright`, border, rounded-2xl, p-2, focus-within:border-primary-container
    - Bottone send: `bg-primary-container text-on-primary`, p-3, rounded-xl, icona `send`

### Lessons.cshtml (Le Mie Lezioni)

- Header: display-lg "Le Mie Lezioni" + sottotitolo (diverso per ruolo)
- Per studenti: bottone "Prenota Nuova Lezione" → /teachers, `bg-primary-container`, rounded-full, shadow
- **Filter pills**: flex, overflow-x-auto, rounded-full:
  - Tutte (attivo: `bg-secondary-container text-on-secondary-container`), Proposte, Confermate, Completate, Annullate (inattivo: `bg-surface-container-lowest`, border)
- **Card lezioni**: grid lg:grid-cols-2 xl:grid-cols-3, gap-6
  - Ogni card: `bg-surface-container-lowest`, rounded-xl, border, p-6, hover shadow, barra colorata a sinistra (verde=confermata, ambra=proposta, rosso=annullata, grigio=completata)
  - Header: avatar 48px + nome studente/insegnante + badge stato (pill colorata)
  - Info: data (icona `calendar_month`) + ora (icona `schedule`) in riquadro `bg-surface-bright`
  - Note: studente (icona `chat_bubble`) e insegnante (icona `reply`, viola)
  - **Azioni** (diverse per ruolo e stato):
    - Insegnante: Conferma (viola) + Rifiuta (rosso) | Completa (viola) + Annulla (rosso) + Chat
    - Studente: Entra in Aula (viola) + Annulla | Annulla Richiesta (rosso) | Riprogramma
- Modal loading: overlay semi-trasparente, card centrata con spinner
- Modal successo prenotazione: overlay nero/40, card `bg-surface-container-lowest` rounded-2xl, icona `check_circle` 64px, titolo, testo, bottoni

### Teachers.cshtml (Insegnanti)

- Header: display-lg "Insegnanti" + sottotitolo
- **Filter pills**: Tutti, Principiante, Intermedio, Avanzato (stesso stile Lessons)
- **Card insegnanti**: grid lg:grid-cols-2 xl:grid-cols-3
  - Stile simile a Lessons: barra sinistra viola, avatar 48px, nome (headline-sm), strumento con icona, bio troncata, specializzazioni (stella), categorie (pill colorate: verde=principiante, ambra=intermedio, rosso=avanzato)
  - Hover: shadow, ring-2 viola quando selezionata
- **Dettaglio insegnante** (appare sotto quando clicchi una card):
  - `bg-surface-container-lowest`, border, rounded-xl, shadow pesante
  - Header: avatar 56px, nome, strumento, bottone chiudi (cerchio con X)
  - Bio: body-md, leading-relaxed
  - Specializzazioni: pill con stella
  - Categorie: pills colorate
  - **Slot disponibili**: sezione con bordo superiore
    - Raggruppati per giorno (label header)
    - Ogni slot: chip `bg-surface-container-low`, border, rounded-lg, p-3, icona `schedule`, orario
    - Selezionato: `border-primary-container bg-primary-container/10 ring-2`
  - **Booking form**: bordo superiore, data/ora selezionate in riquadro `bg-surface-container-low`, textarea per note, bottone "Conferma Prenotazione" (viola, rounded-full) + Annulla
  - Error message: `bg-error-container/20`, border
- **Modal successo**: overlay nero/40, card centrata rounded-2xl, icona `check_circle` 64px, "Prenotazione inviata!", bottoni

### TeacherProfile.cshtml (Profilo Insegnante)

- max-w-[1440px] centrato
- Header: display-lg "Profilo Insegnante" + sottotitolo
- Griglia lg:grid-cols-3:

**Colonna sinistra (1/3):**
- Card profilo: avatar 96px `bg-primary-container/20`, nickname (headline-md), strumento con icona, badge visibilità (verde="Visibile a tutti", ambra="Solo Pro", rosso="Nascosto")
- Card Visibilità: 3 radio button con label descrittive in riquadri `bg-surface-bright`, border, hover:border-primary-container/50

**Colonna destra (2/3):**
- Card "Bio e Specializzazioni": textarea bio, input specializzazioni, bottone "Salva Informazioni" (viola)
- Card "Categorie": 3 checkbox (Principiante, Intermedio, Avanzato) in pills `bg-surface-bright`, max 3 selezionabili, bottone "Salva Categorie"
- Card "Gestione Slot":
  - Form "Nuovo Slot": grid grid-cols-3 (data, ora inizio, ora fine), bottone "Aggiungi Slot" (viola, icona `add`)
  - Lista slot esistenti: ogni slot mostra data, orario, badge "Prenotato" (grigio) o "Passato", bottone elimina (rosso, icona `delete`)
  - Bottone "Aggiorna" (icona `refresh`)

### Admin.cshtml

- Header: headline-md "Pannello di Amministrazione" + sottotitolo
- **KPI grid**: grid md:grid-cols-2 xl:grid-cols-4, gap-6
  - Ogni KPI: `bg-surface-container-lowest`, border, rounded-xl, p-6, shadow
  - Icona in quadrato colorato, label body-md, valore display-lg, subtitolo con icona trend
  - 4 KPI: Utenti Attivi, Entrate Mensili, Insegnanti, Attività
- **Griglia inferiore**: lg:grid-cols-12
  - Colonna 8/12: "Attività Recente" (card con bordo)
  - Colonna 4/12: "Dettaglio Piattaforma" (card con lista di metriche)

### Forum.cshtml

- Header: headline-md "Forum della Community" + sottotitolo max-w-2xl
- Barra azioni: search input (icona dentro, rounded-lg) + bottone "Nuovo Post" (viola, rounded-lg, icona `add`)
- **Layout**: lg:grid-cols-12
  - **Feed principale** (8/12):
    - Filter pills: "Recenti" / "Più Votati" (stesso stile Lessons)
    - Card post: `bg-surface-container-lowest`, border, rounded-xl, p-5 md:p-6, hover shadow, gap-4
      - Colonna vote: freccia su/giù con counter (label-md), colore cambia se votato
      - Contenuto: avatar 32px + nickname + badge ruolo (Docente=tertiary, Studente=surface) + timestamp
      - Titolo: headline-sm, hover:text-primary, click → /forum/{id}
      - Snippet: body-md, line-clamp-2, text-on-surface-variant
      - Footer: link commenti (icona `chat_bubble`) + "X Commenti"
    - Bottone "Carica altre discussioni": border, rounded-xl, full width
  - **Sidebar destra** (4/12):
    - Card "Community Update": `glass-panel`, border, rounded-xl, p-6, pallino blur decorativo viola
    - Icona `campaign`, titolo label uppercase, headline-sm, testo body-md
    - CTA: "Crea un post" con freccia

### NewPost.cshtml (Nuovo Post)

- max-w-3xl centrato
- Back link: icona `arrow_back` + "Torna al Forum"
- Card: `bg-surface-container-lowest`, rounded-xl, shadow, border
  - Header: bordo inferiore, bg-surface/30, titolo headline-sm
  - Form: padding 6/8, spazio-y-6
    - Input titolo: headline-sm, placeholder personalizzato
    - Textarea contenuto: min-h-[250px], resize-y
  - Footer: `bg-surface-container-low`, bordo superiore, flex justify-end
    - Bottone "Pubblica": `bg-primary-container`, hover:brightness-110, active:scale-95, con spinner

### Forum/PostDetail.cshtml (Dettaglio Post)

- max-w-3xl centrato
- Back link: come NewPost
- **Post** (`bg-surface-container-lowest`, border, rounded-xl, p-6 md:p-8):
  - Autore: avatar 40px + nickname + badge ruolo + timestamp
  - Titolo: headline-md
  - Corpo: body-lg, leading-relaxed, whitespace-pre-wrap
  - Footer: bottoni voto (freccia su/giù) con counter
- **Sezione Commenti**:
  - Titolo: headline-sm "Commenti (X)"
  - Nuovo commento: card `bg-surface-container-lowest`, border, p-6, textarea, bottone "Pubblica" (viola, rounded-lg)
  - Lista commenti: spazio-y-4, ogni commento ha bordo, p-4/5, marginLeft progressivo per nesting
  - Ogni commento: avatar 28px, nickname, badge ruolo, timestamp, corpo, bottone "Rispondi" (`reply`)
  - Form risposta: annidato con bordo sinistro viola, textarea, bottoni Annulla/Rispondi

---

## Pagine Esercizi

### Exercises/Index.cshtml (Hub Esercizi)

- Header: display-lg "Esercizi Musicali" + sottotitolo
- **3 card esercizi** in grid lg:grid-cols-3, gap-6:
  - **Lettura Note**: `bg-primary-container text-on-primary-container`, rounded-2xl, p-8
    - Icona `music_note` in cerchio bianco semi-trasparente
    - Descrizione, bottone "Inizia" (bianco con testo primary)
  - **Lettura Accordi**: `bg-secondary-container text-on-secondary-container`, stesso layout
  - **Ritmo**: `bg-tertiary-container text-on-tertiary-container`, stesso layout
- **Sezione "I Miei Progressi"**:
  - Griglia a 3 colonne con barre di progresso: nome esercizio, percentuale, barra `bg-surface-variant` con fill `bg-primary-container`

### ExerciseNoteReading.cshtml (Lettura Note — il più complesso)

- **Modalità selettore** (se `?mode=classic` o default):
  - Card selezione setup: `bg-surface-container-lowest`, rounded-2xl, shadow, p-8, max-w-4xl
  - Titolo: display-lg "Configura il tuo esercizio"
  - **Selettore Tipo Esercizio**: 2 card pulsante (Note + Accordi) con icona, label, descrizione
  - **Selettore Modalità**: 2 card (Classica + Immersiva) con icona, label, descrizione
  - **Selettore Chiave**: 2 card (Sol + Basso) con icona, label
  - **Selettore Livello**: 6 card in grid grid-cols-3, ciascuna con titolo + badge difficoltà + punteggio minimo + stato (sbloccato/completato/bloccato con lock)
  - **Selettore Difficoltà**: 3 bottoni pill (Facile/Medio/Difficile), attivo ha bg colorato
  - Pulsante "Inizia Esercizio": `bg-primary-container`, grande, con icona `play_arrow`
  - **Best Scores**: lista in card con ranking, punteggio, difficoltà, data, medaglie (oro/argento/bronzo)
- **Modalità esercizio** (quando iniziato):
  - Header: back button + titolo esercizio + contatore tentativi + timer (solo in "Medio" e "Difficile")
  - **Pentagramma SVG**: canvas SVG responsive, linee del rigo, nota attiva colorata
  - **Staff lines**: 5 linee orizzontali + chiave (Sol o Basso)
  - **Nota**: ovale riempito `#6c5ce7`, posizionato in base all'altezza MIDI
  - **Tagli addizionali**: se la nota esce dal rigo
  - **Barra progresso**: h-2, bg-surface-variant, fill `bg-primary-container`, transizione smooth
  - **Griglia risposte**: 2 colonne, bottoni nota (Do, Re, Mi, Fa, Sol, La, Si), ognuno con shortcut da tastiera
    - Stile bottone: `bg-surface-container-low`, border, rounded-lg, p-4, hover:bg-primary-container/10
    - Corretto: `bg-green-100 border-green-300`
    - Sbagliato: `bg-error-container border-error`, shake animation
  - **Feedback**: messaggio overlay "Corretto!" (verde) o "Sbagliato! La risposta era: X" (rosso), fade out
  - **Punteggio**: counter in alto a destra, animato
- **Modalità risultati** (dopo 10 tentativi):
  - Card risultati: `bg-surface-container-lowest`, rounded-2xl, p-8, text-center
  - Punteggio grande (display-lg), percentuale
  - Stelle (1-3) in base alla performance
  - Barra progresso con feedback testuale
  - Bottone "Riprova" + "Cambia Esercizio"

### ExerciseNoteReadingImmersive.cshtml — Layout: `_LayoutImmersive`

- Minimal: centrato verticalmente e orizzontalmente (h-full)
- Icona `music_note` 80px in cerchio `bg-primary-container/20`
- Titolo: headline-md "Lettura Note Immersiva"
- Testo: body-lg, max-w-md
- 2 bottoni: "Avvia Esercizio" (viola, con icona `play_arrow`, glow viola) + "Torna agli esercizi" (grigio)

### Exercises/Chords.cshtml (Lettura Accordi)

- Simile struttura a ExerciseNoteReading:
  - Card setup: selezione tipo accordo (triadi, settime, estesi)
  - Pentagramma SVG con multiple note impilate verticalmente (accordo)
  - Griglia risposte con nomi accordi (DoM, Dom, ReM, Rem, etc.)
  - Punteggio, timer, barra progresso
  - Stessi stili bottone e feedback

### Exercises/Rhythm.cshtml (Ritmo)

- Simile struttura:
  - Card setup: selezione tempo e difficoltà
  - Visualizzazione ritmica: note/silenzi posizionati su timeline
  - Metronomo visivo: pallino che si muove, accenti sul battere
  - Feedback: corretto/sbagliato con animazione
  - Stessi stili

### Exercises/BestScores.cshtml

- Card: `bg-surface-container-lowest`, rounded-xl, border, p-6
- Titolo: headline-sm "Record Personali"
- Tabella/list: righe con posizione (#), tipo esercizio, livello, punteggio, difficoltà, data
- Medaglie: emoji 🥇🥈🥉 per top 3 o icone material
- Badge difficoltà: pill colorate

---

## Riepilogo Pattern Estetici Ricorrenti

1. **Card**: `bg-surface-container-lowest border border-outline-variant rounded-xl p-6 shadow-sm` (hover: shadow più pesante)
2. **CTA Button primario**: `bg-primary-container text-on-primary-container rounded-lg px-6 py-2.5 hover:opacity-90 hover:brightness-110 shadow-sm`
3. **Button secondario**: `border border-outline-variant text-on-surface rounded-lg px-4 py-2 hover:bg-surface-container-low transition-colors`
4. **Filter pill attivo**: `bg-secondary-container text-on-secondary-container rounded-full shadow-sm`
5. **Filter pill inattivo**: `bg-surface-container-lowest text-on-surface-variant border border-outline-variant rounded-full`
6. **Input**: `bg-surface-container-lowest border border-outline-variant rounded-lg py-2.5 px-3 focus:border-primary focus:ring-2 focus:ring-primary/20 transition-all`
7. **Badge stato**: `font-label-md text-label-md px-3 py-1 rounded-full text-xs uppercase tracking-wider` (colori: verde=attivo/confermato, ambra=proposta, rosso=errore/annullato)
8. **Avatar**: `rounded-full bg-surface-variant` o `bg-primary-container/20`, centrato, iniziale nome
9. **Sidebar**: 280px fissi, `bg-sidebar` (#1B1F3B), nav link con `opacity-70 hover:bg-primary-container/10`
10. **TopBar**: sticky, h-16, `bg-surface-container-lowest`, bordo inferiore
