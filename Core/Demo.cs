using System;
using System.Collections.Generic;
using System.Linq;

namespace FluxTV.Core
{
    /// <summary>
    /// Contenu de démonstration, pour essayer FluxTV sans abonnement :
    /// - films et séries : courts métrages libres de la Blender Foundation (© Blender Foundation, studio.blender.org),
    ///   sous licence Creative Commons Attribution (voir <see cref="Credits"/>), lus sur download.blender.org, sinon sur
    ///   les copies de l'Internet Archive (archive.org) ou les flux de test de THEOplayer ;
    /// - chaînes : flux de test publics (Unified Streaming, Mux, THEOplayer, JW Player) qui passent ces films ;
    /// - une mire FluxTV originale fournie avec l'app (<see cref="OfflineClip"/>) : la chaîne « Mire hors ligne » et le
    ///   film « Mire FluxTV » marchent sans Internet.
    /// Chaque adresse a été vérifiée le 1er décembre 2026 (HTTP 200/206, vidéo ou liste HLS valide, image du bon film).
    /// Les visuels « ms-appx:/// » sont fournis avec l'app ; ceux qui portent un texte existent en français et en anglais.
    /// Identifiants des trois chaînes, des deux films et de la série d'origine inchangés (favoris et historique gardés).
    /// </summary>
    public static class Demo
    {
        const string Img = "ms-appx:///Assets/Demo/";

        /// <summary>Mire FluxTV (20 s, 720p H.264 + AAC stéréo), fournie avec l'app : lisible sans Internet.</summary>
        public const string OfflineClip = Img + "DemoMire.mp4";

        const string Archive = "https://archive.org/download/";
        const string Theo = "https://cdn.theoplayer.com/video/";

        // Catégories : textes dans la langue de l'app, recalculés à chaque lecture (la langue peut changer en cours de route)
        static Category LiveCinema => new Category("demo-live-cinema", Tr.T("Cinéma", "Cinema"));
        static Category LiveAnimation => new Category("demo-live-animation", "Animation");
        static Category LiveTests => new Category("demo-live", Tr.T("Mires et essais", "Test signals"));
        static Category VodRecent => new Category("demo-vod-recent", Tr.T("Films récents", "Recent films"));
        static Category VodClassics => new Category("demo-vod", Tr.T("Classiques", "Classics"));
        static Category VodOffline => new Category("demo-vod-offline", Tr.T("Hors ligne", "Offline"));

        /// <summary>Catégorie de la première chaîne (la mire en direct).</summary>
        public static Category LiveCategory => LiveTests;
        /// <summary>Catégorie des deux premiers films (Tears of Steel, Big Buck Bunny).</summary>
        public static Category VodCategory => VodClassics;
        public static Category SeriesCategory => new Category("demo-series", Tr.T("Séries libres", "Open series"));

        /// <summary>
        /// Crédits et licences des contenus de la démonstration (écran « Crédits et licences » des réglages). Licence
        /// indiquée par chaque film sur studio.blender.org (ou le site de son projet), sinon celle du site : CC BY.
        /// </summary>
        public static string Credits => Tr.T(
            "Films et séries de démonstration : courts métrages libres de la Blender Foundation (© Blender Foundation, studio.blender.org), "
            + "sous licence Creative Commons Attribution : Elephants Dream (CC BY 2.5) ; Big Buck Bunny, Sintel, Tears of Steel et "
            + "Glass Half (CC BY 3.0) ; Spring, Coffee Run et Wing It! (CC BY 4.0) ; Caminandes, Cosmos Laundromat, Hero, Sprite Fright "
            + "et Charge (CC BY). Copies de download.blender.org, de l’Internet Archive et de THEOplayer.",
            "Demo movies and series: open short films by the Blender Foundation (© Blender Foundation, studio.blender.org), licensed under "
            + "Creative Commons Attribution: Elephants Dream (CC BY 2.5); Big Buck Bunny, Sintel, Tears of Steel and Glass Half (CC BY 3.0); "
            + "Spring, Coffee Run and Wing It! (CC BY 4.0); Caminandes, Cosmos Laundromat, Hero, Sprite Fright and Charge (CC BY). "
            + "Copies from download.blender.org, the Internet Archive and THEOplayer.");

