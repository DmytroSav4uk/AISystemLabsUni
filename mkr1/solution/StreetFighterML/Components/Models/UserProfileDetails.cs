using System.Collections.Generic;

namespace StreetFighterML.Models
{
    // Stored in localStorage as JSON, so keep these plain (public get/set).
    public class ProfileSnapshot
    {
        public ProfileInfo Profile { get; set; } = new();
        public List<CharacterStatRow> CharacterStats { get; set; } = new();
        public List<BattleRow> Battles { get; set; } = new();
        public List<ClubRow> Clubs { get; set; } = new();
    }

    public class ProfileInfo
    {
        public string CfnId { get; set; } = "";
        public string FighterName { get; set; } = "";
        public string UserCode { get; set; } = "";
        public string Title { get; set; } = "";
        public string MainCharacter { get; set; } = "";
        public string Rank { get; set; } = "";
        public string LeaguePoints { get; set; } = "";
        public string Kudos { get; set; } = "";
        public string Comment { get; set; } = "";
        public string SkillIndex { get; set; } = "";
    }

    public class CharacterStatRow
    {
        public string Character { get; set; } = "";
        public string WinsBattles { get; set; } = "";   // "129 / 314"
        public string WinRate { get; set; } = "";
        public string LeaguePoints { get; set; } = "";
        public string MasterRate { get; set; } = "";
        public string Kudos { get; set; } = "";
    }

    public class BattleRow
    {
        public string MatchNumber { get; set; } = "";
        public string Date { get; set; } = "";
        public string MyCharacter { get; set; } = "";
        public string Result { get; set; } = "";
        public string OpponentName { get; set; } = "";
        public string OpponentCharacter { get; set; } = "";
        public string OpponentRank { get; set; } = "";
    }

    public class ClubRow
    {
        public string Name { get; set; } = "";
        public string Tags { get; set; } = "";
        public string Leader { get; set; } = "";
        public string Points { get; set; } = "";
        public string Members { get; set; } = "";
        public string Online { get; set; } = "";
        public string Url { get; set; } = "";
    }
    public class CharacterStat
    {
        public string Character { get; set; } = "";
        public string WinsBattles { get; set; } = "";
        public string WinRate { get; set; } = "";
        public string LeaguePoints { get; set; } = "";
        public string Kudos { get; set; } = "";
    }

    public class BattleLogEntry
    {
        public int MatchNumber { get; set; }
        public string Date { get; set; } = "";
        public string MyCharacter { get; set; } = "";
        public string Result { get; set; } = "";
        public string OpponentName { get; set; } = "";
        public string OpponentCharacter { get; set; } = "";
        public string OpponentRank { get; set; } = "";
    }
}