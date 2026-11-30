using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace StreetFighterML.Components.Services
{
    internal static class ReplyCleaner
    {

        private const string Emoji = @"[\p{So}\p{Cs}\p{Sk}\u200D\uFE0F]";

        private static readonly Regex HushRx = new(@"\bHush now[.!~]*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

     
        private static readonly Regex HeadingRx = new(
            @"^[ \t]*#{1,6}[ \t]+(?<t>.*)$", RegexOptions.Multiline | RegexOptions.Compiled);


        private static readonly Regex ListLineRx = new(
            @"^[ \t]*(?:[-•*]|\d+[.)])[ \t]+(?<t>.+)$", RegexOptions.Multiline | RegexOptions.Compiled);

        private static readonly Regex BoldLabelRx = new(
            @"(?:\*\*|__)[^*_\r\n]{1,60}:(?:\*\*|__)[ \t]*", RegexOptions.Compiled);

        private static readonly Regex BoldRx = new(@"(\*\*|__)(.+?)\1", RegexOptions.Singleline | RegexOptions.Compiled);


        private static readonly Regex FillerRx = new(
            @"^\s*(?:(?:Certainly|Sure|Of course|Absolutely|Great question|Alright|Okay)[!,.]\s*)" +
            @"(?:(?:Let[’']s|Let me|I[’']ll|I will)\s[^.!?]*[.!?]\s*)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WhitespaceRx = new(@"\s+", RegexOptions.Compiled);
        private static readonly Regex SpaceBeforePunctuationRx = new(@"\s+([,.;:!?])", RegexOptions.Compiled);
        private static readonly Regex EmojiGlueRx = new(@"([.!?])\s+(?=" + Emoji + ")", RegexOptions.Compiled);

        private static readonly Regex SentenceSplitRx = new(
            @"(?<!\b(?:vs|etc)\.)(?<=[.!?]" + Emoji + @"*)\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TerminatedRx = new(@"[.!?""”]" + Emoji + "*$", RegexOptions.Compiled);

        public static string Clean(string raw, int maxSentences)
        {
            string text = MoveMarkup.StripInputCodes(HushRx.Replace(raw, ""));

            text = HeadingRx.Replace(text, m => IsShortTitle(m.Groups["t"].Value) ? "" : m.Groups["t"].Value);
            text = ListLineRx.Replace(text, m => EndWithPeriod(m.Groups["t"].Value) + " ");
            text = BoldLabelRx.Replace(text, "");
            text = BoldRx.Replace(text, "$2");
            text = text.Replace("*", "");

            text = WhitespaceRx.Replace(text, " ").Trim();
            text = FillerRx.Replace(text, "");
            text = SpaceBeforePunctuationRx.Replace(text, "$1");
            text = EmojiGlueRx.Replace(text, "$1");

            var sentences = SplitSentences(text);

            if (sentences.Count > 0 && !TerminatedRx.IsMatch(sentences[^1]))
                sentences.RemoveAt(sentences.Count - 1);

            return string.Join(" ", sentences.Take(maxSentences));
        }

        public static List<string> SplitSentences(string text) =>
            SentenceSplitRx.Split(text).Where(s => s.Length > 0).ToList();

        private static bool IsShortTitle(string line)
        {
            line = line.Trim();
            return line.Length <= 60 && !TerminatedRx.IsMatch(line);
        }

        private static string EndWithPeriod(string item)
        {
            item = item.Trim();
            return item.Length > 0 && !TerminatedRx.IsMatch(item) && !item.EndsWith(':') ? item + "." : item;
        }
    }
}