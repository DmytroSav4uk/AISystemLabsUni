using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ExcelDataReader;
using Microsoft.Extensions.Logging;
using StreetFighterML.Models;

namespace StreetFighterML.Components.Services
{
    public sealed record ChatTurn(string Role, string Content)
    {
        public const string User = "user";
        public const string Assistant = "assistant";
    }

    public class OllamaService
    {
        private const string ModelName = "ingrid";
        private const int TipsMaxSentences = 3;
        private const int ChatMaxSentences = 4;
        private const int SmallTalkMaxSentences = 3;
        private const int MaxAttempts = 2;
        private const int MaxHistoryTurns = 8;
        private const int SmallTalkHistoryTurns = 2;
        private const int CasualMaxWords = 6;
        private const int MaxUserMessageLength = 500;
        private const int ContextWindow = 8192;
        private const int NotesBudget = 2600;
        private const int OverviewBudget = 1200;
        private const int LineCap = 330;

        private const string ContextRole = "system";

        private const string Persona = "You are Ingrid, a warm and friendly Street Fighter 6 coach. ";

        private const string MovesReminder =
            "\n\n(Answer as Ingrid in 2-4 short sentences. Name moves only if they really help answer the question, " +
            "and only moves from the MOVES OF lists. Never write button codes or notation; the app adds inputs itself.)";

        private const string GuideMovesReminder =
            "\n\n(Answer as Ingrid in 2-4 short sentences, using only the GUIDE NOTES and the MOVES OF list. " +
            "If they do not cover the question, say you are not sure instead of inventing facts. " +
            "Name only moves from the MOVES OF list. Never write button codes or notation; the app adds inputs itself.)";

        private const string NoMovesReminder =
            "\n\n(This is a friendly or casual message. Answer warmly as Ingrid in 1-3 short sentences, greet or converse naturally, " +
            "and do NOT name any move, combo, or button. Never write button codes or notation.)";

        private static readonly Regex GameplayRx = new(
            @"\b(combo\w*|moves?|special\w*|super\w*|sa[123]|jump\w*|anti[- ]?air\w*|wake[- ]?up|oki|neutral|" +
            @"defen[sc]e\w*|offen[sc]e\w*|pressure|attack\w*|block\w*|parry|drive|impact|rush|reversal|throw\w*|" +
            @"tech\w*|frames?|frame[- ]?data|option\w*|fireball\w*|projectile\w*|zon(?:e|ing)|poke\w*|whiff\w*|" +
            @"punish\w*|counter\w*|beat|fight\w*|play\w*|match-?ups?|strateg\w*|tactic\w*|tips?|advice|corner|" +
            @"knockdown|safe|unsafe|cancel\w*|set-?ups?|buttons?|kicks?|punch\w*|normals?|inputs?|learn|practi[cs]e|" +
            @"train\w*|improve|win|lose|losing|stuck|bait\w*|mix-?ups?|dodge|escape|approach|spacing|range|damage|" +
            @"startup|recovery|hitbox\w*|stance|combin\w*|use\w*|using|how\s+to|instruction\w*|perform\w*|execut\w*|" +
            @"прийом\w*|комбо\w*|комбін\w*|грат\w*|удар\w*|порад\w*|захист\w*|атак\w*|супер\w*|використ\w*|викону\w*|" +
            @"як\s+(?:зробити|робити|користуватись|застосувати))\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InputIntentRx = new(
            @"\b(?:how\s+(?:do\s+i|to|can\s+i)\s+(?:use|cast|do|perform|execute|input|press|activate)|" +
            @"inputs?|commands?|buttons?|combination|cast|" +
            @"як\s+(?:зробити|виконати|ввести|кастувати|використати|використовувати|робити)|" +
            @"які\s+кнопки|інпут\w*|комбінаці\w*)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex StrategyRx = new(
            @"\b(?:when|after|into|cancel\w*|punish\w*|anti[- ]?air|why|should|worth|safe|unsafe|frames?|startup|recovery|" +
            @"on\s+block|коли|після|чому|варто|безпечн\w*)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ListIntentRx = new(
            @"\b(?:list|all|every|which|what\s+are|show|які|список|всі|перелік)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CyrillicRx = new(@"\p{IsCyrillic}", RegexOptions.Compiled);

        private static readonly Regex WordRx = new(@"[\p{L}\p{N}']{4,}", RegexOptions.Compiled);

        private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "with", "that", "this", "what", "have", "from", "your", "about", "does", "they", "them", "their",
            "when", "where", "which", "would", "could", "should", "there", "into", "then", "than", "best",
            "good", "some", "more", "also", "like", "just", "play", "give", "tell", "make", "need", "want"
        };