        /// <summary>Crédits des chaînes de la démonstration.</summary>
        public static string StreamCredits => Tr.T(
            "Chaînes de démonstration : flux de test publics d’Unified Streaming (mires en direct), de Mux, de THEOplayer et de JW Player. "
            + "« Mire hors ligne » : mire FluxTV fournie avec l’app.",
            "Demo channels: public test streams from Unified Streaming (live test cards), Mux, THEOplayer and JW Player. "
            + "“Offline test card”: FluxTV test card included with the app.");

        // ───────────────────────────── Films ─────────────────────────────

        sealed class Film
        {
            public string Id, Title, Art, Url, Ext = "mp4", Director, Cast, Released;
            public string PlotFr, PlotEn, LineFr, LineEn, GenreFr = "Animation", GenreEn = "Animation";
            public int Year, Seconds;
            public double? Rating;
            /// <summary>Affiche avec un texte traduit (« SCIENCE-FICTION », « HORS LIGNE »…) : version « En ».</summary>
            public bool EnPoster;
            public Func<Category> Category;

            public string Poster => Img + "DemoPoster" + Art + (EnPoster && Tr.English ? "En" : "") + ".png";
            public string Backdrop => Img + "DemoBackdrop" + Art + ".png";
            public string Plot => Tr.T(PlotFr, PlotEn);
            public string Line => Tr.T(LineFr, LineEn);
            public string Genre => Tr.T(GenreFr, GenreEn);
        }

        const string OpenFilmFr = " Court métrage libre de la Blender Foundation.";
        const string OpenFilmEn = " An open short film by the Blender Foundation.";

