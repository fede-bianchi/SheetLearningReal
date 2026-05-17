using Microsoft.EntityFrameworkCore;
using MusicApp.Application.Interfaces;
using MusicApp.Domain.Entities;

namespace MusicApp.Infrastructure.Persistence;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext context, IPasswordHasher passwordHasher)
    {
        await context.Database.MigrateAsync();

        if (!await context.Roles.AnyAsync())
        {
            context.Roles.AddRange(
                new Role { Id = 1, Nome = "Admin", Descrizione = "Amministratore piattaforma" },
                new Role { Id = 2, Nome = "Insegnante", Descrizione = "Insegnante di musica" },
                new Role { Id = 3, Nome = "Utente Pro", Descrizione = "Utente con piano Pro attivo" },
                new Role { Id = 4, Nome = "Utente", Descrizione = "Utente standard" });
            await context.SaveChangesAsync();
        }

        if (!await context.Plans.AnyAsync())
        {
            context.Plans.AddRange(
                new Plan { Id = 1, Nome = "Standard", Descrizione = "Piano gratuito", PrezzoMensile = 0.00m },
                new Plan { Id = 2, Nome = "Pro", Descrizione = "Piano Pro mensile", PrezzoMensile = 9.99m });
            await context.SaveChangesAsync();
        }

        if (!await context.ExerciseTypes.AnyAsync())
        {
            context.ExerciseTypes.AddRange(
                new ExerciseType { Id = 1, Nome = "Lettura Note", Descrizione = "Riconoscimento visivo di note sul pentagramma" },
                new ExerciseType { Id = 2, Nome = "Lettura Accordi", Descrizione = "Riconoscimento visivo di accordi sul pentagramma" },
                new ExerciseType { Id = 3, Nome = "Ritmo", Descrizione = "Esercizi di lettura ed esecuzione ritmica" });
            await context.SaveChangesAsync();
        }

        if (!await context.Clefs.AnyAsync())
        {
            context.Clefs.AddRange(
                new Clef { Id = 1, Nome = "Chiave di Sol" },
                new Clef { Id = 2, Nome = "Chiave di Basso" });
            await context.SaveChangesAsync();
        }

        if (!await context.Levels.AnyAsync())
        {
            context.Levels.AddRange(
                new Level
                {
                    Id = 1,
                    ExerciseTypeId = 1,
                    ClefId = 1,
                    NumeroLivello = 1,
                    Nome = "Note centrali",
                    Descrizione = "Do4-Sol4, chiave di Sol",
                    PunteggioMinimoSblocco = 70
                },
                new Level
                {
                    Id = 2,
                    ExerciseTypeId = 1,
                    ClefId = 1,
                    NumeroLivello = 2,
                    Nome = "Rigo completo",
                    Descrizione = "Estensione righe supplementari, chiave di Sol completa",
                    PunteggioMinimoSblocco = 75
                },
                new Level
                {
                    Id = 3,
                    ExerciseTypeId = 1,
                    ClefId = 2,
                    NumeroLivello = 3,
                    Nome = "Chiave di Basso e lettura mista",
                    Descrizione = "Chiave di Basso, poi lettura combinata Sol e Basso",
                    PunteggioMinimoSblocco = 80
                },
                new Level
                {
                    Id = 4,
                    ExerciseTypeId = 2,
                    ClefId = 1,
                    NumeroLivello = 1,
                    Nome = "Triadi fondamentali",
                    Descrizione = "Triadi maggiori e minori in posizione fondamentale",
                    PunteggioMinimoSblocco = 70
                },
                new Level
                {
                    Id = 5,
                    ExerciseTypeId = 2,
                    ClefId = 1,
                    NumeroLivello = 2,
                    Nome = "Accordi di settima",
                    Descrizione = "Maj7, Dom7, Min7",
                    PunteggioMinimoSblocco = 75
                },
                new Level
                {
                    Id = 6,
                    ExerciseTypeId = 2,
                    ClefId = 1,
                    NumeroLivello = 3,
                    Nome = "Inversioni",
                    Descrizione = "Inversioni di triadi e accordi di settima",
                    PunteggioMinimoSblocco = 80
                });
            await context.SaveChangesAsync();
        }

        await SeedTeachersAsync(context, passwordHasher);
    }

    private static async Task SeedTeachersAsync(AppDbContext context, IPasswordHasher passwordHasher)
    {
        if (await context.Users.AnyAsync(u => u.Email == "marta.bianchi@music.com"))
            return;

        var now = DateTime.UtcNow;
        var password = passwordHasher.Hash("Password123");

        var teacherData = new (string Nome, string Cognome, string Nickname, string Email, string Strumento, string Bio, string Specializzazioni, string[] Categorie)[]
        {
            ("Marta", "Bianchi", "MartaB", "marta.bianchi@music.com", "Pianoforte",
             "Pianista concertista con oltre 15 anni di esperienza nell'insegnamento. Diplomata al Conservatorio Giuseppe Verdi di Milano.",
             "Teoria musicale, Armonia, Lettura a prima vista",
             new[] { "principiante", "intermedio" }),
            ("Luca", "Romano", "LucaR", "luca.romano@music.com", "Chitarra",
             "Chitarrista professionista specializzato in fingerstyle e tecnica classica. Suono in diverse formazioni jazz e blues.",
             "Chitarra classica, Fingerstyle, Improvvisazione",
             new[] { "intermedio", "avanzato" }),
            ("Chiara", "Ferrari", "ChiaraF", "chiara.ferrari@music.com", "Violino",
             "Violinista con esperienza internazionale. Ho studiato al Conservatorio di Santa Cecilia e mi esibisco regolarmente in orchestre sinfoniche.",
             "Violino classico, Musica da camera, Tecnica dell'arco",
             new[] { "principiante", "intermedio", "avanzato" }),
            ("Alessandro", "Conti", "AlessandroC", "alessandro.conti@music.com", "Canto lirico",
             "Tenore lirico con carriera ventennale nei maggiori teatri italiani. Insegno tecnica vocale e respirazione diaframmatica.",
             "Tecnica vocale, Dizione, Repertorio operistico",
             new[] { "intermedio", "avanzato" }),
            ("Giulia", "Esposito", "GiuliaE", "giulia.esposito@music.com", "Flauto traverso",
             "Flautista e insegnante con passione per la musica barocca. Laureata al DAMS e specializzata in didattica musicale.",
             "Flauto classico, Ottavino, Musica barocca",
             new[] { "principiante", "intermedio" }),
            ("Federico", "Marini", "FedericoM", "federico.marini@music.com", "Batteria",
             "Batterista e percussionista attivo in studio e dal vivo. Insegno ritmica applicata a tutti gli stili: rock, pop, funk, latin.",
             "Ritmica, Percussioni, Groove e coordinazione",
             new[] { "principiante", "intermedio", "avanzato" }),
            ("Valentina", "Ricci", "ValentinaR", "valentina.ricci@music.com", "Sassofono",
             "Sassofonista jazz e pop. Diplomata al Berklee College of Music. Specializzata in improvvisazione e armonia moderna.",
             "Sax contralto, Jazz, Improvvisazione",
             new[] { "intermedio", "avanzato" }),
            ("Matteo", "Bruno", "MatteoB", "matteo.bruno@music.com", "Basso elettrico",
             "Bassista con background in funk e jazz. Insegno groove, walking bass, slap e teoria applicata al basso.",
             "Basso, Funk, Jazz, Teoria applicata",
             new[] { "principiante", "intermedio" }),
            ("Elena", "Moretti", "ElenaM", "elena.moretti@music.com", "Arpa",
             "Arpista classica e celtica. Mi esibisco in ensemble da camera e come solista. Offro lezioni per tutti i livelli.",
             "Arpa classica, Musica celtica, Arpa terapeutica",
             new[] { "principiante", "intermedio", "avanzato" }),
            ("Davide", "Russo", "DavideR", "davide.russo@music.com", "Teoria e composizione",
             "Compositore e arrangiatore con master in composizione. Insegno teoria musicale, armonia, contrappunto e software di notazione.",
             "Composizione, Arrangiamento, Armonia, Software musicali",
             new[] { "intermedio", "avanzato" }),
        };

        var rng = new Random(42);

        foreach (var td in teacherData)
        {
            var user = new User
            {
                Nome = td.Nome,
                Cognome = td.Cognome,
                Nickname = td.Nickname,
                Email = td.Email,
                PasswordHash = password,
                DataNascita = new DateOnly(1980 + rng.Next(20), rng.Next(1, 13), rng.Next(1, 28)),
                Descrizione = td.Bio,
                Strumento = td.Strumento,
                RoleId = 2,
                PlanId = 1,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };

            context.Users.Add(user);
            await context.SaveChangesAsync();

            var profile = new TeacherProfile
            {
                UserId = user.Id,
                Bio = td.Bio,
                Specializzazioni = td.Specializzazioni,
                VisibileA = "tutti",
                CreatedAt = now,
                UpdatedAt = now
            };

            context.TeacherProfiles.Add(profile);
            await context.SaveChangesAsync();

            foreach (var cat in td.Categorie)
            {
                context.TeacherCategories.Add(new TeacherCategory
                {
                    TeacherId = profile.Id,
                    Categoria = cat
                });
            }

            await context.SaveChangesAsync();

            var slotsForTeacher = 3 + rng.Next(4);
            for (int d = 0; d < 7 && slotsForTeacher > 0; d++)
            {
                var day = DateOnly.FromDateTime(DateTime.Today).AddDays(2 + d);
                var hoursToCreate = rng.Next(1, 3);
                for (int h = 0; h < hoursToCreate && slotsForTeacher > 0; h++)
                {
                    var hour = 9 + rng.Next(10);
                    var start = day.ToDateTime(new TimeOnly(hour, 0, 0));
                    var end = start.AddHours(1);

                    context.LessonSlots.Add(new LessonSlot
                    {
                        TeacherId = user.Id,
                        DataOraInizio = start,
                        DataOraFine = end,
                        IsAvailable = true,
                        CreatedAt = now
                    });
                    slotsForTeacher--;
                }
            }

            await context.SaveChangesAsync();
        }
    }
}