        private static readonly SemaphoreSlim LoadLock = new(1, 1);
        private static GuideBook? _guides;
        private static MoveCatalog? _catalog;
        private static readonly ConcurrentDictionary<string, MoveMarkup> MarkupCache = new();

        private readonly HttpClient _httpClient;
        private readonly CharacterGuideService _guideData;
        private readonly ILogger<OllamaService> _logger;

        private sealed record Scope(string Player, string Opponent, bool IsGuide)
        {
            public string Label => IsGuide ? Player : $"{Player} vs {Opponent}";
            public string Owners => IsGuide ? Player : $"{Player} or {Opponent}";
        }

        public OllamaService(HttpClient httpClient, CharacterGuideService guideData, ILogger<OllamaService> logger)
        {
            _httpClient = httpClient;
            _guideData = guideData;
            _logger = logger;

            if (_httpClient.BaseAddress == null)
            {
                _httpClient.BaseAddress = new Uri("http://localhost:11434/");
            }
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        public Task<string> GetMatchupTipsAsync(string playerChar, string opponentChar, CancellationToken ct = default)
        {
            _logger.LogInformation("[Ingrid] Matchup tips requested for {Player} vs {Opponent}", playerChar, opponentChar);
            return RunCoachAsync(new Scope(playerChar, opponentChar, false), Array.Empty<ChatTurn>(), null, ct);
        }

        public Task<string> GetChatReplyAsync(
            string playerChar, string opponentChar,
            IReadOnlyList<ChatTurn> history, string userMessage,
            CancellationToken ct = default)
        {
            userMessage = Prepare(userMessage);
            _logger.LogInformation("[Ingrid] Chat {Player} vs {Opponent}: {Question}", playerChar, opponentChar, userMessage);
            return RunCoachAsync(new Scope(playerChar, opponentChar, false), history, userMessage, ct);
        }

        public async Task<string> GetGuideReplyAsync(
            string character, IReadOnlyList<ChatTurn> history, string userMessage,
            CancellationToken ct = default)
        {
            userMessage = Prepare(userMessage);
            if (userMessage.Length == 0) return "";

            _logger.LogInformation("[Ingrid] Guide {Character}: {Question}", character, userMessage);

            string? inputAnswer = await TryMoveInputAnswerAsync(character, userMessage);
            if (inputAnswer != null) return inputAnswer;

            string? listAnswer = await TryCategoryListAnswerAsync(character, userMessage);
            if (listAnswer != null) return listAnswer;

            return await RunCoachAsync(new Scope(character, character, true), history, userMessage, ct);
        }

        private async Task<string?> TryMoveInputAnswerAsync(string character, string message)
        {
            if (!InputIntentRx.IsMatch(message) || StrategyRx.IsMatch(message)) return null;

            try
            {
                var guide = await _guideData.GetGuideAsync(character);
                string messageKey = MoveNames.Norm(message);

                var card = guide.Moves
                    .Where(c => c.Name.Length > 2 && !string.IsNullOrWhiteSpace(c.ClassicInput))
                    .Where(c => messageKey.Contains(MoveNames.Norm(c.Name)))
                    .OrderByDescending(c => c.Name.Length)
                    .FirstOrDefault();
                if (card == null) return null;

                string answer = $"To use {card.Name} you must press these buttons: ````{card.ClassicInput}````";

                _logger.LogInformation("[Ingrid] Input answer for {Move}: {Input}", card.Name, card.ClassicInput);
                return answer;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Ingrid] Could not build the move input answer.");
                return null;
            }
        }