        /// <summary>
        /// Films dans l'ordre du fournisseur : les deux premiers restent Tears of Steel et Big Buck Bunny (écrans d'essai
        /// « movie » et « play-movie »). Notes : TMDB (relevées le 1er décembre 2026), aucune quand elle n'a pas pu être lue.
        /// </summary>
        static readonly Film[] Films =
        {
            new Film
            {
                Id = "demo:tos", Title = "Tears of Steel", Art = "Tos", EnPoster = true, Year = 2012, Seconds = 734, Rating = 5.8,
                Url = "https://download.blender.org/demo/movies/ToS/tears_of_steel_720p.mov", Ext = "mov", Category = () => VodClassics,
                Director = "Ian Hubert", Cast = "Derek de Lint, Sergio Hasselbaink, Rogier Schippers, Vanja Rukavina, Denise Rebergen",
                Released = "2012-09-26", GenreFr = "Science-fiction", GenreEn = "Science fiction",
                PlotFr = "Dans un Amsterdam futuriste, un groupe de scientifiques tente de sauver le monde d’une invasion de robots en rejouant une rupture amoureuse." + OpenFilmFr,
                PlotEn = "In a futuristic Amsterdam, a group of scientists tries to save the world from a robot invasion by reliving a breakup." + OpenFilmEn,
                LineFr = "Amsterdam, des robots et une histoire d’amour à réparer.", LineEn = "Amsterdam, robots and a love story to mend.",
            },
            new Film
            {
                Id = "demo:bbb", Title = "Big Buck Bunny", Art = "Bbb", Year = 2008, Seconds = 596, Rating = 6.5,
                Url = "https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8", Ext = "m3u8", Category = () => VodClassics,
                Director = "Sacha Goedegebure", Released = "2008-05-30", GenreFr = "Animation, Comédie", GenreEn = "Animation, Comedy",
                PlotFr = "Un lapin géant au grand cœur décide de donner une leçon à trois rongeurs qui s’en prennent aux animaux de la forêt." + OpenFilmFr,
                PlotEn = "A giant rabbit with a big heart decides to teach a lesson to three rodents who pick on the forest animals." + OpenFilmEn,
                LineFr = "Un lapin géant face à trois rongeurs farceurs.", LineEn = "A giant rabbit faces three prankster rodents.",
            },
            new Film
            {
                Id = "demo:wingit", Title = "Wing It!", Art = "Wing", Year = 2023, Seconds = 238, Rating = 7.0,
                Url = Archive + "wing_it/wing_it.mp4", Category = () => VodRecent,
                Director = "Rik Schutte", Released = "2023-09-06", GenreFr = "Animation, Comédie", GenreEn = "Animation, Comedy",
                PlotFr = "Un ingénieur un peu rigide reçoit la visite importune d’un apprenti pilote plein d’enthousiasme, et tous deux se retrouvent propulsés dans les airs à bord d’une navette spatiale incontrôlable." + OpenFilmFr,
                PlotEn = "An uptight engineer gets an unwelcome visit from an enthusiastic wannabe pilot, and both of them are launched into the air inside an out-of-control space shuttle." + OpenFilmEn,
                LineFr = "Un ingénieur et un apprenti pilote dans une navette incontrôlable.", LineEn = "An engineer and a wannabe pilot in an out-of-control space shuttle.",
            },
            new Film
            {
                Id = "demo:charge", Title = "Charge", Art = "Charge", Year = 2022, Seconds = 263, Rating = 7.1,
                Url = Archive + "charge_202601/Charge.mp4", Category = () => VodRecent,
                Director = "Hjalti Hjálmarsson", Released = "2022-12-15", GenreFr = "Animation, Science-fiction", GenreEn = "Animation, Science fiction",
                PlotFr = "Dans un monde dystopique où l’énergie manque, un vieil homme démuni s’introduit dans une usine de batteries, mais se retrouve vite face à un redoutable droïde de sécurité, sans aucune issue." + OpenFilmFr,
                PlotEn = "In an energy-scarce dystopia, an old destitute man breaks into a battery factory but soon finds himself confronted by a deadly security droid and no way out." + OpenFilmEn,
                LineFr = "Un vieil homme, une usine de batteries et un droïde de sécurité.", LineEn = "An old man, a battery factory and a security droid.",
            },
            new Film
            {
                Id = "demo:sprite", Title = "Sprite Fright", Art = "Sprite", Year = 2021, Seconds = 630, Rating = 7.7,
                Url = Archive + "sprite-fright/Sprite%20Fright%20-%20Open%20Movie%20by%20Blender%20Studio-804p.mp4", Category = () => VodRecent,
                Director = "Matthew Luhn, Hjalti Hjálmarsson", Cast = "Valerie LaPointe, Gabriel Bisset-Smith, Nicole Davis, Ed Kear",
                Released = "2021-10-29", GenreFr = "Animation, Comédie horrifique", GenreEn = "Animation, Horror comedy",
                PlotFr = "Quand une bande d’ados chahuteurs s’aventure dans une forêt isolée, elle découvre de paisibles créatures-champignons… qui se révèlent être une force de la nature inattendue." + OpenFilmFr,
                PlotEn = "When a group of rowdy teenagers trek into an isolated forest, they discover peaceful mushroom creatures that turn out to be an unexpected force of nature." + OpenFilmEn,
                LineFr = "Des ados chahuteurs face aux créatures-champignons de la forêt.", LineEn = "Rowdy teenagers meet the forest’s mushroom creatures.",
            },
            new Film
            {
                Id = "demo:coffee", Title = "Coffee Run", Art = "Coffee", Year = 2020, Seconds = 185, Rating = 7.6,
                Url = Archive + "coffee-run/Coffee%20Run.mp4", Category = () => VodRecent,
                Director = "Hjalti Hjálmarsson", Released = "2020-05-29", GenreFr = "Animation, Drame", GenreEn = "Animation, Drama",
                PlotFr = "Portée par la caféine, une jeune femme court à travers les souvenirs doux-amers de sa relation passée." + OpenFilmFr,
                PlotEn = "Fueled by caffeine, a young woman runs through the bittersweet memories of her past relationship." + OpenFilmEn,
                LineFr = "Une course caféinée à travers les souvenirs d’un amour passé.", LineEn = "A caffeinated run through memories of a past love.",
            },
            new Film
            {
                Id = "demo:spring", Title = "Spring", Art = "Spring", Year = 2019, Seconds = 464,
                Url = Archive + "springopenmovie/springopenmovie.mp4", Category = () => VodRecent,
                Director = "Andy Goralczyk", Released = "2019", GenreFr = "Animation, Fantastique", GenreEn = "Animation, Fantasy",
                PlotFr = "L’histoire d’une jeune bergère et de son chien, qui affrontent d’anciens esprits pour que se poursuive le cycle de la vie." + OpenFilmFr,
                PlotEn = "The story of a shepherd girl and her dog, who face ancient spirits in order to continue the cycle of life." + OpenFilmEn,
                LineFr = "Une jeune bergère et son chien face à d’anciens esprits.", LineEn = "A shepherd girl and her dog face ancient spirits.",
            },
            new Film
            {
                Id = "demo:hero", Title = "Hero", Art = "Hero", Year = 2018, Seconds = 237,
                Url = Archive + "hero_20260106/hero.mp4", Category = () => VodRecent,
                Director = "Daniel Martínez Lara", Released = "2018",
                PlotFr = "Court métrage d’animation en 2D : le premier film réalisé avec les outils Grease Pencil de Blender 2.8." + OpenFilmFr,
                PlotEn = "A 2D animated short: the first film made with Blender 2.8’s Grease Pencil tools." + OpenFilmEn,
                LineFr = "Animation 2D dessinée avec le Grease Pencil de Blender.", LineEn = "2D animation drawn with Blender’s Grease Pencil.",
            },
            new Film
            {
                Id = "demo:cosmos", Title = "Cosmos Laundromat", Art = "Cosmos", Year = 2015, Seconds = 731, Rating = 6.4,
                Url = Archive + "CosmosLaundromatFirstCycle/Cosmos%20Laundromat%20-%20First%20Cycle%20%281080p%29.mp4", Category = () => VodRecent,
                Director = "Mathieu Auvray", Cast = "Pierre Bokma, Reinout Scholten van Aschat", Released = "2015-08-10",
                GenreFr = "Animation, Fantastique", GenreEn = "Animation, Fantasy",
                PlotFr = "Sur une île désolée, Franck, un mouton suicidaire, rencontre un étrange vendeur qui lui offre le cadeau d’une vie. Il ne sait pas encore qu’on ne supporte pas une vie sans fin." + OpenFilmFr,
                PlotEn = "On a desolate island, suicidal sheep Franck meets his fate in a quirky salesman, who offers him the gift of a lifetime. Little does he know that he can only handle so much lifetime." + OpenFilmEn,
                LineFr = "Franck, un mouton désespéré, rencontre un étrange vendeur.", LineEn = "Franck, a desperate sheep, meets a quirky salesman.",
            },
            new Film
            {
                Id = "demo:glass", Title = "Glass Half", Art = "Glass", Year = 2015, Seconds = 193, Rating = 6.2,
                Url = Archive + "GlassHalf1080p/Glass%20Half-1080p.mp4", Category = () => VodRecent,
                Director = "Beorn Leonard", Cast = "Ryan Millar, Hjalti Hjálmarsson", Released = "2015-10-30",
                GenreFr = "Animation, Comédie", GenreEn = "Animation, Comedy",
                PlotFr = "Deux critiques d’art amateurs se croisent dans une galerie et se disputent avec passion devant chaque œuvre, semant la pagaille autour d’eux, jusqu’à trouver enfin une pièce qui les met d’accord." + OpenFilmFr,
                PlotEn = "Two amateur art critics meet in a gallery and argue passionately about every piece, causing chaos for everyone else, until they finally find one they can agree on." + OpenFilmEn,
                LineFr = "Deux critiques d’art se disputent dans une galerie.", LineEn = "Two art critics argue in a gallery.",
            },
            new Film
            {
                Id = "demo:sintel", Title = "Sintel", Art = "Sintel", Year = 2010, Seconds = 888, Rating = 7.3,
                Url = Archive + "Sintel/sintel-2048-stereo.mp4", Category = () => VodClassics,
                Director = "Colin Levy", Cast = "Halina Reijn", Released = "2010-09-30", GenreFr = "Animation, Fantastique", GenreEn = "Animation, Fantasy",
                PlotFr = "Une jeune femme solitaire, Sintel, se lie d’amitié avec un bébé dragon qu’elle appelle Scales. Quand il est enlevé par un dragon adulte, elle se lance dans une quête dangereuse pour le retrouver." + OpenFilmFr,
                PlotEn = "A lonely young woman, Sintel, befriends a baby dragon she calls Scales. When he is taken by an adult dragon, she sets out on a dangerous quest to find him." + OpenFilmEn,
                LineFr = "Sintel part à la recherche de son ami dragon, Scales.", LineEn = "Sintel searches for her dragon friend, Scales.",
            },
            new Film
            {
                Id = "demo:ed", Title = "Elephants Dream", Art = "Ed", Year = 2006, Seconds = 658, Rating = 5.8,
                Url = "https://download.blender.org/ED/elephantsdream-720-h264-st-aac.mov", Ext = "mov", Category = () => VodClassics,
                Director = "Bassam Kurdali", Cast = "Tygo Gernandt, Cas Jansen", Released = "2006-03-24",
                GenreFr = "Animation, Science-fiction", GenreEn = "Animation, Science fiction",
                PlotFr = "Dans un monde-machine sans fin, le vieux Proog guide le jeune Emo et tente de lui en montrer les merveilles, mais les deux hommes ne le voient pas du tout de la même façon. Considéré comme le tout premier film libre.",
                PlotEn = "In an endless machine world, old Proog guides young Emo and tries to show him its wonders, but the two men see it very differently. Widely known as the first open movie ever.",
                LineFr = "Emo et Proog explorent un monde-machine sans fin.", LineEn = "Emo and Proog explore an endless machine world.",
            },
            new Film
            {
                Id = "demo:mire", Title = "Mire FluxTV", Art = "Mire", EnPoster = true, Year = 2026, Seconds = 20,
                Url = OfflineClip, Category = () => VodOffline, Released = "2026", GenreFr = "Essai", GenreEn = "Test",
                PlotFr = "Une mire de 20 secondes fournie avec l’app, pour vérifier l’image et le son (bip à gauche, puis à droite) : elle se lit même sans connexion Internet.",
                PlotEn = "A 20-second test card included with the app, to check picture and sound (a beep on the left, then on the right): it plays even without an internet connection.",
                LineFr = "Mire fournie avec l’app : elle se lit sans connexion Internet.", LineEn = "Test card included with the app: it plays without an internet connection.",
            },
        };

