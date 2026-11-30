using System.Collections.Generic;

namespace StreetFighterML.Models
{
    public sealed record GuideLink(string Label, string Url);

    /// <summary>Один блок тексту з гайду. Type: Text | List | Table header | Table row | Table caption.</summary>
    public sealed class GuideBlock
    {
        public string Type { get; init; } = "Text";
        public string Text { get; init; } = "";
        public IReadOnlyList<GuideLink> Links { get; init; } = new List<GuideLink>();
    }

    /// <summary>Підрозділ (h3/h4) всередині секції.</summary>
    public sealed class GuideGroup
    {
        public string Title { get; init; } = "";
        public List<GuideBlock> Blocks { get; } = new();
    }

    /// <summary>Секція (h2) вкладки гайду: Neutral, Offense, Defense, опонент у Matchups тощо.</summary>
    public sealed class GuideSection
    {
        public string Title { get; init; } = "";
        public List<GuideGroup> Groups { get; } = new();
    }

    /// <summary>Таблиця фрейм-даних прийому (Startup / Active / Recovery ...).</summary>
    public sealed class FrameTable
    {
        public List<string> Headers { get; set; } = new();
        public List<List<string>> Rows { get; } = new();
    }

    /// <summary>Картка прийому: назва, інпути, картинки, фрейм-дата, нотатки.</summary>
    public sealed class MoveCard
    {
        public string Section { get; set; } = "";       // Normals, Special Moves ...
        public string Subsection { get; set; } = "";    // Standing Normals ...
        public string Name { get; set; } = "";
        public string ClassicInput { get; set; } = "";
        public string ModernInput { get; set; } = "";
        public string? ImageUri { get; set; }           // data: URI з картинки в Excel
        public string? HitboxUri { get; set; }
        public List<FrameTable> Tables { get; } = new();
        public List<string> Notes { get; } = new();
        public string Description { get; set; } = "";
    }

    public sealed class CharacterGuide
    {
        public string Name { get; set; } = "";
        public List<MoveCard> Moves { get; set; } = new();

        /// <summary>true = картки зібрані з Guides_Overview (з картинками і фрейм-датою), false = fallback з sf6_moves.xlsx.</summary>
        public bool MovesFromOverview { get; set; }

        /// <summary>Вкладки: Combos, Strategy, Matchups, Resources.</summary>
        public Dictionary<string, List<GuideSection>> Pages { get; } = new();
    }
}