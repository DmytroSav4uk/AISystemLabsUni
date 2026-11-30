using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ExcelDataReader;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;
using StreetFighterML.Models;

namespace StreetFighterML.Components.Services
{
 
    public sealed class CharacterGuideService
    {
        private const string GuidesFile = "CharacterGuides.xlsx";
        private const string MovesFile = "sf6_moves.xlsx";
        private const string OverviewSheet = "Guides_Overview";
        private const int MoveImageCol = 8;     
        private const int HitboxImageCol = 9;
        private const int MaxCachedGuides = 4; 

        private static readonly string[] TextPages = { "Combos", "Strategy", "Matchups", "Resources" };
        private static readonly string[] NavLabels = { "overview", "combos", "strategy", "matchups", "frame data", "resources" };

        private static readonly Regex LinkRx = new(@"^(?<label>.*?):?\s*(?<url>https?://\S+)\s*$", RegexOptions.Compiled);
        private static readonly Regex ParenRx = new(@"\s*\([^)]*\)", RegexOptions.Compiled);
        private static readonly Regex InputTagRx = new(@"(?:Classic|Modern):", RegexOptions.Compiled);

        private sealed record RawRow(int ExcelRow, string Character, string Section, string Subsection, string Type, string Text, string Links);
        private sealed record MoveListRow(string Character, string Name, string Classic, string Modern, string Category);

        private readonly ILogger<CharacterGuideService> _logger;
        private readonly SemaphoreSlim _loadLock = new(1, 1);
        private bool _loaded;

        private List<RawRow> _overview = new();
        private readonly Dictionary<string, List<RawRow>> _textRows = new();
        private List<string> _characters = new();
        private XlsxImageIndex? _images;
        private List<MoveListRow> _moveList = new();
        private MoveCatalog _catalog = MoveCatalog.Empty;

        private readonly Dictionary<string, CharacterGuide> _cache = new();
        private readonly Queue<string> _cacheOrder = new();
        private readonly object _cacheLock = new();

        public CharacterGuideService(ILogger<CharacterGuideService> logger)
        {
            _logger = logger;
        }

 

        public async Task<IReadOnlyList<string>> GetCharactersAsync()
        {
            await EnsureLoadedAsync();
            return _characters;
        }

        public async Task<CharacterGuide> GetGuideAsync(string character)
        {
            await EnsureLoadedAsync();

            string key = MoveNames.Norm(character);
            lock (_cacheLock)
            {
                if (_cache.TryGetValue(key, out var cached)) return cached;
            }

            var guide = await Task.Run(() => BuildGuide(character));

            lock (_cacheLock)
            {
                if (!_cache.ContainsKey(key))
                {
                    _cache[key] = guide;
                    _cacheOrder.Enqueue(key);
                    while (_cacheOrder.Count > MaxCachedGuides)
                        _cache.Remove(_cacheOrder.Dequeue());
                }
            }
            return guide;
        }

 
        internal async Task<MoveCatalog> GetCatalogAsync()
        {
            await EnsureLoadedAsync();
            return _catalog;
        }

        private async Task EnsureLoadedAsync()
        {
            if (_loaded) return;

            await _loadLock.WaitAsync();
            try
            {
                if (_loaded) return;

                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

                string path = await CopyToCacheAsync(GuidesFile);
                await Task.Run(() => LoadGuides(path));
                await LoadMovesAsync();

                _loaded = true;
            }
            finally
            {
                _loadLock.Release();
            }
        }

        private static async Task<string> CopyToCacheAsync(string fileName)
        {
            string target = Path.Combine(FileSystem.CacheDirectory, fileName);
            using var source = await FileSystem.OpenAppPackageFileAsync(fileName);
            using var destination = File.Create(target);
            await source.CopyToAsync(destination);
            return target;
        }

        private void LoadGuides(string path)
        {
            DataSet dataSet;
            using (var fs = File.OpenRead(path))
            using (var reader = ExcelReaderFactory.CreateReader(fs))
            {
                dataSet = reader.AsDataSet();
            }

            _overview = ReadRows(dataSet.Tables[OverviewSheet]);
            foreach (var page in TextPages)
                _textRows[page] = ReadRows(dataSet.Tables["Guides_" + page]);

            _characters = _overview.Concat(_textRows["Strategy"])
                .Select(r => r.Character)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            try
            {
                _images = XlsxImageIndex.TryBuild(path, OverviewSheet);
                _logger.LogInformation("[Guides] Images found in {Sheet}: {Count}", OverviewSheet, _images?.Count ?? 0);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Guides] Could not read images from {File}.", GuidesFile);
                _images = null;
            }
        }