        private async Task<string?> TryCategoryListAnswerAsync(string character, string message)
        {
            if (!ListIntentRx.IsMatch(message) || StrategyRx.IsMatch(message)) return null;

            try
            {
                var catalog = await LoadCatalogAsync();
                if (catalog.IsEmpty) return null;

                var found = catalog.FindCategoryList(character, message);
                if (found == null) return null;

                string text = $"{character}'s {found.Value.Label.ToLowerInvariant()}: {string.Join(", ", found.Value.Names)}.";
                _logger.LogInformation("[Ingrid] Category list answer for {Character}: {Label} ({Count})",
                    character, found.Value.Label, found.Value.Names.Count);

                return GetMarkup(catalog, new Scope(character, character, true)).Annotate(text);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Ingrid] Could not build the category list answer.");
                return null;
            }
        }

        private static string Prepare(string? message)
        {
            message = (message ?? "").Trim();
            return message.Length > MaxUserMessageLength ? message[..MaxUserMessageLength] : message;
        }

        private static string? CheckSpecialPhrases(string? userMessage)
        {
            if (string.IsNullOrWhiteSpace(userMessage)) return null;

            var cleaned = userMessage.Trim().TrimEnd('!', '?', '.').ToLowerInvariant();

            if (cleaned == "слава україні") return "Героям Слава!";
            if (cleaned == "glory to ukraine") return "Glory to the heroes.";
            if (cleaned == "слава нації") return "Смерть ворогам!";
            if (cleaned == "glory to the nation") return "Death to enemies.";
            if (cleaned == "україна") return "Понад усе!";
            if (cleaned == "ukraine") return "Above all!";
            if (cleaned.Contains("путін") || cleaned.Contains("хто такий путін")) return "Хуйло.";
            if (cleaned.Contains("putin")) return "Huilo.";

            return null;
        }
        private async Task<string> RunCoachAsync(
            Scope scope, IReadOnlyList<ChatTurn> history, string? userMessage, CancellationToken ct)
        {
            string? shortcut = CheckSpecialPhrases(userMessage);
            if (shortcut != null) return shortcut;

            MoveCatalog catalog;
            MoveMarkup markup;
            try
            {
                catalog = await LoadCatalogAsync();
                markup = GetMarkup(catalog, scope);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Ingrid] Error reading move data.");
                return "Ingrid cannot find her scrolls right now. Try again in a moment, little one.";
            }

            bool movesAllowed = userMessage == null || !IsCasualChat(userMessage, markup);
            int maxSentences = userMessage == null ? TipsMaxSentences
                                     : movesAllowed ? ChatMaxSentences
                                     : SmallTalkMaxSentences;

            string contextPrompt;
            try
            {
                if (!movesAllowed)
                {
                    contextPrompt = BuildSmallTalkPrompt(scope);
                }
                else if (scope.IsGuide)
                {
                    var guide = await _guideData.GetGuideAsync(scope.Player);
                    string notes = markup.ToPlainLanguage(BuildGuideNotes(guide, userMessage ?? "", NotesBudget));
                    contextPrompt = BuildGuidePrompt(scope.Player, catalog.BuildMoveLists(scope.Player, scope.Player), notes);
                }
                else
                {
                    var guides = await LoadGuidesAsync();
                    string facts = catalog.BuildMoveLists(scope.Player, scope.Opponent) +
                                   markup.ToPlainLanguage(guides.BuildNotes(scope.Player, scope.Opponent));
                    contextPrompt = BuildMatchupPrompt(scope.Player, scope.Opponent, facts);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Ingrid] Error reading Excel data.");
                return "Ingrid cannot find her scrolls right now. Try again in a moment, little one.";
            }