        static Film F(string id) => Films.First(f => f.Id == "demo:" + id);

        /// <summary>Titre affiché : « Mire FluxTV » en français, « FluxTV test card » en anglais ; les films gardent le leur.</summary>
        static string TitleOf(Film f) => f.Id == "demo:mire" ? Tr.T("Mire FluxTV", "FluxTV test card") : f.Title;

        public static List<Movie> Movies => Films.Select((f, i) => new Movie(f.Id, null, TitleOf(f), f.Poster, f.Rating,
            // Ajoutés un jour d'écart, dans l'ordre du fournisseur (« Films récents » de l'accueil : Wing It! en premier)
            DateTimeOffset.FromUnixTimeSeconds(1_795_000_000 - i * 86_400L), f.Ext, f.Category().Id, f.Year, f.Url)).ToList();

        public static Dictionary<string, MovieInfo> MovieInfos => Films.ToDictionary(f => f.Id, f => new MovieInfo
        {
            Plot = f.Plot, Cast = f.Cast, Director = f.Director, Genre = f.Genre, ReleaseDate = f.Released, DurationSecs = f.Seconds,
            Rating = f.Rating, Cover = f.Poster, Backdrop = f.Backdrop,
        });

        // ───────────────────────────── Séries ─────────────────────────────

        static Episode FilmEpisode(string film, int season, int number, string url, string ext)
        {
            var f = F(film);
            return new Episode("demo:om-" + film, "om-" + film, f.Title, season, number, ext, f.Line, f.Backdrop, f.Seconds, url);
        }

