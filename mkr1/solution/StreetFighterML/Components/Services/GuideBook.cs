using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace StreetFighterML.Components.Services
{
    internal sealed record GuideRow(string Character, string Section, string Subsection, string Type, string Content);

    internal sealed class GuideBook
    {
        private const int FactsBudget = 2200;
        private const int LineCap = 330;

        private static readonly string[] NavLabels =
            { "overview", "combos", "strategy", "matchups", "frame data", "resources" };

        private static readonly HashSet<string> SectionHeadings =
            new(StringComparer.OrdinalIgnoreCase) { "Neutral", "Offense", "Defense", "Quick Notes" };

        private static readonly Regex TitleRx = new(@"^.+ vs\.? .+\(\d", RegexOptions.Compiled);
        private static readonly Regex WinRateRx = new(@"\((\d+(?:\.\d+)?)\%\)", RegexOptions.Compiled);

        private readonly List<GuideRow> _matchups;
        private readonly List<GuideRow> _strategy;

        private GuideBook(List<GuideRow> matchups, List<GuideRow> strategy)
        {
            _matchups = matchups;
            _strategy = strategy;
        }

        public static GuideBook FromDataSet(DataSet dataSet) =>
            new(ReadSheet(dataSet.Tables["Guides_Matchups"]), ReadSheet(dataSet.Tables["Guides_Strategy"]));

        private static List<GuideRow> ReadSheet(DataTable? table)
        {
            var rows = new List<GuideRow>();
            if (table == null) return rows;

            for (int i = 1; i < table.Rows.Count; i++) 
            {
                var r = table.Rows[i];
                string Cell(int c) => c < table.Columns.Count ? (r[c]?.ToString() ?? "").Trim() : "";

                var character = Cell(0);
                if (character.Length == 0) continue;
                rows.Add(new GuideRow(character, Cell(1), Cell(2), Cell(3), Cell(4)));
            }
            return rows;
        }


        private static bool Same(string a, string b) => MoveNames.Norm(a) == MoveNames.Norm(b);

        public string BuildNotes(string player, string opponent)
        {
            var direct = _matchups.Where(r => Same(r.Character, player) && Same(r.Section, opponent)).ToList();
            var mirror = _matchups.Where(r => Same(r.Character, opponent) && Same(r.Section, player)).ToList();

            var parts = new List<string>();

            var winRateMatch = direct.Select(r => WinRateRx.Match(r.Content)).FirstOrDefault(x => x.Success);
            if (winRateMatch != null &&
                double.TryParse(winRateMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var winRate))
            {
                string verdict = winRate < 47 ? "unfavorable" : winRate > 53 ? "favorable" : "roughly even";
                parts.Add($"Matchup difficulty for {player} vs {opponent}: {verdict} " +
                          $"({winRate.ToString(CultureInfo.InvariantCulture)}% estimated win rate).");
            }

            var directLines = ToLines(direct, useSection: false);
            parts.AddRange(directLines);

            if (directLines.Count < 3)
            {
                parts.Add($"NOTE: the guide has few specific notes for {player} vs {opponent}. " +
                          "Rely on the general game plan below and do not invent specifics.");

                parts.AddRange(ToLines(mirror, useSection: false).Take(3)
                    .Select(x => $"(From {opponent}'s side) {x}"));

                var own = _strategy.Where(r => Same(r.Character, player) &&
                                               (Same(r.Section, "Neutral") || Same(r.Section, "Defense")) &&
                                               r.Type == "Text");
                parts.AddRange(ToLines(own, useSection: true).Take(5));

                var theirs = _strategy.Where(r => Same(r.Character, opponent) && Same(r.Section, "Neutral") && r.Type == "Text");
                parts.AddRange(ToLines(theirs, useSection: true).Take(2)
                    .Select(x => $"(How {opponent} plays) {x}"));
            }

            var sb = new StringBuilder();
            foreach (var part in parts)
            {
                if (sb.Length + part.Length > FactsBudget) continue;
                sb.AppendLine(part);
            }
            return sb.ToString();
        }

        private static bool IsUseful(GuideRow r)
        {
            if (r.Type is "Table header" or "Table caption") return false;

            var c = r.Content;
            if (c.Length < 8 || c == "?") return false;
            if (NavLabels.Contains(c, StringComparer.OrdinalIgnoreCase)) return false;
            if (c.StartsWith('#')) return false;
            if (r.Subsection.Contains("Safe Jumps", StringComparison.OrdinalIgnoreCase)) return false;
            if (r.Type == "Table row" && (c.EndsWith("| ?") || c.StartsWith('|'))) return false;
            if (TitleRx.IsMatch(c)) return false;
            return true;
        }

        private static string Shorten(string text, int cap)
        {
            if (text.Length <= cap) return text;
            var cut = text[..cap];
            int idx = cut.LastIndexOfAny(new[] { '.', '!', '?' });
            return idx > cap / 2 ? cut[..(idx + 1)] : cut.TrimEnd() + "…";
        }

        private static List<string> ToLines(IEnumerable<GuideRow> rows, bool useSection)
        {
            var output = new List<string>();
            string heading = "";
            int leadIndex = -1;

            foreach (var r in rows)
            {
                if (r.Type == "Text" && SectionHeadings.Contains(r.Content))
                {
                    heading = r.Content;
                    leadIndex = -1;
                    continue;
                }

                if (r.Type == "List" && leadIndex >= 0 && r.Content != "?")
                {
                    output[leadIndex] = Shorten(output[leadIndex] + " " + r.Content, LineCap * 3);
                    continue;
                }
                leadIndex = -1;

                if (!IsUseful(r)) continue;

                var tag = string.Join(" / ", new[] { heading, useSection ? r.Section : "", r.Subsection }.Where(x => x.Length > 0));
                var text = Shorten(r.Content, LineCap);
                output.Add(tag.Length > 0 ? $"[{tag}] {text}" : text);

                if (r.Type == "Text" && r.Content.EndsWith(':')) leadIndex = output.Count - 1;
            }

            output.RemoveAll(l => l.EndsWith(':'));
            return output;
        }
    }
}