            if (catalog.IsEmpty)
                _logger.LogWarning("[Ingrid] Move catalog is empty: replies will have NO input markup and no move validation.");
            _logger.LogInformation("[Ingrid] Moves allowed in answer: {Allowed}", movesAllowed);

            var messages = new List<ChatTurn> { new(ContextRole, contextPrompt) };

            IEnumerable<ChatTurn> recent = !movesAllowed
                ? history.TakeLast(SmallTalkHistoryTurns)
                : history.Count > MaxHistoryTurns
                    ? history.Take(1).Concat(history.TakeLast(MaxHistoryTurns - 1))
                    : history;

            foreach (var turn in recent)
            {
                string content = turn.Role == ChatTurn.Assistant ? MoveMarkup.StripMarkup(turn.Content) : turn.Content;
                messages.Add(new ChatTurn(turn.Role, content));
            }

            if (!string.IsNullOrWhiteSpace(userMessage))
            {
                string reminder = !movesAllowed ? NoMovesReminder
                                : scope.IsGuide ? GuideMovesReminder
                                : MovesReminder;
                messages.Add(new ChatTurn(ChatTurn.User, userMessage + reminder));
            }
            else
            {
                messages.Add(new ChatTurn(ChatTurn.User,
                    $"Give me your best matchup tips for {scope.Player} vs {scope.Opponent}." + MovesReminder));
            }

            string lastClean = "";
            string? retryNote = null;
            try
            {
                for (int attempt = 0; attempt < MaxAttempts; attempt++)
                {
                    ct.ThrowIfCancellationRequested();

                    double? temperature = attempt == 0 ? null : 0.15;
                    var outgoing = attempt == 0 || retryNote == null
                        ? messages
                        : WithNoteOnLastMessage(messages, retryNote);

                    string raw = await CallOllamaAsync(outgoing, temperature, ct);
                    string clean = ReplyCleaner.Clean(raw, maxSentences);

                    string? wrongMove = catalog.FindMoveNotOwnedBy(clean, scope.Player, scope.Opponent);
                    bool unwantedMove = !movesAllowed && markup.ContainsMove(clean);

                    if (clean.Length > 0 && wrongMove == null && !unwantedMove)
                    {
                        string answer = markup.Annotate(clean);
                        _logger.LogInformation("[Ingrid] Attempt {Attempt} raw: {Raw} | Final: {Answer}", attempt + 1, raw, answer);
                        return answer;
                    }

                    _logger.LogWarning(
                        "[Ingrid] Rejected answer (attempt {Attempt}, wrong move: {Move}, unwanted move: {Unwanted}). Raw: {Raw}",
                        attempt + 1, wrongMove ?? "none", unwantedMove, raw);

                    lastClean = clean;
                    retryNote = wrongMove != null
                        ? $"\nImportant: do not mention \"{wrongMove}\"; it is not a move of {scope.Owners}.\n"
                        : unwantedMove
                            ? "\nImportant: this question needs no move advice. Do not name any move, combo or button.\n"
                            : null;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Ingrid] Error in Ollama communication.");
                return $"Ollama connection error: {ex.Message}";
            }

            var safeSentences = ReplyCleaner.SplitSentences(lastClean)
                .Where(s => catalog.FindMoveNotOwnedBy(s, scope.Player, scope.Opponent) == null &&
                            (movesAllowed || !markup.ContainsMove(s)));
            string safeText = string.Join(" ", safeSentences);

            if (safeText.Length > 0) return markup.Annotate(safeText);