        public static List<Series> SeriesList => new List<Series>
        {
            // Les films libres réunis en deux saisons ; la première est lue sur les flux HLS de THEOplayer (sous-titres de
            // Sintel en français, pistes audio d'Elephants Dream), la seconde sur les copies de l'Internet Archive
            new Series("demo-open-movies", "Open Movies", Img + "DemoPosterOpen" + (Tr.English ? "En" : "") + ".png",
                Tr.T("Les films libres de la Blender Foundation réunis en une série de démonstration : les premiers (2006–2012) en saison 1, des films plus récents (2015–2023) en saison 2.",
                    "The Blender Foundation’s open movies gathered into a demo series: the first ones (2006–2012) in season 1, more recent films (2015–2023) in season 2."),
                "Animation", null, SeriesCategory.Id, null, 2006, new List<Episode>
                {
                    FilmEpisode("ed", 1, 1, Theo + "elephants-dream/playlist.m3u8", "m3u8"),
                    FilmEpisode("bbb", 1, 2, Theo + "big_buck_bunny/big_buck_bunny.m3u8", "m3u8"),
                    FilmEpisode("sintel", 1, 3, Theo + "sintel/index.m3u8", "m3u8"),
                    FilmEpisode("tos", 1, 4, Theo + "tears_of_steel/index.m3u8", "m3u8"),
                    FilmEpisode("cosmos", 2, 1, F("cosmos").Url, "mp4"),
                    FilmEpisode("spring", 2, 2, F("spring").Url, "mp4"),
                    FilmEpisode("sprite", 2, 3, F("sprite").Url, "mp4"),
                    FilmEpisode("wingit", 2, 4, F("wingit").Url, "mp4"),
                }),
            // Vraie série en trois épisodes, réalisée par Pablo Vazquez
            new Series("demo-caminandes", "Caminandes", Img + "DemoPosterCaminandes.png",
                Tr.T("Les aventures de Koro, un jeune lama têtu de Patagonie, en trois courts épisodes réalisés par Pablo Vazquez. Série libre de la Blender Foundation.",
                    "The adventures of Koro, a stubborn young llama from Patagonia, in three short episodes directed by Pablo Vazquez. An open series by the Blender Foundation."),
                Tr.T("Animation, Comédie", "Animation, Comedy"), null, SeriesCategory.Id, null, 2013, new List<Episode>
                {
                    new Episode("demo:cam1", "cam1", "Llama Drama", 1, 1, "mp4",
                        Tr.T("Koro peine à traverser une route pourtant déserte, un problème que ne connaît pas le tatou qui passe par là.",
                            "Koro struggles to cross a seemingly deserted road, a problem the unwitting armadillo doesn’t share."),
                        Img + "DemoBackdropCaminandes1.png", 90, Archive + "Caminandes1LlamaDrama/01_llama_drama_1080p.mp4"),
                    new Episode("demo:cam2", "cam2", "Gran Dillama", 1, 2, "mp4",
                        Tr.T("Koro cherche de quoi manger de l’autre côté d’une clôture et s’inspire une nouvelle fois du tatou, avec un résultat électrisant.",
                            "Koro looks for food on the other side of a fence and is once again inspired by the armadillo, with shocking results."),
                        Img + "DemoBackdropCaminandes2.png", 146, Archive + "Caminandes2GranDillama/02_gran_dillama_1080p.mp4"),
                    new Episode("demo:cam3", "cam3", "Llamigos", 1, 3, "mp4",
                        Tr.T("L’hiver en Patagonie : la nourriture se fait rare et Koro affronte Oti, un manchot taquin, pour la dernière baie.",
                            "Winter in Patagonia: food is getting scarce, and Koro takes on Oti, a pesky penguin, over the last tasty berry."),
                        Img + "DemoBackdropCaminandes3.png", 150, Archive + "CaminandesLlamigos/Caminandes_%20Llamigos-1080p.mp4"),
                }),
        };

