using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace StreetFighterML.Components.Services
{
    internal sealed record MoveRow(string Character, string Name, string Input, string Category);

    internal sealed record MoveEntry(string Name, string Input, bool Scalable);

    internal sealed class Lexicon
    {
        public Dictionary<string, MoveEntry> ByName { get; } = new();

        public Dictionary<string, string> NameByInput { get; } = new(StringComparer.Ordinal);
    }

    internal static class MoveNames
    {
        public const string Before = @"(?<![\p{L}\p{N}])";
        public const string After = @"(?![\p{L}\p{N}])";

        private static readonly Regex LeadModifierRx =
            new(@"^(?:Quick|Aerial|Air|Run)[\s~]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static IEnumerable<(string Name, bool IsAlias)> Variants(string rawName)
        {
            foreach (var part in rawName.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                yield return (part, false);

                var stripped = LeadModifierRx.Replace(part, "");
                if (stripped.Length != part.Length && stripped.Length >= 7)
                    yield return (stripped, true);
            }
        }

        public static string Key(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString().Replace("ou", "o");
        }

        public static string Norm(string s) =>
            new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        public static string Pattern(string name)
        {
            var sb = new StringBuilder();
            bool inSeparator = false;

            foreach (char ch in name.Trim().Normalize(NormalizationForm.FormC))
            {
                if (ch is ' ' or '-' or '~')
                {
                    if (!inSeparator) sb.Append(@"[\s~\-]*");
                    inSeparator = true;
                    continue;
                }
                inSeparator = false;

                if (ch is '\'' or '’') { sb.Append("['’]?"); continue; }
                if (ch is 'o' or 'O') { sb.Append("ou?"); continue; }

                char baseChar = ch.ToString().Normalize(NormalizationForm.FormD)[0];
                if (baseChar != ch && char.IsLetter(baseChar))
                    sb.Append('[').Append(baseChar).Append(ch).Append(']');
                else
                    sb.Append(Regex.Escape(ch.ToString()));
            }
            return sb.ToString();
        }
    }

    internal sealed class MoveCatalog
    {
        private const int MoveListCap = 1600;
        private const int MinOwnedNameLength = 7;

        private static readonly Regex ParenRx = new(@"\s*\([^)]*\)", RegexOptions.Compiled);
        private static readonly Regex InputOnlyRx = new(@"^[0-9A-Z.\[\]{}~/+\-]+$", RegexOptions.Compiled);
        private static readonly Regex ScalableInputRx = new(@"^(?:j\.)?(?:\[[1-9]\]|[1-9])+[PK]$", RegexOptions.Compiled);

        private static readonly HashSet<string> NotOwnedCategories =
            new() { "Command Normal", "Throw", "Drive System", "Taunt" };


        private static readonly HashSet<string> HiddenCategories =
            new(StringComparer.OrdinalIgnoreCase) { "Taunt", "Drive System", "Throw", "Normal", "Normals" };

        private static readonly string[] CategoryOrder =
        {
            "Command Normal", "Special Move", "Super Art", "Hidden Art",
            "Prowler Stance", "Serenity Stream", "Monoid Art", "Target Combo"
        };

        private static readonly Dictionary<string, string> CategoryLabels = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Command Normal"] = "Command normals",
            ["Special Move"] = "Special moves",
            ["Super Art"] = "Super Arts",
            ["Hidden Art"] = "Hidden arts",
            ["Monoid Art"] = "Monoid Arts",
            ["Target Combo"] = "Target combos"
        };

        private static readonly (Regex Rx, string Category)[] CategoryAliases =
        {
            (new Regex(@"command\s*normals?|командн\w*", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Command Normal"),
            (new Regex(@"\bspecials?\b|special\s+moves?|спеціальн\w*|спец\w*", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Special Move"),
            (new Regex(@"super\s*arts?|\bsupers?\b|супер\w*", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Super Art"),
            (new Regex(@"hidden\s*arts?", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Hidden Art"),
            (new Regex(@"target\s*combos?", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Target Combo"),
        };

        public static readonly MoveCatalog Empty = new(Array.Empty<MoveRow>());

        private sealed record OwnedMove(string Name, Regex Pattern, HashSet<string> Owners);

        private readonly Dictionary<string, List<MoveRow>> _byCharacter = new();
        private readonly List<OwnedMove> _owned = new();

        public int Count { get; private set; }
        public bool IsEmpty => Count == 0;

        public MoveCatalog(IEnumerable<MoveRow> moves)
        {
            foreach (var m in moves)
            {
                string key = MoveNames.Norm(m.Character);
                if (!_byCharacter.TryGetValue(key, out var list))
                    _byCharacter[key] = list = new List<MoveRow>();
                list.Add(m);
                Count++;
            }
            BuildOwnership();
        }

        public static MoveCatalog FromTable(DataTable? table)
        {
            var list = new List<MoveRow>();
            if (table == null) return new MoveCatalog(list);

            int charCol = FindColumn(table, "Character", 0);
            int moveCol = FindColumn(table, "Move", 1);
            int classicCol = FindColumn(table, "Classic", 2);
            int catCol = FindColumn(table, "Category", 4);
            if (charCol < 0 || moveCol < 0 || classicCol < 0 || catCol < 0) return new MoveCatalog(list);

            foreach (DataRow r in table.Rows)
            {
                string character = Cell(r, charCol);
                string move = Cell(r, moveCol);
                string input = Cell(r, classicCol);
                string category = Cell(r, catCol);
                if (character.Length == 0 || move.Length == 0 || category.Length == 0) continue;

                string name = ParenRx.Replace(move, "").Trim();
                if (name.Length == 0) name = move;

                list.Add(new MoveRow(character, name, input, category));
            }
            return new MoveCatalog(list);
        }

        private static string Cell(DataRow r, int col) => (r[col]?.ToString() ?? "").Trim();

        private static int FindColumn(DataTable table, string name, int fallback)
        {
            foreach (DataColumn c in table.Columns)
            {
                if (string.Equals(c.ColumnName.Trim('\uFEFF', ' '), name, StringComparison.OrdinalIgnoreCase))
                    return c.Ordinal;
            }
            return fallback < table.Columns.Count ? fallback : -1;
        }

        public IReadOnlyList<MoveRow> MovesOf(string character) =>
            _byCharacter.TryGetValue(MoveNames.Norm(character), out var list) ? list : Array.Empty<MoveRow>();

        public static bool IsNameable(MoveRow r) =>
            r.Category != "Taunt"
            && r.Input.Length > 0 && r.Input != "--"
            && r.Name.Length >= 4
            && !InputOnlyRx.IsMatch(r.Name)
            && !(r.Category == "Command Normal" && r.Name.Any(char.IsDigit));

        public IReadOnlyList<string> NamesIn(string character, string category) =>
            MovesOf(character)
                .Where(r => string.Equals(r.Category, category, StringComparison.OrdinalIgnoreCase) && IsNameable(r))
                .Select(r => r.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();


        private List<string> ListedCategories(string character) =>
            MovesOf(character)
                .Where(IsNameable)
                .Select(r => r.Category)
                .Where(c => !HiddenCategories.Contains(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c =>
                {
                    int i = Array.FindIndex(CategoryOrder, x => x.Equals(c, StringComparison.OrdinalIgnoreCase));
                    return i < 0 ? int.MaxValue : i;
                })
                .ToList();

        public static string LabelFor(string category) =>
            CategoryLabels.TryGetValue(category, out var label)
                ? label
                : category.EndsWith('s') ? category : category + "s";


        public (string Label, IReadOnlyList<string> Names)? FindCategoryList(string character, string message)
        {
            var cats = ListedCategories(character);
            if (cats.Count == 0 || string.IsNullOrWhiteSpace(message)) return null;

            string? hit = null;
            foreach (var (rx, category) in CategoryAliases)
            {
                if (!rx.IsMatch(message)) continue;
                hit = cats.FirstOrDefault(c => c.Equals(category, StringComparison.OrdinalIgnoreCase));
                if (hit != null) break;
            }

            if (hit == null)
            {
                string msgKey = MoveNames.Norm(message);
                hit = cats.FirstOrDefault(c => msgKey.Contains(MoveNames.Norm(c)));
            }
            if (hit == null) return null;

            var names = NamesIn(character, hit);
            return names.Count == 0 ? null : (LabelFor(hit), names);
        }

        public Lexicon BuildLexicon(IEnumerable<string> charactersByPriority)
        {
            var lex = new Lexicon();
            var aliases = new List<(string Key, MoveEntry Entry)>();
            var seen = new HashSet<string>();

            foreach (var character in charactersByPriority)
            {
                if (!seen.Add(MoveNames.Norm(character))) continue;

                foreach (var row in MovesOf(character))
                {
                    if (!IsNameable(row)) continue;

                    bool scalable = row.Category == "Special Move" && ScalableInputRx.IsMatch(row.Input);
                    string? mainName = null;

                    foreach (var (name, isAlias) in MoveNames.Variants(row.Name))
                    {
                        mainName ??= name;
                        string key = MoveNames.Key(name);
                        if (key.Length < 4) continue;

                        var entry = new MoveEntry(name, row.Input, scalable);
                        if (isAlias) aliases.Add((key, entry));
                        else lex.ByName.TryAdd(key, entry);
                    }

                    if (mainName != null) lex.NameByInput.TryAdd(row.Input, mainName);
                }
            }

            foreach (var (key, entry) in aliases) lex.ByName.TryAdd(key, entry);
            return lex;
        }

        public string? FindMoveNotOwnedBy(string text, string a, string b)
        {
            if (_owned.Count == 0) return null;

            string ka = MoveNames.Norm(a), kb = MoveNames.Norm(b);
            foreach (var move in _owned)
            {
                if (move.Owners.Contains(ka) || move.Owners.Contains(kb)) continue;
                if (move.Pattern.IsMatch(text)) return move.Name;
            }
            return null;
        }

        public string BuildMoveLists(string player, string opponent)
        {
            var sb = new StringBuilder();
            AppendMoveList(sb, player);
            if (!string.Equals(MoveNames.Norm(player), MoveNames.Norm(opponent), StringComparison.Ordinal))
                AppendMoveList(sb, opponent);
            return sb.ToString();
        }

        private void AppendMoveList(StringBuilder sb, string character)
        {
            var pools = ListedCategories(character)
                .Select(c => (Category: c, Names: NamesIn(character, c)))
                .Where(p => p.Names.Count > 0)
                .ToList();
            if (pools.Count == 0) return;

            var kept = pools.ToDictionary(p => p.Category, _ => new List<string>(), StringComparer.OrdinalIgnoreCase);

            int used = 0;
            for (int round = 0; ; round++)
            {
                bool anyLeft = false;
                foreach (var (category, names) in pools)
                {
                    if (round >= names.Count) continue;
                    anyLeft = true;

                    string name = names[round];
                    if (used + name.Length + 2 > MoveListCap) continue; 
                    kept[category].Add(name);
                    used += name.Length + 2;
                }
                if (!anyLeft) break;
            }

            sb.AppendLine($"MOVES OF {character}:");
            foreach (var (category, _) in pools)
            {
                var list = kept[category];
                if (list.Count > 0) sb.AppendLine($"{LabelFor(category)}: {string.Join(", ", list)}");
            }
        }

        private void BuildOwnership()
        {
            var owners = new Dictionary<string, (string Name, HashSet<string> Owners)>();

            foreach (var (characterKey, rows) in _byCharacter)
            {
                foreach (var row in rows)
                {
                    if (NotOwnedCategories.Contains(row.Category)) continue;

                    foreach (var (name, isAlias) in MoveNames.Variants(row.Name))
                    {
                        if (isAlias || name.Length < MinOwnedNameLength || InputOnlyRx.IsMatch(name)) continue;

                        string key = MoveNames.Key(name);
                        if (!owners.TryGetValue(key, out var entry))
                            owners[key] = entry = (name, new HashSet<string>());
                        entry.Owners.Add(characterKey);
                    }
                }
            }

            foreach (var entry in owners.Values)
            {
                var rx = new Regex(MoveNames.Before + MoveNames.Pattern(entry.Name) + MoveNames.After,
                                   RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                _owned.Add(new OwnedMove(entry.Name, rx, entry.Owners));
            }
        }
    }
}