            return movesAllowed
                ? "Hmph, the answer slipped away from me. Ask me once more, dear one."
                : "Hmm, I did not quite catch that, little one. Tell me what is on your mind!";
        }

        private static bool IsCasualChat(string message, MoveMarkup markup)
        {
            if (GameplayRx.IsMatch(message) || markup.ContainsMove(message)) return false;

            int words = message.Split(new[] { ' ', '\t', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
            return words <= CasualMaxWords;
        }

        private static List<ChatTurn> WithNoteOnLastMessage(List<ChatTurn> messages, string note)
        {
            var copy = new List<ChatTurn>(messages);
            var last = copy[^1];
            copy[^1] = last with { Content = last.Content + note };
            return copy;
        }

        private static string BuildMatchupPrompt(string playerChar, string opponentChar, string facts) =>
            Persona + "\n" +
            $"Player character: {playerChar}\n" +
            $"Opponent: {opponentChar}\n\n" +
            "CRITICAL RULES:\n" +
            "1. Mention only moves listed in the MOVES OF lists (use their exact names) or described in the GUIDE NOTES.\n" +
            "2. Never give a move to a character whose list does not contain it.\n" +
            "3. Never write button codes, numbers, directions or notation (like 236P, 2MK, [4]6P, j.HP). " +
            "Describe normal attacks in plain words, e.g. \"crouching medium kick\" or \"heavy punch\". " +
            "The app attaches the exact inputs to every move itself.\n" +
            "4. Plain sentences only: no headings, no bold text, no lists, no markdown. " +
            "Do not start with \"Certainly\" or \"Sure\"; go straight to the advice.\n\n" +
            $"GUIDE NOTES:\n{facts}\n" +
            "Give your advice now.";

        private static string BuildGuidePrompt(string character, string moveLists, string notes) =>
            Persona + "\n" +
            $"Character being discussed: {character}\n\n" +
            "CRITICAL RULES:\n" +
            "1. Answer ONLY from the GUIDE NOTES and the MOVES OF list below. If they do not cover the question, " +
            "say you are not sure and give only very general advice. Never invent facts, numbers or frame data.\n" +
            "2. Mention only moves listed in the MOVES OF list (use their exact names) or described in the GUIDE NOTES.\n" +
            "3. Quote frame numbers only if they appear in the GUIDE NOTES.\n" +
            "4. Never write button codes, numbers, directions or notation (like 236P, 2MK, [4]6P, j.HP). " +
            "Describe normal attacks in plain words, e.g. \"crouching medium kick\". " +
            "The app attaches the exact inputs to every move itself.\n" +
            "5. If the player asks how to use or combo a specific move, give a short practical instruction: " +
            "when to use it (neutral, anti-air, punish, pressure, wake-up), what to cancel or follow it up with, " +
            "and any risk (recovery, on block) that appears in the GUIDE NOTES. Do not describe what the name means.\n" +
            "6. Plain sentences only: no headings, no bold text, no lists, no markdown. " +
            "Do not start with \"Certainly\" or \"Sure\"; go straight to the answer.\n" +
            "7. When asked which move is best, compare the moves in ALL MOVES using their frame data and pick one " +
            "of the right category; do not default to the first move you see.\n\n" +
            moveLists + "\n" +
            $"GUIDE NOTES:\n{notes}\n" +
            "Answer the player's question now.";

        private static string BuildSmallTalkPrompt(Scope scope) =>
            Persona +
            (scope.IsGuide
                ? $"The player is reading the guide for {scope.Player}.\n\n"
                : $"The player is playing {scope.Player} against {scope.Opponent}.\n\n") +
            "RULES:\n" +
            "1. Respond naturally to greetings, farewells, thanks, or casual conversation as Ingrid in 1-3 short sentences.\n" +
            "2. This is casual chat. Do NOT give gameplay advice and do NOT name any move, combo, special, super " +
            "or button, and never write button codes or notation.\n" +
            "3. If the question is not about Street Fighter, answer very briefly or politely say you only coach " +
            "Street Fighter 6. Never write code or long texts.";


        private static string BuildGuideNotes(CharacterGuide guide, string question, int budget)
        {
            var words = Keywords(question);
            var items = new List<(string Text, double Score, int Order)>();
            int order = 0;

            foreach (var page in new[] { "Strategy", "Combos" })
            {
                if (!guide.Pages.TryGetValue(page, out var sections)) continue;

                foreach (var section in sections)
                {
                    foreach (var group in section.Groups)
                    {
                        string tag = string.Join(" / ", new[] { page, section.Title, group.Title }.Where(x => x.Length > 0));

                        foreach (var block in group.Blocks)
                        {
                            if (block.Type is "Table header" or "Table caption") continue;

                            double score = Overlap(words, block.Text) + (page == "Strategy" ? 0.3 : 0.1);
                            items.Add(($"[{tag}] {Shorten(block.Text, LineCap)}", score, order++));
                        }
                    }
                }
            }

            foreach (var card in guide.Moves)
            {
                string body = string.Join(" ",
                    new[] { FrameSummary(card), card.Description }
                        .Concat(card.Notes)
                        .Where(x => !string.IsNullOrWhiteSpace(x)));
                if (body.Length == 0) continue;

                string where = card.Section + " " + card.Subsection;

                double score = Overlap(words, card.Name + " " + where + " " + body);
                if (words.Any(w => card.Name.Contains(w, StringComparison.OrdinalIgnoreCase))) score += 3;
                if (words.Any(w => where.Contains(w, StringComparison.OrdinalIgnoreCase))) score += 1.5;
                if (score <= 0) continue;

                items.Add(($"[Move: {card.Name} / {card.Section}] {Shorten(body, LineCap * 2)}", score, order++));
            }

            var sb = new StringBuilder();
            foreach (var item in items.OrderByDescending(i => i.Score).ThenBy(i => i.Order))
            {
                if (sb.Length + item.Text.Length + 1 > budget) continue;
                sb.AppendLine(item.Text);
            }

            var overview = new StringBuilder();
            foreach (var card in guide.Moves.OrderBy(c => OverviewRank(c.Section)))
            {
                string frames = CompactFrames(card);
                if (frames.Length == 0) continue;

                string line = $"{card.Name} ({card.Section}): {frames}";
                if (overview.Length + line.Length + 1 > OverviewBudget) break;
                overview.AppendLine(line);
            }
            if (overview.Length > 0)
            {
                sb.AppendLine("ALL MOVES (frame data summary):");
                sb.Append(overview);
            }

            return sb.ToString();
        }

        private static int OverviewRank(string section) =>
            section.Contains("Command", StringComparison.OrdinalIgnoreCase) ? 0
            : section.Contains("Normal", StringComparison.OrdinalIgnoreCase)
              || section.Contains("Throw", StringComparison.OrdinalIgnoreCase)
              || section.Contains("Drive", StringComparison.OrdinalIgnoreCase) ? 2
            : 1;

        private static string FrameSummary(MoveCard card)
        {
            var table = card.Tables.FirstOrDefault(t => t.Headers.Count > 0 && t.Rows.Count > 0);
            if (table == null) return "";

            var row = table.Rows[0];
            var parts = new List<string>();
            foreach (var header in new[] { "Startup", "Active", "Recovery", "On Hit", "On Block" })
            {
                int idx = table.Headers.FindIndex(h => h.Equals(header, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0 && idx < row.Count && row[idx].Length > 0)
                    parts.Add($"{header.ToLowerInvariant()} {row[idx]}");
            }
            return parts.Count > 0 ? "Frame data: " + string.Join(", ", parts) + "." : "";
        }

        private static string CompactFrames(MoveCard card)
        {
            var table = card.Tables.FirstOrDefault(t => t.Headers.Count > 0 && t.Rows.Count > 0);
            if (table == null) return "";

            var row = table.Rows[0];
            var parts = new List<string>();
            foreach (var (header, label) in new[] { ("Startup", "startup"), ("On Hit", "on hit"), ("On Block", "on block") })
            {
                int idx = table.Headers.FindIndex(h => h.Equals(header, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0 && idx < row.Count && row[idx].Length > 0)
                    parts.Add($"{label} {row[idx]}");
            }
            return string.Join(", ", parts);
        }

        private static List<string> Keywords(string text) =>
            WordRx.Matches(text ?? "").Select(m => m.Value.ToLowerInvariant())
                .Where(w => !StopWords.Contains(w))
                .Distinct()
                .ToList();

        private static double Overlap(List<string> words, string text) =>
            words.Count(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

        private static string Shorten(string text, int cap)
        {
            if (text.Length <= cap) return text;
            var cut = text[..cap];
            int idx = cut.LastIndexOfAny(new[] { '.', '!', '?' });
            return idx > cap / 2 ? cut[..(idx + 1)] : cut.TrimEnd() + "…";
        }

        private async Task<GuideBook> LoadGuidesAsync()
        {
            if (_guides != null) return _guides;

            await LoadLock.WaitAsync();
            try
            {
                if (_guides != null) return _guides;

                using var stream = await FileSystem.OpenAppPackageFileAsync("CharacterGuides.xlsx");
                using var reader = ExcelReaderFactory.CreateReader(stream);
                _guides = GuideBook.FromDataSet(reader.AsDataSet());
                return _guides;
            }
            finally
            {
                LoadLock.Release();
            }
        }

        private async Task<MoveCatalog> LoadCatalogAsync()
        {
            if (_catalog != null) return _catalog;

            await LoadLock.WaitAsync();
            try
            {
                if (_catalog != null) return _catalog;

                try
                {
                    using var stream = await FileSystem.OpenAppPackageFileAsync("sf6_moves.xlsx");
                    using var reader = ExcelReaderFactory.CreateReader(stream);
                    var dataSet = reader.AsDataSet(new ExcelDataSetConfiguration
                    {
                        ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = true }
                    });

                    var catalog = MoveCatalog.FromTable(dataSet.Tables.Count > 0 ? dataSet.Tables[0] : null);
                    _logger.LogInformation("[Ingrid] Loaded {Count} moves from sf6_moves.xlsx.", catalog.Count);

                    if (catalog.IsEmpty) return catalog;
                    MarkupCache.Clear();
                    _catalog = catalog;
                    return catalog;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[Ingrid] Could not load sf6_moves.xlsx; move markup disabled for this request.");
                    return MoveCatalog.Empty;
                }
            }
            finally
            {
                LoadLock.Release();
            }
        }

        private static MoveMarkup GetMarkup(MoveCatalog catalog, Scope scope)
        {
            if (catalog.IsEmpty) return new MoveMarkup(catalog, scope.Player, scope.Opponent);

            string key = MoveNames.Norm(scope.Player) + "|" + MoveNames.Norm(scope.Opponent);
            return MarkupCache.GetOrAdd(key, _ => new MoveMarkup(catalog, scope.Player, scope.Opponent));
        }

        private async Task<string> CallOllamaAsync(IReadOnlyList<ChatTurn> messages, double? temperature, CancellationToken ct)
        {
            var requestBody = new
            {
                model = ModelName,
                stream = false,
                keep_alive = "30m",
                options = temperature.HasValue
                    ? (object)new { temperature = temperature.Value, num_ctx = ContextWindow }
                    : new { num_ctx = ContextWindow },
                messages = messages.Select(m => new { role = m.Role, content = m.Content }).ToArray()
            };

            using var content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");
            using var response = await _httpClient.PostAsync("api/chat", content, ct);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.GetProperty("message").GetProperty("content").GetString() ?? "";
        }
    }
}