        // ───────────────────────────── Chaînes ─────────────────────────────

        /// <summary>Programme fictif du guide : un film de la démo ou une émission, et sa durée.</summary>
        sealed class Slot
        {
            public string Fr, En, DescFr, DescEn;
            public int Minutes;
        }

        static Slot P(string film, int minutes)
        {
            var f = F(film);
            return new Slot { Fr = f.Id == "demo:mire" ? "Mire FluxTV" : f.Title, En = f.Id == "demo:mire" ? "FluxTV test card" : f.Title,
                              DescFr = f.LineFr, DescEn = f.LineEn, Minutes = minutes };
        }

        static Slot S(string fr, string en, string descFr, string descEn, int minutes) =>
            new Slot { Fr = fr, En = en, DescFr = descFr, DescEn = descEn, Minutes = minutes };

        static Slot Shorts(int m) => S("Courts métrages libres", "Open short films",
            "Une sélection de courts métrages libres de la Blender Foundation.", "A selection of open short films by the Blender Foundation.", m);
        static Slot FilmClub(int m) => S("Ciné-club Blender", "Blender Film Club",
            "Une soirée de films libres de la Blender Foundation.", "An evening of open movies by the Blender Foundation.", m);
        static Slot Cartoons(int m) => S("Dessins animés libres", "Open cartoons",
            "Les courts métrages d’animation libres de la Blender Foundation.", "The Blender Foundation’s open animated shorts.", m);
        static Slot Caminandes(int m) => S("Caminandes", "Caminandes",
            "Les aventures de Koro, un lama de Patagonie.", "The adventures of Koro, a llama from Patagonia.", m);
        static Slot TestCard(int m) => S("Mire de test", "Test pattern",
            "Mire de démonstration diffusée en direct par Unified Streaming.", "Demo test card streamed live by Unified Streaming.", m);
        static Slot Clock(int m) => S("Horloge en direct", "Live clock",
            "La mire affiche la date et l’heure du flux, en direct.", "The test card shows the stream’s date and time, live.", m);
        static Slot Bars(int m) => S("Signal de référence", "Reference signal",
            "Barres de couleur pour vérifier l’image.", "Colour bars to check the picture.", m);
        static Slot Studio(int m) => S("Signal de régie", "Studio signal",
            "Flux de test en direct d’Unified Streaming, avec des repères de coupure publicitaire (SCTE-35).",
            "Unified Streaming’s live test stream, with ad-break markers (SCTE-35).", m);

