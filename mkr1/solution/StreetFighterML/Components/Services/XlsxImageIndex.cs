using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace StreetFighterML.Components.Services
{
    internal sealed class XlsxImageIndex
    {
        private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace Pkg = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace Xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
        private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";

        private readonly string _path;
        private readonly Dictionary<(int Row, int Col), string> _entries;

        public int Count => _entries.Count;

        private XlsxImageIndex(string path, Dictionary<(int Row, int Col), string> entries)
        {
            _path = path;
            _entries = entries;
        }

        public static XlsxImageIndex? TryBuild(string xlsxPath, string sheetName)
        {
            using var zip = ZipFile.OpenRead(xlsxPath);

            var workbook = LoadXml(zip, "xl/workbook.xml");
            var workbookRels = LoadXml(zip, "xl/_rels/workbook.xml.rels");
            if (workbook == null || workbookRels == null) return null;

            string? rid = workbook.Descendants(Main + "sheet")
                .FirstOrDefault(s => string.Equals((string?)s.Attribute("name"), sheetName, StringComparison.OrdinalIgnoreCase))
                ?.Attribute(Rel + "id")?.Value;
            if (rid == null) return null;

            string? sheetTarget = FindTarget(workbookRels, r => (string?)r.Attribute("Id") == rid);
            if (sheetTarget == null) return null;

            string sheetPath = Resolve("xl", sheetTarget);
            (string sheetDir, string sheetFile) = Split(sheetPath);

            var sheetRels = LoadXml(zip, $"{sheetDir}/_rels/{sheetFile}.rels");
            string? drawingTarget = sheetRels == null
                ? null
                : FindTarget(sheetRels, r => ((string?)r.Attribute("Type") ?? "").EndsWith("/drawing", StringComparison.OrdinalIgnoreCase));
            if (drawingTarget == null) return null;

            string drawingPath = Resolve(sheetDir, drawingTarget);
            (string drawingDir, string drawingFile) = Split(drawingPath);

            var drawing = LoadXml(zip, drawingPath);
            var drawingRels = LoadXml(zip, $"{drawingDir}/_rels/{drawingFile}.rels");
            if (drawing?.Root == null || drawingRels == null) return null;

            var media = drawingRels.Descendants(Pkg + "Relationship")
                .Where(r => r.Attribute("Id") != null && r.Attribute("Target") != null)
                .ToDictionary(r => (string)r.Attribute("Id")!, r => Resolve(drawingDir, (string)r.Attribute("Target")!));

            var entries = new Dictionary<(int Row, int Col), string>();
            foreach (var anchor in drawing.Root.Elements())
            {
                var from = anchor.Element(Xdr + "from");
                var blip = anchor.Descendants(A + "blip").FirstOrDefault();
                string? embed = blip?.Attribute(Rel + "embed")?.Value;
                if (from == null || embed == null || !media.TryGetValue(embed, out var entryPath)) continue;

                if (!int.TryParse((string?)from.Element(Xdr + "col"), out int col)) continue;
                if (!int.TryParse((string?)from.Element(Xdr + "row"), out int row)) continue;

                entries[(row + 1, col + 1)] = entryPath;
            }

            return entries.Count == 0 ? null : new XlsxImageIndex(xlsxPath, entries);
        }

        public Dictionary<(int Row, int Col), byte[]> Load(IEnumerable<(int Row, int Col)> cells)
        {
            var result = new Dictionary<(int Row, int Col), byte[]>();
            using var zip = ZipFile.OpenRead(_path);

            foreach (var cell in cells.Distinct())
            {
                if (!_entries.TryGetValue(cell, out var entryPath)) continue;

                var entry = zip.GetEntry(entryPath);
                if (entry == null) continue;

                using var stream = entry.Open();
                using var ms = new MemoryStream((int)Math.Min(entry.Length, int.MaxValue));
                stream.CopyTo(ms);
                result[cell] = ms.ToArray();
            }

            return result;
        }

        public static string ToDataUri(byte[] data)
        {
            string mime = "image/png";
            if (data.Length > 12)
            {
                if (data[0] == 0xFF && data[1] == 0xD8) mime = "image/jpeg";
                else if (data[0] == 'G' && data[1] == 'I' && data[2] == 'F') mime = "image/gif";
                else if (data[0] == 'R' && data[1] == 'I' && data[8] == 'W' && data[9] == 'E') mime = "image/webp";
            }
            return $"data:{mime};base64,{Convert.ToBase64String(data)}";
        }


        private static XDocument? LoadXml(ZipArchive zip, string path)
        {
            var entry = zip.GetEntry(path);
            if (entry == null) return null;
            using var stream = entry.Open();
            return XDocument.Load(stream);
        }

        private static string? FindTarget(XDocument rels, Func<XElement, bool> predicate) =>
            rels.Descendants(Pkg + "Relationship").FirstOrDefault(predicate)?.Attribute("Target")?.Value;

        private static (string Dir, string File) Split(string path)
        {
            int idx = path.LastIndexOf('/');
            return idx < 0 ? ("", path) : (path[..idx], path[(idx + 1)..]);
        }

        private static string Resolve(string baseDir, string target)
        {
            if (target.StartsWith('/')) return target.TrimStart('/');

            var parts = new List<string>(baseDir.Split('/', StringSplitOptions.RemoveEmptyEntries));
            foreach (var seg in target.Split('/'))
            {
                if (seg == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
                else if (seg != "." && seg.Length > 0) parts.Add(seg);
            }
            return string.Join('/', parts);
        }
    }
}