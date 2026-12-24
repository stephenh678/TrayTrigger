using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// Connects the matching model to Ask. The model compares what was typed with phrasings Ask already understands
/// (<see cref="Phrasings"/>); a game named in the words is taken out first and put back into the nearest phrasing,
/// so "fire up rdr2" is compared as "fire up {game}", is nearest "play {game}", and is offered as "play Red Dead
/// Redemption 2". Loading and the phrasings' numbers are worked out on a background thread; until they are ready
/// Ask works as it does without the model.
/// </summary>
internal sealed class AskModelHook : IDisposable
{
    /// <summary>
    /// Below this, a phrasing isn't offered. Measured on this model (2026-12-13): unrelated text scores 0.15 to 0.25
    /// against every phrasing, near wordings 0.46 to 0.92 ("is everything back the way it was" 0.46 to "is my pc back
    /// to normal", "get rid of rdr2" 0.92 to "remove {game}"). Phrasings with a game in them share that slot, which
    /// alone lifts unrelated ones to about 0.45, so they need more.
    /// </summary>
    internal const double MinSimilarity = 0.45, MinSimilarityWithGame = 0.55;
    private const string GameSlot = "{game}";

    private readonly IAskHost _host;
    private readonly string _localFolder;
    private readonly Action<string> _status;
    private AskModel? _model;
    /// <summary>The command model (mdbr-leaf-mt): it reads the phrasings and what is matched with them.</summary>
    private AskModel? _commands;
    private List<(string Phrase, float[] Vector)> _phrasings = [];
    /// <summary>The wordings to compare with, as last read on the UI's thread (<see cref="Phrasings"/>); under <see cref="_publish"/>.</summary>
    private List<string> _wordings = [];
    private List<(string Link, int Start, float[] Vector)> _help = [];
    /// <summary>
    /// Each game's name, genres, play modes and Steam description, read on this PC (the library is the user's own), and how
    /// much each game matches any description at all (a general one, "a thrilling action-adventure", matches most): taken
    /// off its score, so a game comes up for what sets it apart (CSLS). Worked out from <see cref="Probes"/>. Published as
    /// one, so a game is never scored without its bias.
    /// </summary>
    private GameReading _games = new([], []);

    private sealed record GameReading(List<(string Id, float[] Vector)> Games, Dictionary<string, double> Bias);

    /// <summary>Descriptions of all kinds a player might ask for, to measure each game's bias (<see cref="_games"/>).</summary>
    private static readonly string[] Probes =
    [
        "an action game", "an adventure game", "a role-playing game", "a shooter", "a horror game", "a racing game", "a sports game",
        "a strategy game", "a puzzle game", "a platformer", "a survival game", "an open world game", "a story driven game",
        "a multiplayer game", "a co-op game to play with friends", "a single player game", "a fantasy game with magic",
        "a science fiction game in space", "a war game", "a stealth game", "a fighting game", "a relaxing casual game",
        "a game set in the past", "a game with monsters", "a game with cars", "a game with guns", "a game with swords",
        "a city building game", "a simulation game", "a sequel to a classic",
    ];
    /// <summary>Activity &amp; History's entries, read on this PC.</summary>
    private List<(string Id, float[] Vector)> _activity = [];
    private int _refreshing;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, float[]> _cache = new(StringComparer.Ordinal);
    /// <summary>
    /// The last words typed, as each model read them: the same words are asked of Help, games, Activity and the taught
    /// wordings in turn. Only the last, so what was typed isn't kept.
    /// </summary>
    private Reading? _lastQuery, _lastCommandQuery;

    private sealed record Reading(string Text, float[] Vector);
    private int _loading;
    /// <summary>Whether the model is still wanted: <see cref="Dispose"/> while it loads means it is let go as soon as it has loaded.</summary>
    private volatile bool _wanted;
    private readonly object _publish = new();

    internal AskModelHook(IAskHost host, string localFolder, Action<string> status)
    {
        _host = host;
        _localFolder = localFolder;
        _status = status;
    }