        sealed class Channel
        {
            public string Id, Fr, En, Url;
            public int Logo;
            public Func<Category> Category;
            public Slot[] Slots;
        }

        /// <summary>
        /// Vignettes : « DemoLive&lt;n&gt;.png », et « En » pour celles dont le texte change en anglais (toutes sauf
        /// « ANIMATION », la 3).
        /// </summary>
        static string Logo(int n) => Img + "DemoLive" + n + (Tr.English && n != 3 ? "En" : "") + ".png";

        /// <summary>
        /// Chaînes dans l'ordre des numéros. La 1 (mire en direct) et la 2 (Ciné libre) servent aux écrans d'essai
        /// « play-live » et « play-channels » ; les trois identifiants d'avant gardent leur flux. Chaque grille de
        /// programmes dure 6 h.
        /// </summary>
        static readonly Channel[] ChannelDefs =
        {
            new Channel
            {
                Id = "demo:live1", Fr = "Mire en direct", En = "Live test pattern", Logo = 1, Category = () => LiveTests,
                Url = "https://demo.unified-streaming.com/k8s/live/stable/live.isml/.m3u8",
                Slots = new[] { TestCard(60), Clock(60), Bars(60), TestCard(60), Clock(60), Bars(60) },
            },
            new Channel
            {
                Id = "demo:live2", Fr = "Ciné libre", En = "Open Cinema", Logo = 2, Category = () => LiveCinema,
                Url = "https://test-streams.mux.dev/tos_ismc/main.m3u8",
                Slots = new[] { P("tos", 30), Shorts(60), P("cosmos", 30), P("tos", 30), FilmClub(90), P("charge", 30), P("sintel", 30), P("glass", 30), P("tos", 30) },
            },
            new Channel
            {
                Id = "demo:live4", Fr = "Ciné fantastique", En = "Fantasy Cinema", Logo = 4, Category = () => LiveCinema,
                Url = Theo + "sintel/index.m3u8",
                Slots = new[]
                {
                    P("sintel", 30), P("spring", 30),
                    S("Nuit du fantastique", "Fantasy night", "Dragons, esprits et créatures dans les films libres de la Blender Foundation.",
                        "Dragons, spirits and creatures in the Blender Foundation’s open movies.", 90),
                    P("sintel", 30), P("ed", 30),
                    S("Contes animés", "Animated tales", "Des contes en images de synthèse, tirés des films libres de la Blender Foundation.",
                        "Computer-animated tales from the Blender Foundation’s open movies.", 60),
                    P("sintel", 30), P("spring", 30), P("sprite", 30),
                },
            },
            new Channel
            {
                Id = "demo:live5", Fr = "Ciné SF", En = "Sci-Fi Cinema", Logo = 5, Category = () => LiveCinema,
                Url = Theo + "tears_of_steel/index.m3u8",
                Slots = new[]
                {
                    P("tos", 30), P("charge", 30),
                    S("Science-fiction libre", "Open science fiction", "Robots, droïdes et navettes spatiales dans les films libres de la Blender Foundation.",
                        "Robots, droids and space shuttles in the Blender Foundation’s open movies.", 60),
                    P("ed", 30), P("wingit", 30), P("tos", 30),
                    S("Soirée SF", "Sci-fi evening", "Une soirée de science-fiction avec les films libres de la Blender Foundation.",
                        "An evening of science fiction with the Blender Foundation’s open movies.", 90),
                    P("charge", 30), P("cosmos", 30),
                },
            },
            new Channel
            {
                Id = "demo:live6", Fr = "Ciné multilingue", En = "Multilingual Cinema", Logo = 6, Category = () => LiveCinema,
                Url = Theo + "elephants-dream/playlist.m3u8",
                Slots = new[]
                {
                    P("ed", 30),
                    S("Films en VO", "Original-language films", "Des films libres en version originale, avec plusieurs pistes audio et sous-titres.",
                        "Open movies in their original language, with several audio and subtitle tracks.", 60),
                    P("sintel", 30), P("tos", 30), P("ed", 30), FilmClub(90), P("glass", 30), P("ed", 30), P("sintel", 30),
                },
            },
            new Channel
            {
                Id = "demo:live3", Fr = "Animation libre", En = "Open Animation", Logo = 3, Category = () => LiveAnimation,
                Url = "https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8",
                Slots = new[]
                {
                    P("bbb", 30), Caminandes(30), Cartoons(60), P("coffee", 30), P("bbb", 30),
                    S("Après-midi animation", "Animation afternoon", "Un après-midi de films d’animation libres.", "An afternoon of open animated films.", 90),
                    P("wingit", 30), P("sprite", 30), P("bbb", 30),
                },
            },
            new Channel
            {
                Id = "demo:live7", Fr = "Rêves animés", En = "Animated Dreams", Logo = 7, Category = () => LiveAnimation,
                Url = "https://playertest.longtailvideo.com/adaptive/elephants_dream_v4/index.m3u8",
                Slots = new[]
                {
                    P("ed", 30), P("spring", 30), P("hero", 30),
                    S("Rêves et merveilles", "Dreams and wonders", "Les mondes étranges et poétiques des films d’animation libres.",
                        "The strange and poetic worlds of open animated films.", 90),
                    P("cosmos", 30), P("ed", 30), Cartoons(60), P("glass", 30), P("coffee", 30),
                },
            },
            new Channel
            {
                Id = "demo:live8", Fr = "Jeunesse", En = "Kids", Logo = 8, Category = () => LiveAnimation,
                Url = Theo + "big_buck_bunny/big_buck_bunny.m3u8",
                Slots = new[]
                {
                    P("bbb", 30), Caminandes(30),
                    S("Matinée jeunesse", "Kids’ morning", "Des dessins animés libres pour toute la famille.", "Open cartoons for the whole family.", 90),
                    P("wingit", 30), P("bbb", 30), Caminandes(30), Cartoons(60), P("hero", 30), P("coffee", 30),
                },
            },
            new Channel
            {
                Id = "demo:live9", Fr = "Signal de régie", En = "Studio signal", Logo = 9, Category = () => LiveTests,
                Url = "https://demo.unified-streaming.com/k8s/live/stable/scte35.isml/.m3u8",
                Slots = new[] { Studio(120), TestCard(60), Studio(120), TestCard(60) },
            },
            new Channel
            {
                // Fournie avec l'app : marche sans Internet (le clip de 20 s reprend à chaque fin, comme un direct coupé)
                Id = "demo:live10", Fr = "Mire hors ligne", En = "Offline test card", Logo = 10, Category = () => LiveTests,
                Url = OfflineClip,
                Slots = new[] { P("mire", 60), P("mire", 60), P("mire", 60), P("mire", 60), P("mire", 60), P("mire", 60) },
            },
        };

