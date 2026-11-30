using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace StreetFighterML.Components.Services
{

    internal sealed class MoveMarkup
    {
        private const string Fence = "````";

        private static readonly Regex MarkupSpanRx = new(@"\s*````.*?````", RegexOptions.Compiled);

        public static string StripMarkup(string text) => MarkupSpanRx.Replace(text ?? "", "");

        public bool ContainsMove(string text) =>
            !string.IsNullOrEmpty(text) && _master.IsMatch(text);

        private const string SpecialCore = @"(?:j\.)?(?:\[[1-9]\][1-9]|[1-9]{2,6})[LMH]?[PK]{1,2}";
        private const string NormalCore = @"(?:nj\.|j\.|cr\.|st\.)?(?:[1-9](?:/[1-9])?)?[LMH][PK]";
 
        private const string PhraseCore =
            @"(?:(?<pdir>neutral\s+jumping|jumping|forward|crouching|standing|back(?:ward)?|down[\s-]*forward)\s+)?" +
            @"(?<pstr>light|medium|heavy)\s+(?<pbtn>punch|kick)";

        private static readonly Regex NormalParseRx =
            new(@"^(?<pre>nj\.|j\.|cr\.|st\.)?(?<dir>[1-9](?:/[1-9])?)?(?<str>[LMH])(?<btn>[PK])$", RegexOptions.Compiled);

       
        private static readonly Regex NotationRx = new(
            MoveNames.Before + "(?:(?<special>" + SpecialCore + ")|(?<normal>" + NormalCore + "))" + MoveNames.After,
            RegexOptions.Compiled);

        private const string AnyNotation = "(?:" + SpecialCore + "|" + NormalCore + ")";

       
        private static readonly Regex ParenNotationRx = new(
            @"\s*\(\s*" + AnyNotation + @"(?:\s*(?:,|/|or|~)\s*" + AnyNotation + @")*\s*\)",
            RegexOptions.Compiled);

     
        private static readonly Regex DotPrefixRx = new(
            MoveNames.Before + @"(?:(?<air>nj|j)|(?<ground>cr|st))\.\s*(?:(?:crouching|standing|forward|back)\s+)?" +
            @"(?=(?:light|medium|heavy)\s+(?:punch|kick))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CodeSpanRx = new(@"`+([^`]*)`+", RegexOptions.Compiled);
        private static readonly Regex LooksLikeInputRx =
            new(@"[0-9\[\]~]|^(?:nj\.|j\.|cr\.|st\.)?[LMH][PK]+$", RegexOptions.Compiled);

       
        private static readonly Regex ChainRx = new(
            @"\s*~\s*(?=(?:(?:neutral jumping|jumping|forward|crouching|back|down-forward)\s+)?(?:light|medium|heavy|special move)\b)" +
            @"|(?<=\b(?:punch|kick|special move))\s*~\s*",
            RegexOptions.Compiled);

        private static readonly (Regex Rx, string Text)[] Abbreviations =
        {
            (new Regex(@"\bDI\b", RegexOptions.Compiled), "Drive Impact"),
            (new Regex(@"\bDR\b", RegexOptions.Compiled), "Drive Rush"),
            (new Regex(@"\bOD\b", RegexOptions.Compiled), "Overdrive"),
            (new Regex(@"\bPC\b", RegexOptions.Compiled), "Punish Counter"),
            (new Regex(@"\bRPS\b", RegexOptions.Compiled), "guessing game"),
            (new Regex(@"\b[Mm]eaty\b", RegexOptions.Compiled), "well-timed wake-up"),
            (new Regex(@"\b[Oo]ki\b", RegexOptions.Compiled), "wake-up pressure"),
        };

        private readonly Dictionary<string, MoveEntry> _byName;
        private readonly Dictionary<string, string> _nameByInput;
        private readonly Regex _master;

        public MoveMarkup(MoveCatalog catalog, string player, string opponent)
        {
            var lexicon = catalog.BuildLexicon(new[] { player, opponent });
            _byName = lexicon.ByName;
            _nameByInput = lexicon.NameByInput;
            _master = BuildMasterRegex(lexicon);
        }

     
        public static string StripInputCodes(string text)
        {
            text = CodeSpanRx.Replace(text, m =>
                LooksLikeInputRx.IsMatch(m.Groups[1].Value) ? "" : m.Groups[1].Value); 
            text = text.Replace("`", "");
            return ParenNotationRx.Replace(text, "");
        }

        public string Annotate(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            text = ParenNotationRx.Replace(text, "");
            text = DotPrefixRx.Replace(text, m =>
                m.Groups["air"].Success
                    ? (m.Groups["air"].Value.Equals("nj", StringComparison.OrdinalIgnoreCase) ? "neutral jumping " : "jumping ")
                    : (m.Groups["ground"].Value.Equals("cr", StringComparison.OrdinalIgnoreCase) ? "crouching " : "standing "));

            return _master.Replace(text, Evaluate);
        }

        public string ToPlainLanguage(string text)
        {
            text = ParenNotationRx.Replace(text, "");
            text = NotationRx.Replace(text, m =>
                m.Groups["special"].Success
                    ? ResolveSpecialName(m.Value) ?? "special move"
                    : DescribeNormal(m.Value).Phrase);

            foreach (var (rx, replacement) in Abbreviations) text = rx.Replace(text, replacement);
            return ChainRx.Replace(text, " then ");
        }

        private static Regex BuildMasterRegex(Lexicon lexicon)
        {
            var sb = new StringBuilder();
            sb.Append(MoveNames.Before).Append("(?:");

            sb.Append("(?-i:(?<special>").Append(SpecialCore).Append(")|(?<normal>").Append(NormalCore).Append("))");
            sb.Append("|(?<phrase>").Append(PhraseCore).Append(')');

          
            var names = lexicon.ByName.Values
                .Select(e => e.Name)
                .OrderByDescending(n => n.Length)
                .Select(MoveNames.Pattern)
                .ToList();

            if (names.Count > 0)
            {
               
                sb.Append("|(?<mtext>(?:(?<mstr>light|medium|heavy|overdrive|od)\\s+)?(?<mname>")
                  .Append(string.Join("|", names))
                  .Append("))(?:\\s+(?-i:").Append(SpecialCore).Append("))?");
            }

            sb.Append(')').Append(MoveNames.After);
            return new Regex(sb.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private string Evaluate(Match m)
        {
            if (m.Groups["special"].Success) return AnnotateSpecial(m.Groups["special"].Value);
            if (m.Groups["normal"].Success)
            {
                var (phrase, input) = DescribeNormal(m.Groups["normal"].Value);
                return Tag(phrase, input);
            }
            if (m.Groups["phrase"].Success) return Tag(m.Groups["phrase"].Value, InputFromPhrase(m));
            if (m.Groups["mname"].Success) return AnnotateMove(m);
            return m.Value;
        }

        private string AnnotateMove(Match m)
        {
            string text = m.Groups["mtext"].Value;
            if (!_byName.TryGetValue(MoveNames.Key(m.Groups["mname"].Value), out var entry))
                return m.Value;

            string input = entry.Input;
            if (entry.Scalable && m.Groups["mstr"].Success)
                input = ApplyStrength(input, m.Groups["mstr"].Value);

            return Tag(text, input);
        }

        private string AnnotateSpecial(string token)
        {
            string? name = ResolveSpecialName(token);
            return name == null ? "special move" : Tag(name, token);
        }

        private string? ResolveSpecialName(string token)
        {
            string generic = Regex.Replace(token, @"(?<=[1-9\]])[LMH](?=[PK])", ""); 
            generic = Regex.Replace(generic, @"([PK])\1", "$1");                    
            return _nameByInput.TryGetValue(generic, out var name) ? name : null;
        }


        private static string Tag(string text, string input) => $"{text} {Fence}{input}{Fence}";

       
        private static string ApplyStrength(string input, string word)
        {
            char last = input[^1];
            string head = input[..^1];
            return word.ToLowerInvariant() switch
            {
                "light" => head + "L" + last,
                "medium" => head + "M" + last,
                "heavy" => head + "H" + last,
                _ => head + last + last
            };
        }

        private static (string Phrase, string Input) DescribeNormal(string token)
        {
            var m = NormalParseRx.Match(token);
            string pre = m.Groups["pre"].Value, dir = m.Groups["dir"].Value;
            string strength = m.Groups["str"].Value, button = m.Groups["btn"].Value;

            string words = pre switch
            {
                "nj." => "neutral jumping ",
                "j." => "jumping ",
                "cr." => "crouching ",
                "st." => "",
                _ => dir switch
                {
                    "2" => "crouching ",
                    "3" => "down-forward ",
                    "4" => "back ",
                    "6" or "4/6" or "6/4" => "forward ",
                    "8" => "jumping ",
                    _ => ""
                }
            };

            string phrase = words + StrengthWord(strength) + " " + (button == "P" ? "punch" : "kick");
            string input = pre switch
            {
                "nj." or "j." => pre + dir + strength + button,
                "cr." => "2" + strength + button,
                "st." => "5" + strength + button,
                _ => (dir.Length > 0 ? dir : "5") + strength + button
            };
            return (phrase, input);
        }

        private static string StrengthWord(string s) => s switch { "L" => "light", "M" => "medium", _ => "heavy" };

        private static string InputFromPhrase(Match m)
        {
            string dir = m.Groups["pdir"].Success
                ? Regex.Replace(m.Groups["pdir"].Value.ToLowerInvariant(), @"[\s-]+", " ")
                : "";
            string s = char.ToUpperInvariant(m.Groups["pstr"].Value[0]).ToString();
            string b = char.ToUpperInvariant(m.Groups["pbtn"].Value[0]).ToString(); 

            string prefix = dir switch
            {
                "jumping" => "j.",
                "neutral jumping" => "nj.",
                "forward" => "6",
                "crouching" => "2",
                "back" or "backward" => "4",
                "down forward" => "3",
                _ => "5" 
            };
            return prefix + s + b;
        }
    }
}