using System;
using System.Collections.Generic;

namespace StreetFighterML.Components.Services
{

    public static class ComboNotation
    {
        public const string ImageFolder = "images/combos/";

        public enum TokenKind { Air, Direction, Button, Separator, Text }

        /// <param name="Text">Direction: цифра. Button: "P" або "K". Text: підпис.</param>
        /// <param name="Strength">Button: "Light", "Medium", "Heavy" або null.</param>
        /// <param name="Charge">Direction: [4] - утримувати напрямок.</param>
        /// <param name="Hold">Button: [P] - утримувати кнопку.</param>
        public sealed record InputToken(
            TokenKind Kind, string Text = "", string? Strength = null, bool Charge = false, bool Hold = false);

        public static readonly Dictionary<string, string> MotionNames = new()
        {
            ["236"] = "Quarter-circle forward",
            ["214"] = "Quarter-circle back",
            ["623"] = "Dragon punch motion",
            ["421"] = "Reverse dragon punch motion",
            ["41236"] = "Half-circle forward",
            ["63214"] = "Half-circle back",
            ["236236"] = "Double quarter-circle forward",
            ["214214"] = "Double quarter-circle back",
            ["22"] = "Down, down",
            ["66"] = "Forward dash",
            ["44"] = "Back dash",
            ["2"] = "Down",
            ["4"] = "Back",
            ["6"] = "Forward",
            ["8"] = "Up"
        };

        public static List<InputToken> Parse(string? raw)
        {
            var tokens = new List<InputToken>();
            string s = (raw ?? "").Trim();
            int i = 0;
            bool hold = false;

            if (s.StartsWith("j.", StringComparison.OrdinalIgnoreCase))
            {
                tokens.Add(new InputToken(TokenKind.Air));
                i = 2;
            }

            while (i < s.Length)
            {
                char c = s[i];

                if (c is ' ' or '.') { i++; continue; }

                if (c == '~')
                {
                    tokens.Add(new InputToken(TokenKind.Separator));
                    i++;
                    continue;
                }

                if (c == '[')
                {
                    if (i + 2 < s.Length && char.IsDigit(s[i + 1]) && s[i + 2] == ']')
                    {
                        tokens.Add(new InputToken(TokenKind.Direction, s[i + 1].ToString(), Charge: true));
                        i += 3;
                    }
                    else
                    {
                        hold = true;
                        i++;
                    }
                    continue;
                }

                if (c == ']') { hold = false; i++; continue; }

                if (c >= '1' && c <= '9')
                {
                    if (c != '5') tokens.Add(new InputToken(TokenKind.Direction, c.ToString())); // 5 = standing
                    i++;
                    continue;
                }

                if ((c == 'L' || c == 'M' || c == 'H') && i + 1 < s.Length && (s[i + 1] == 'P' || s[i + 1] == 'K'))
                {
                    string strength = c == 'L' ? "Light" : c == 'M' ? "Medium" : "Heavy";
                    tokens.Add(new InputToken(TokenKind.Button, s[i + 1].ToString(), strength, Hold: hold));
                    i += 2;
                    continue;
                }

                if (c == 'P' || c == 'K')
                {
                    tokens.Add(new InputToken(TokenKind.Button, c.ToString(), null, Hold: hold));
                    i++;
                    continue;
                }

                int start = i;
                while (i < s.Length && "~[]0123456789".IndexOf(s[i]) < 0) i++;
                if (i == start) i++;

                string label = s[start..i].Trim();
                if (label.Length > 0) tokens.Add(new InputToken(TokenKind.Text, label));
            }

            if (tokens.Count == 0 && s.Length > 0)
                tokens.Add(new InputToken(TokenKind.Text, s));

            return tokens;
        }

        public static string Arrow(char digit) => digit switch
        {
            '1' => "↙",
            '2' => "↓",
            '3' => "↘",
            '4' => "←",
            '6' => "→",
            '7' => "↖",
            '8' => "↑",
            '9' => "↗",
            _ => digit.ToString()
        };

        public static string ButtonImage(InputToken t) =>
            $"{ImageFolder}{(t.Text == "P" ? "punch" : "kick")}{t.Strength ?? "Any"}.png";

        public static string ButtonName(InputToken t) =>
            $"{t.Strength ?? "Any strength"} {(t.Text == "P" ? "punch" : "kick")}";
    }

   
    public static class CharacterArt
    {
        private static string Normalize(string? name)
            => (name ?? "").ToLowerInvariant().Replace("-", "").Replace(" ", "").Replace(".", "").Replace("'", "");

        public static string GetFile(string? character)
        {
            if (string.IsNullOrEmpty(character)) return "";

            return Normalize(character) switch
            {
                "chunli" => "chunli-sf6-art.png",
                "akuma" => "akuma-sf6-render.png",
                "aki" => "aki-streetfighter6-render.png",
                "blanka" => "blanka-sf6.png",
                "cammy" => "cammy-streetfighter6-transparent.png",
                "deejay" => "deejay-streetfighter6-render.png",
                "dhalsim" => "dhalsim-sf6-render.png",
                "ed" => "ed-streetfighter6-render.png",
                "ehonda" => "ehonda-sf6-render.png",
                "elena" => "elena-streetfighter6-render.png",
                "guile" => "guile-sf6-render-transparent.png",
                "jamie" => "jamie-sf6-character-art.png",
                "jp" => "jp-streetfighter6-render.png",
                "juri" => "juri-streetfighter6-art-transparent.png",
                "ken" => "ken-sf6-render.png",
                "kimberly" => "kimberly-streetfighter6-art-transparent.png",
                "lily" => "lily-streetfighter6-transparent.png",
                "luke" => "luke-sf6-character-art.png",
                "mai" => "mai-streetfighter6-render.png",
                "manon" => "manon-streetfighter6-render.png",
                "marisa" => "marisa-streetfighter6-render.png",
                "rashid" => "rashid-streetfighter6-render.png",
                "ryu" => "ryu-sf6-character-art.png",
                "sagat" => "sagat-streetfighter6-character-render.png",
                "terry" => "terry-bogard-streetfighter6-render-transparent.png",
                "zangief" => "zangief-streetfighter6-transparent.png",
                _ => ""
            };
        }
    }
}