        private async Task LoadMovesAsync()
        {
            try
            {
                using var stream = await FileSystem.OpenAppPackageFileAsync(MovesFile);
                using var reader = ExcelReaderFactory.CreateReader(stream);
                var dataSet = reader.AsDataSet(new ExcelDataSetConfiguration
                {
                    ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = true }
                });

                var table = dataSet.Tables.Count > 0 ? dataSet.Tables[0] : null;
                _catalog = MoveCatalog.FromTable(table);
                _moveList = ReadMoveList(table);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Guides] Could not load {File}; fallback move list and move markup disabled.", MovesFile);
            }
        }

        private static List<RawRow> ReadRows(DataTable? table)
        {
            var list = new List<RawRow>();
            if (table == null) return list;

            for (int i = 1; i < table.Rows.Count; i++)
            {
                var r = table.Rows[i];
                string Cell(int c) => c < table.Columns.Count ? (r[c]?.ToString() ?? "").Trim() : "";

                string character = Cell(0);
                if (character.Length == 0) continue;

                list.Add(new RawRow(i + 1, character, Cell(1), Cell(2), Cell(3), Cell(4), Cell(5)));
            }
            return list;
        }

        private static List<MoveListRow> ReadMoveList(DataTable? table)
        {
            var list = new List<MoveListRow>();
            if (table == null) return list;

            int charCol = Col(table, "Character", 0);
            int moveCol = Col(table, "Move", 1);
            int classicCol = Col(table, "Classic", 2);
            int modernCol = Col(table, "Modern", 3);
            int catCol = Col(table, "Category", 4);
            if (charCol < 0 || moveCol < 0 || classicCol < 0 || catCol < 0) return list;

            foreach (DataRow r in table.Rows)
            {
                string Cell(int c) => c >= 0 ? (r[c]?.ToString() ?? "").Trim() : "";

                string character = Cell(charCol), move = Cell(moveCol), category = Cell(catCol);
                if (character.Length == 0 || move.Length == 0) continue;

                string name = ParenRx.Replace(move, "").Trim();
                if (name.Length == 0) name = move;

                string classic = Cell(classicCol);
                string modern = Cell(modernCol);
                list.Add(new MoveListRow(character, name,
                    classic == "--" ? "" : classic,
                    modern == "--" ? "" : modern,
                    category.Length == 0 ? "Moves" : category));
            }
            return list;
        }

        private static int Col(DataTable table, string name, int fallback)
        {
            foreach (DataColumn c in table.Columns)
            {
                if (string.Equals(c.ColumnName.Trim('\uFEFF', ' '), name, StringComparison.OrdinalIgnoreCase))
                    return c.Ordinal;
            }
            return fallback < table.Columns.Count ? fallback : -1;
        }
        private CharacterGuide BuildGuide(string character)
        {
            string key = MoveNames.Norm(character);
            var guide = new CharacterGuide
            {
                Name = _characters.FirstOrDefault(c => MoveNames.Norm(c) == key) ?? character
            };

            foreach (var page in TextPages)
            {
                var rows = _textRows.TryGetValue(page, out var all)
                    ? all.Where(r => MoveNames.Norm(r.Character) == key)
                    : Enumerable.Empty<RawRow>();
                guide.Pages[page] = BuildSections(rows);
            }

            var overviewRows = _overview.Where(r => MoveNames.Norm(r.Character) == key).ToList();
            var cards = BuildMoveCardsFromOverview(overviewRows);

            if (cards.Count > 0)
            {
                guide.Moves = cards;
                guide.MovesFromOverview = true;
            }
            else
            {
                guide.Moves = BuildMoveCardsFromList(key);
            }

            return guide;
        }

        private static bool IsUseful(RawRow r)
        {
            string c = r.Text;
            if (c.Length < 2 || c == "?") return false;
            if (NavLabels.Contains(c, StringComparer.OrdinalIgnoreCase)) return false;
            if (c.StartsWith('#')) return false;
            if (r.Type == "Table row" && (c.EndsWith("| ?") || c.StartsWith('|'))) return false;
            return true;
        }

        private static List<GuideSection> BuildSections(IEnumerable<RawRow> rows)
        {
            var sections = new List<GuideSection>();
            GuideSection? section = null;
            GuideGroup? group = null;

            foreach (var r in rows)
            {
                if (!IsUseful(r)) continue;

                string sectionTitle = r.Section.Length > 0 ? r.Section : "General";
                if (section == null || section.Title != sectionTitle)
                {
                    section = new GuideSection { Title = sectionTitle };
                    sections.Add(section);
                    group = null;
                }

                if (group == null || group.Title != r.Subsection)
                {
                    group = new GuideGroup { Title = r.Subsection };
                    section.Groups.Add(group);
                }

                group.Blocks.Add(new GuideBlock { Type = r.Type, Text = r.Text, Links = ParseLinks(r.Links) });
            }

            return sections;
        }

        private static List<GuideLink> ParseLinks(string raw)
        {
            var links = new List<GuideLink>();
            if (string.IsNullOrWhiteSpace(raw)) return links;

            foreach (var line in raw.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var m = LinkRx.Match(line);
                if (!m.Success) continue;

                string url = m.Groups["url"].Value;
                string label = m.Groups["label"].Value.Trim();
                links.Add(new GuideLink(label.Length > 0 ? label : url, url));
            }
            return links;
        }

        private List<MoveCard> BuildMoveCardsFromOverview(List<RawRow> rows)
        {
            var cards = new List<(MoveCard Card, int Row)>();
            MoveCard? cur = null;
            FrameTable? table = null;

            foreach (var r in rows)
            {
                if (r.Type == "Move")
                {
                    cur = ParseMove(r);
                    table = null;
                    cards.Add((cur, r.ExcelRow));
                    continue;
                }

                if (cur == null) continue;

                if (r.Section != cur.Section || r.Subsection != cur.Subsection)
                {
                    cur = null;
                    table = null;
                    continue;
                }

                switch (r.Type)
                {
                    case "Table header":
                        table = new FrameTable { Headers = SplitCells(r.Text) };
                        cur.Tables.Add(table);
                        break;

                    case "Table row":
                        if (table == null)
                        {
                            table = new FrameTable();
                            cur.Tables.Add(table);
                        }
                        table.Rows.Add(SplitCells(r.Text));
                        break;

                    case "List":
                        cur.Notes.Add(r.Text);
                        break;

                    case "Text":
                        if (cur.Tables.Count > 0)
                            cur.Description = (cur.Description + " " + r.Text).Trim();
                        break;
                }
            }

            AttachImages(cards);
            return cards.Select(c => c.Card).ToList();
        }

        private static MoveCard ParseMove(RawRow r)
        {
            string text = r.Text;
            var tag = InputTagRx.Match(text);

            string name = (tag.Success ? text[..tag.Index] : text).Trim().TrimEnd('—', '-').Trim();
            string tail = tag.Success ? text[tag.Index..] : "";

            string classic = ExtractInput(tail, "Classic", "Modern");
            string modern = ExtractInput(tail, "Modern", "Classic");

            return new MoveCard
            {
                Section = r.Section.Length > 0 ? r.Section : "Moves",
                Subsection = r.Subsection,
                Name = name.Length > 0 ? name : (classic.Length > 0 ? classic : "Move"),
                ClassicInput = classic,
                ModernInput = modern
            };
        }

        private static string ExtractInput(string tail, string tag, string other)
        {
            var m = Regex.Match(tail, $@"{tag}:\s*(.*?)\s*(?:\|\s*{other}:|$)");
            return m.Success ? m.Groups[1].Value.Trim().Trim('|').Trim() : "";
        }

        private static List<string> SplitCells(string text) =>
            text.Split('|').Select(s => s.Trim()).ToList();

        private void AttachImages(List<(MoveCard Card, int Row)> cards)
        {
            if (_images == null || cards.Count == 0) return;

            try
            {
                var wanted = cards.SelectMany(c => new[] { (c.Row, MoveImageCol), (c.Row, HitboxImageCol) });
                var loaded = _images.Load(wanted);

                foreach (var (card, row) in cards)
                {
                    if (loaded.TryGetValue((row, MoveImageCol), out var img)) card.ImageUri = XlsxImageIndex.ToDataUri(img);
                    if (loaded.TryGetValue((row, HitboxImageCol), out var hit)) card.HitboxUri = XlsxImageIndex.ToDataUri(hit);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Guides] Could not load move images.");
            }
        }

        private List<MoveCard> BuildMoveCardsFromList(string characterKey)
        {
            return _moveList
                .Where(m => MoveNames.Norm(m.Character) == characterKey)
                .Select(m => new MoveCard
                {
                    Section = m.Category,
                    Name = m.Name,
                    ClassicInput = m.Classic,
                    ModernInput = m.Modern
                })
                .ToList();
        }
    }
}