    /// <summary>
    /// The least similarity for a Help section to be offered. Measured on this model with the question set in AskHelpTests
    /// (2026-12-13): Help's own questions scored 0.40 to 0.86 against their section, unrelated ones ("what is the capital
    /// of france", "tell me a joke") 0.26 at most against any.
    /// </summary>
    internal const double MinHelpSimilarity = 0.40;

    internal bool IsReady => _model != null && _phrasings.Count > 0;

    /// <summary>The models are missing or couldn't load (a broken install): Smart Search turns off.</summary>
    internal bool Failed { get; private set; }

    /// <summary>How long the last load took, from Start to ready (for the log and dev captures).</summary>
    internal long LastLoadMs { get; private set; }

    /// <summary>
    /// Least similarity for a game to fit a description ("a scary co-op game"; after its bias), for an
    /// Activity entry to fit a question ("when did my sound settings change"), and for a new wording to mean the same as
    /// one the user taught Smart Search (with the command model: 0.86 before its scale, where the same meaning scored 0.68 to
    /// 0.95 and different ones at most 0.85). Measured (2026-12-14): lightsabers 0.95 for STAR WARS Jedi,
    /// "fantasy rpg with dragons" 0.59, "a scary co-op game" 0.42; of the held-out questions only one passed 0.40.
    /// Activity's right entries scored 0.39 to 0.62, but so did questions about the same thing that weren't about its
    /// history, so the engine asks Activity only questions about the past (<see cref="AskCatalogue.AsksAboutThePast"/>).
    /// </summary>
    internal const double MinGameSimilarity = 0.40, MinActivitySimilarity = 0.38, MinLearnedSimilarity = 0.59;

    /// <summary>A game under <see cref="MinGameSimilarity"/> still fits when it is at least this close and this far ahead of the next.</summary>
    internal const double MinStandoutSimilarity = 0.25, StandoutMargin = 0.2;

    /// <summary>Starts loading in the background, once.</summary>
    internal void Start()
    {
        _wanted = true;
        Failed = false;
        if (_model != null)
        {
            RefreshLibrary();
            return;
        }
        if (Interlocked.Exchange(ref _loading, 1) == 1) return;
        var wordings = Phrasings(_host).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        lock (_publish) _wordings = wordings;
        // The library is read here, on the caller's thread, as the UI may change it; the model reads it once it has loaded.
        var library = ReadLibrary();
        Task.Run(() =>
        {
            // Again when the panel closed while it loaded, so the models were let go, and opened before that was done.
            do { Load(library); }
            while (_wanted && _model == null && !Failed && Interlocked.Exchange(ref _loading, 1) == 0);
        });
    }

    /// <summary>
    /// The settings' wordings again, on the UI's thread: System's tweaks are read after the panel first opens, so the
    /// models would otherwise not know them until the next time it does.
    /// </summary>
    internal void RefreshPhrasings()
    {
        var wordings = Phrasings(_host).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        AskModel? commands;
        lock (_publish)
        {
            _wordings = wordings;
            commands = _commands;
        }
        // Still loading: the load reads them when it is done.
        if (commands != null) Task.Run(() => ReadWordings(commands));
    }

    /// <summary>The numbers for the wordings as they are now, once more if they changed meanwhile.</summary>
    private void ReadWordings(AskModel commands)
    {
        try
        {
            while (true)
            {
                List<string> wordings;
                lock (_publish) wordings = _wordings;
                var vectors = WordingVectors(commands, wordings);
                lock (_publish)
                {
                    if (!ReferenceEquals(_commands, commands)) return;
                    _phrasings = vectors;
                    if (ReferenceEquals(wordings, _wordings)) break;
                }
            }
            _status(string.Empty);
        }
        catch (ObjectDisposedException) { } // let go meanwhile: the panel closed
        catch (Exception ex) { LoggingService.Swallowed("Ask", ex, "reading the settings' names with the matching model"); }
    }

    private List<(string, float[])> WordingVectors(AskModel commands, List<string> wordings)
    {
        var vectors = new List<(string, float[])>(wordings.Count);
        foreach (string wording in wordings) vectors.Add((wording, CommandVector(commands, wording)));
        // The questions written ahead of time for each wording: compared as they are, answered as the wording.
        foreach (var (phrase, questions) in AskQuestions.ByPhrase)
            foreach (string question in questions) vectors.Add((phrase, CommandVector(commands, question)));
        return vectors;
    }