        public static List<LiveChannel> Channels => ChannelDefs.Select((c, i) =>
            new LiveChannel(c.Id, null, Tr.T(c.Fr, c.En), Logo(c.Logo), c.Category().Id, "demo." + c.Id.Substring(5), i + 1, url: c.Url)).ToList();

        public static M3UCatalog Catalog => new M3UCatalog
        {
            LiveCategories = new List<Category> { LiveCinema, LiveAnimation, LiveTests },
            Live = Channels,
            VodCategories = new List<Category> { VodRecent, VodClassics, VodOffline },
            Movies = Movies,
            SeriesCategories = new List<Category> { SeriesCategory },
            Series = SeriesList,
        };

        // ───────────────────────────── Guide ─────────────────────────────

        /// <summary>
        /// Guide des chaînes de démonstration (programmes fictifs) : la grille de 6 h de la chaîne, calée sur minuit UTC,
        /// pour le cycle en cours et le suivant (12 h contiguës, sans trou : le guide du dépôt les répète au-delà). Le
        /// même programme tombe toujours à la même heure.
        /// </summary>
        public static List<Programme> Programmes(string channelId, DateTimeOffset now)
        {
            var ch = ChannelDefs.FirstOrDefault(c => c.Id == channelId);
            if (ch == null) return new List<Programme>();
            long cycle = ch.Slots.Sum(s => s.Minutes) * 60L;
            long at = now.ToUnixTimeSeconds() / cycle * cycle;
            var list = new List<Programme>(ch.Slots.Length * 2);
            for (int k = 0; k < 2; k++)
            {
                foreach (var s in ch.Slots)
                {
                    var start = DateTimeOffset.FromUnixTimeSeconds(at);
                    at += s.Minutes * 60L;
                    list.Add(new Programme(start, DateTimeOffset.FromUnixTimeSeconds(at), Tr.T(s.Fr, s.En), Tr.T(s.DescFr, s.DescEn)));
                }
            }
            return list;
        }
    }
}