    private void Load((List<(string Id, string Text)> Games, List<(string Id, string Text)> Activity)? library)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            // Both models ship with TrayTrigger, and Smart Search runs only with both: either missing or broken turns it off.
            string? folder = AskModel.FindVerified();
            string? commandFolder = AskModel.FindVerified(AskModel.Commands);
            if (folder == null || commandFolder == null)
            {
                LoggingService.Warn("Ask", $"Smart Search's models aren't beside TrayTrigger.exe ({(folder == null ? AskModel.Main.Name : AskModel.Commands.Name)} missing or changed).");
                Failed = true;
                _status("Smart Search's models are missing from TrayTrigger's folder, so Smart Search was turned off. Reinstalling TrayTrigger puts them back.");
                return;
            }
            var model = AskModel.Load(folder);
            AskModel commands;
            try { commands = AskModel.LoadCommands(commandFolder); }
            catch
            {
                model.Dispose();
                throw;
            }
            List<string> wordings;
            lock (_publish) wordings = _wordings;
            var vectors = WordingVectors(commands, wordings);
            // Help's sections, before the model is in use, so nothing else calls it meanwhile. Kept on disk until Help or
            // the model changes, and in memory while TrayTrigger runs. Without them, the model still matches commands.
            var help = _help;
            if (help.Count == 0)
            {
                try { help = AskHelpVectors.Load(_localFolder, model, _host.Help); }
                catch (ObjectDisposedException) { } // let go meanwhile: the panel closed
                catch (Exception ex) { LoggingService.Swallowed("Ask", ex, "working out Help's sections with the matching model"); }
            }
            bool changed;
            lock (_publish)
            {
                // The panel closed while it loaded: the numbers are kept, the model isn't.
                _help = help;
                _phrasings = vectors;
                if (!_wanted)
                {
                    model.Dispose();
                    commands.Dispose();
                    return;
                }
                _model = model;
                _commands = commands;
                changed = !ReferenceEquals(wordings, _wordings);
            }
            if (changed) ReadWordings(commands);
            RefreshLibrary(library);
            LastLoadMs = timer.ElapsedMilliseconds;
            _status(string.Empty);
            LoggingService.Info("Ask", $"Smart Search's models loaded in {LastLoadMs} ms: {vectors.Count} phrasings, {_help.Count} Help sections; ONNX Runtime from {OnnxRuntimeLoadedFrom()}.");
        }
        catch (Exception ex)
        {
            LoggingService.Error("Ask", $"Smart Search's models couldn't load (ONNX Runtime from {OnnxRuntimeLoadedFrom()}): {ex.Message}", ex);
            Failed = true;
            _status("Smart Search's models couldn't load, so Smart Search was turned off. The log has the details.");
        }
        finally
        {
            Interlocked.Exchange(ref _loading, 0);
        }
    }

    /// <summary>
    /// The Help sections nearest in meaning to the words as typed, best first: each section's link, the sentence its
    /// nearest passage starts at, and how near that passage is.
    /// </summary>
    internal IReadOnlyList<(string Link, int Start, double Similarity)> NearestHelp(string typed)
    {
        var model = _model;
        var help = _help;
        if (model == null || help.Count == 0 || typed.Trim().Length == 0) return [];
        float[] vector;
        try { vector = Query(model, typed.Trim()); }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, "comparing with the matching model");
            return [];
        }
        return help.Select(h => (h.Link, h.Start, Similarity: AskModel.Similarity(vector, h.Vector)))
            .Where(h => h.Similarity >= MinHelpSimilarity)
            .GroupBy(h => h.Link).Select(g => g.MaxBy(h => h.Similarity))
            .OrderByDescending(h => h.Similarity).Take(3).ToList();
    }

    private static readonly string[] PlayStyle = ["player", "co-op", "pvp", "split", "shared", "mmo"];

    /// <summary>A game as the model reads it: its name, genres, play modes and description, Steam's or, with no Steam listing, RAWG's.</summary>
    internal static string GameText(IAskHost host, AskGame game)
    {
        var details = host.SteamDetails(game);
        var rawg = details == null ? host.RawgDetails(game) : null;
        var parts = new List<string> { game.Name };
        string developers = AskCatalogue.DevelopersOf(host, game).Trim();
        if (developers.Length > 0) parts.Add("By " + developers);
        var genres = AskCatalogue.GenresOf(host, game).Concat(LibraryConstants.CategoriesOf(game.Entry)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (genres.Count > 0) parts.Add(string.Join(", ", genres));
        // How it's played, not the store's features (achievements, cloud saves, controller support, HDR).
        var modes = (details?.PlayModes ?? rawg?.PlayModes ?? []).Where(m => PlayStyle.Any(w => m.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        if (modes.Count > 0) parts.Add(string.Join(", ", modes));
        // Steam's player tags, as players describe games ("Relaxing", "Souls-like", "Cozy"): the ten most used not already said.
        var tags = (details?.Tags ?? []).Where(t => !genres.Contains(t, StringComparer.OrdinalIgnoreCase)).Take(10).ToList();
        if (tags.Count > 0) parts.Add(string.Join(", ", tags));
        if (!string.IsNullOrWhiteSpace(details?.ShortDescription)) parts.Add(details!.ShortDescription.Trim());
        // RAWG's text is the whole synopsis: its start, about as long as Steam's short description.
        else if (!string.IsNullOrWhiteSpace(rawg?.Description))
        {
            string text = rawg!.Description.Trim();
            int end = text.Length <= 300 ? text.Length : text.LastIndexOf(' ', 300);
            parts.Add(text[..(end > 0 ? end : 300)]);
        }
        return string.Join(". ", parts);
    }

    /// <summary>An Activity entry as the model reads it: its line and the first line of its detail.</summary>
    internal static string ActivityText(Models.ActivityEntry entry)
    {
        string detail = entry.Detail?.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? string.Empty;
        return detail.Length > 0 ? entry.Text + ". " + detail : entry.Text;
    }

    /// <summary>The library's and Activity's texts as the model reads them; null when they couldn't be read. On the UI's thread.</summary>
    private (List<(string Id, string Text)> Games, List<(string Id, string Text)> Activity)? ReadLibrary()
    {
        try
        {
            return (_host.Games.Where(g => !g.Entry.IsHidden).Select(g => (g.Named.Id, GameText(_host, g))).ToList(),
                _host.Activity.Select(e => (e.Id, ActivityText(e))).ToList());
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, "reading the library for the matching model");
            return null;
        }
    }

    /// <summary>
    /// The library and Activity change while TrayTrigger runs: what is new is read in the background each time the panel
    /// opens. The texts are read on the caller's thread (<see cref="ReadLibrary"/>); the model reads them on another.
    /// </summary>
    private void RefreshLibrary() => RefreshLibrary(ReadLibrary());

    private void RefreshLibrary((List<(string Id, string Text)> Games, List<(string Id, string Text)> Activity)? library)
    {
        var model = _model;
        if (model == null || library is not { } texts || Interlocked.Exchange(ref _refreshing, 1) == 1) return;
        var (games, activity) = texts;
        Task.Run(() =>
        {
            try
            {
                List<(string, float[])> Read(List<(string Id, string Text)> items) =>
                    items.Select(i => (i.Id, _cache.TryGetValue(i.Text, out var v) ? v : _cache[i.Text] = model.Embed(i.Text))).ToList();
                var g = Read(games);
                var a = Read(activity);
                var probes = Probes.Select(p => _cache.TryGetValue("?" + p, out var v) ? v : _cache["?" + p] = model.EmbedQuery(p)).ToList();
                var bias = g.ToDictionary(x => x.Item1, x => probes.Select(p => AskModel.Similarity(p, x.Item2)).OrderByDescending(v => v).Take(10).Average());
                lock (_publish)
                {
                    _games = new GameReading(g, bias);
                    _activity = a;
                }
            }
            catch (ObjectDisposedException) { } // let go meanwhile: the panel closed
            catch (Exception ex) { LoggingService.Swallowed("Ask", ex, "reading the library with the matching model"); }
            finally { Interlocked.Exchange(ref _refreshing, 0); }
        });
    }

    /// <summary>The games whose description fits the words ("a scary co-op game"), best first.</summary>
    internal IReadOnlyList<(string GameId, double Similarity)> NearestGames(string typed)
    {
        var reading = _games;
        // Only the games a plain condition in the words allows ("…i haven't played", "…for kids", "…by fromsoftware").
        var filters = AskCatalogue.LibraryFilters(_host, typed);
        var items = reading.Games;
        if (filters.Count > 0)
        {
            var allowed = _host.Games.Where(g => filters.All(f => f.Keeps(g))).Select(g => g.Named.Id).ToHashSet(StringComparer.Ordinal);
            items = items.Where(i => allowed.Contains(i.Id)).ToList();
        }
        var scored = Nearest(typed, items, double.MinValue, int.MaxValue)
            .Select(n => (n.Item1, Similarity: 2 * n.Item2 - reading.Bias.GetValueOrDefault(n.Item1))).OrderByDescending(n => n.Similarity).ToList();
        if (scored.Count == 0) return [];
        // The conditions alone ("something by cd projekt red"): every game they allow, the closest first.
        if (filters.Count > 0 && !AskCatalogue.DescribesBeyondFilters(typed, filters))
            return scored.Take(8).Select(n => (n.Item1, Similarity: 1.0)).ToList();
        // With conditions the list is already narrowed, so the best of it is shown however loosely it fits. Without, a game
        // passes the floor, or stands well clear of every other ("a western": Red Dead 0.28, the next 0.03).
        double second = scored.Count > 1 ? scored[1].Similarity : double.MinValue;
        bool standsOut = scored[0].Similarity >= MinStandoutSimilarity && scored[0].Similarity - second >= StandoutMargin;
        double floor = filters.Count > 0 || standsOut ? double.MinValue : MinGameSimilarity;
        if (scored[0].Similarity < floor) return [];
        // The clear fits only: those close to the best.
        double least = Math.Max(floor, scored[0].Similarity - 0.15);
        return scored.Where(n => n.Similarity >= least).Take(6).ToList();
    }

    /// <summary>The Activity entries that fit the words ("when did my sound settings change"), best first.</summary>
    internal IReadOnlyList<(string EntryId, double Similarity)> NearestActivity(string typed)
    {
        var found = Nearest(typed, _activity, MinActivitySimilarity, 6);
        return found.Count == 0 ? found : found.Where(f => f.Item2 >= found[0].Item2 - 0.08).ToList();
    }

    private IReadOnlyList<(string, double)> Nearest(string typed, List<(string Id, float[] Vector)> items, double least, int most)
    {
        var model = _model;
        if (model == null || items.Count == 0 || typed.Trim().Length == 0) return [];
        float[] vector;
        try { vector = Query(model, typed.Trim()); }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, "comparing with the matching model");
            return [];
        }
        var found = items.Select(i => (i.Id, Similarity: AskModel.Similarity(vector, i.Vector))).Where(i => i.Similarity >= least)
            .OrderByDescending(i => i.Similarity).Take(most).ToList();
        return found;
    }

    /// <summary>What was typed, read as a question; the last words are kept, as they are asked of Help, games and Activity.</summary>
    private float[] Query(AskModel model, string text)
    {
        if (_lastQuery is { } last && last.Text == text) return last.Vector;
        var vector = model.EmbedQuery(text);
        _lastQuery = new Reading(text, vector);
        return vector;
    }

    /// <summary>
    /// The wordings the user taught Smart Search (a line picked for words it didn't know) that mean the same as these
    /// words, with the phrase each was taught; best first. Exact words are the engine's own; this is for new ones.
    /// </summary>
    internal IReadOnlyList<(string Phrase, double Similarity)> NearestLearned(string cleaned)
    {
        // Only with the command model: the matching model, trained to find passages, scores opposites alike ("kill the hdr
        // thing" and "turn on the hdr thing" 0.83, against 0.85 for "turn off the hdr thing"); the command model keeps
        // them apart (0.78 against 0.89).
        var model = _commands;
        var learned = _host.Settings.AskLearnedPhrases.ToList();
        if (model == null || learned.Count == 0 || cleaned.Length == 0) return [];
        try
        {
            // The taught wordings are kept (500 at most); the words typed only until the next.
            var vector = _lastCommandQuery is { } last && last.Text == cleaned ? last.Vector : model.Embed(cleaned);
            _lastCommandQuery = new Reading(cleaned, vector);
            return learned.Where(l => l.Text != cleaned)
                .Select(l => (l.Phrase, Similarity: model.Score(vector, CommandVector(model, l.Text))))
                .Where(l => l.Similarity >= MinLearnedSimilarity)
                .GroupBy(l => l.Phrase, StringComparer.OrdinalIgnoreCase).Select(g => g.MaxBy(l => l.Similarity))
                .OrderByDescending(l => l.Similarity).Take(2).ToList();
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, "comparing with the matching model");
            return [];
        }
    }

    /// <summary>The command model's numbers for a text, kept for next time.</summary>
    private float[] CommandVector(AskModel commands, string text) =>
        _cache.TryGetValue("mt:" + text, out var v) ? v : _cache["mt:" + text] = commands.Embed(text);

    /// <summary>The phrasings nearest in meaning to the text, game names put back, best first.</summary>
    internal IReadOnlyList<(string Phrase, double Similarity)> Nearest(string cleaned)
    {
        var model = _model;
        if (model == null || _phrasings.Count == 0 || cleaned.Length == 0) return [];
        var (rest, game, plain) = TakeOutGameAndHow(_host, cleaned);
        // Both models load together, or neither does: the command model is gone only while closing.
        if (_commands is not { } commands) return [];
        float[] withGame, asTyped;
        try
        {
            withGame = commands.Embed(rest.Length > 0 ? rest : cleaned);
            // A game named in passing may not be one ("control" in "can I control windows"): the phrasings without a game
            // are compared with the words as typed, so they still get a say.
            asTyped = game != null && !plain ? commands.Embed(cleaned) : withGame;
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, "comparing with the matching model");
            return [];
        }
        return _phrasings
            .Where(p => game == null ? !p.Phrase.Contains(GameSlot) : p.Phrase.Contains(GameSlot) || !plain)
            .Select(p => p.Phrase.Contains(GameSlot)
                ? (Phrase: p.Phrase.Replace(GameSlot, game!.Name), Similarity: commands.Score(withGame, p.Vector), Game: true)
                : (Phrase: p.Phrase, Similarity: commands.Score(asTyped, p.Vector), Game: false))
            .Where(p => p.Similarity >= (p.Game ? MinSimilarityWithGame : MinSimilarity))
            .Select(p => (p.Phrase, p.Similarity))
            .GroupBy(p => p.Phrase, StringComparer.OrdinalIgnoreCase).Select(g => g.MaxBy(p => p.Similarity))
            .OrderByDescending(p => p.Similarity)
            .Take(3)
            .ToList();
    }

    /// <summary>The words with the game they name replaced by {game}, and that game; the words as they were when none is named.</summary>
    internal (string Remainder, AskNamed? Game) TakeOutGame(string cleaned) => TakeOutGame(_host, cleaned);

    internal static (string Remainder, AskNamed? Game) TakeOutGame(IAskHost host, string cleaned)
    {
        var (rest, game, _) = TakeOutGameAndHow(host, cleaned);
        return (rest, game);
    }

    /// <summary>
    /// As <see cref="TakeOutGame(IAskHost, string)"/>, and whether the game was named plainly: not one ordinary word that only
    /// starts a longer name ("control" in "can I control windows" is not CONTROL Resonant).
    /// </summary>
    internal static (string Remainder, AskNamed? Game, bool Plain) TakeOutGameAndHow(IAskHost host, string cleaned)
    {
        var words = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var names = host.Games.Select(g => g.Named).ToList();
        (int Start, int Length, AskNamed Item, double Score)? best = null;
        for (int length = Math.Min(6, words.Length); length >= 1; length--)
            for (int start = 0; start + length <= words.Length; start++)
            {
                var span = words.Skip(start).Take(length).ToList();
                if (span.All(AskText.IsStop)) continue;
                var found = AskNames.Best(AskNames.Match(span, names));
                if (found.Count != 1 || found[0].Score < AskNames.AllWords) continue;
                if (best == null || found[0].Score > best.Value.Score || (found[0].Score == best.Value.Score && length > best.Value.Length))
                    best = (start, length, found[0].Item, found[0].Score);
            }
        if (best is not { } b) return (cleaned, null, false);
        var rest = words.Take(b.Start).Append(GameSlot).Concat(words.Skip(b.Start + b.Length));
        bool plain = !(b.Length == 1 && b.Score < AskNames.Exact && b.Score > AskNames.Initials);
        return (string.Join(' ', rest), b.Item, plain);
    }

    /// <summary>
    /// What the model compares with: Ask's own phrasings for its commands, questions, problems, settings and pages.
    /// "{game}" stands for any game. Each is a wording Ask itself understands, so "Did you mean" always leads somewhere.
    /// </summary>
    internal static IEnumerable<string> Phrasings(IAskHost host)
    {
        string[] withGame =
        [
            "play {game}", "play {game} without changes", "what will {game} change", "{game} details", "edit {game}", "favorite {game}",
            "unfavorite {game}", "hide {game}", "unhide {game}", "profile aggressive for {game}", "profile optimized for {game}", "profile off for {game}",
            "hdr on for {game}", "hdr off for {game}", "auto hdr on for {game}", "auto hdr off for {game}", "dlss on for {game}", "dlss off for {game}",
            "cores auto for {game}", "cores vcache for {game}", "run {game} as admin", "close launcher for {game}", "suspend {game}", "close {game}",
            "force close {game}", "open folder for {game}", "open store page for {game}", "pcgamingwiki for {game}", "verify files for {game}",
            "refresh info for {game}", "create shortcut for {game}", "rename {game}", "change cover for {game}", "remove {game}",
            "how long {game} this week", "how long {game} all time", "when did i last play {game}", "who developed {game}", "when was {game} released",
            "does {game} support controller", "does {game} support hdr", "can my pc run {game}", "{game} won't start", "{game} stutters",
            "start {game}", "make {game} run as fast as possible", "get rid of {game}",
        ];
        foreach (string phrase in withGame) yield return phrase;

        string[] general =
        [
            "what can i ask", "undo", "play last game", "play something", "stats this week", "stats this month", "most played", "what did i play yesterday",
            "what changed last night", "any problems this week", "is my pc back to normal", "what is running", "how many games", "biggest games",
            "games i never played", "my gpu", "my cpu", "how much memory", "what version", "check for updates", "open settings", "open play stats",
            "open activity", "fullscreen mode", "desktop mode", "my game stutters", "game won't start", "sound comes out of the wrong speakers",
            "screen looks washed out", "wrong monitor", "mouse acceleration", "my pc didn't go back to normal", "launcher stays open", "background apps",
            "low fps", "fans are loud", "controller doesn't work", "my game is missing", "run stutter check",
            "which games take up the most space", "did my pc go back to how it was", "turn off mouse acceleration",
        ];
        foreach (string phrase in general) yield return phrase;

        foreach (var control in host.Controls)
        {
            string subject = AskCatalogue.Spoken(control, host);
            if (control.Kind == AskControlKind.Toggle) { yield return subject + " on"; yield return subject + " off"; }
            else yield return control.Label;
        }
        foreach (var place in host.Places.Where(p => !p.IsHelp)) yield return "open " + place.Title;
        foreach (var learned in host.Settings.AskLearnedPhrases) yield return learned.Phrase;
    }

    public void Dispose()
    {
        lock (_publish)
        {
            _wanted = false;
            _model?.Dispose();
            _model = null;
            _commands?.Dispose();
            _commands = null;
        }
    }

    /// <summary>Where this process loaded onnxruntime.dll from: beside the exe, or (wrongly) Windows' own older copy in System32.</summary>
    private static string OnnxRuntimeLoadedFrom()
    {
        try
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            foreach (System.Diagnostics.ProcessModule m in self.Modules)
                if (string.Equals(m.ModuleName, "onnxruntime.dll", StringComparison.OrdinalIgnoreCase)) return m.FileName;
            return "nowhere yet";
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, "finding where onnxruntime.dll was loaded from");
            return "an unknown place";
        }
    }
}
