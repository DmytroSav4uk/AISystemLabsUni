using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using ExcelDataReader;
using StreetFighterML.Models;

namespace StreetFighterML.Components.Services
{

    public static class ProfileExcelParser
    {
        static ProfileExcelParser()
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        }

        public static ProfileSnapshot Parse(Stream xlsx)
        {
            DataSet data;
            try
            {
                using var reader = ExcelReaderFactory.CreateReader(xlsx);
                data = reader.AsDataSet(new ExcelDataSetConfiguration
                {
                    ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = true }
                });
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("This is not a valid Excel file.", ex);
            }

            var profileTable = data.Tables["Profile Overview"]
                ?? throw new InvalidDataException(
                    "Sheet \"Profile Overview\" was not found. Upload the profile export Excel file " +
                    "(sheets: Profile Overview, Character Stats, Battle Log, Player Clubs).");

            if (profileTable.Rows.Count == 0)
                throw new InvalidDataException("Sheet \"Profile Overview\" is empty.");

            var p = profileTable.Rows[0];
            var snapshot = new ProfileSnapshot
            {
                Profile = new ProfileInfo
                {
                    CfnId = Get(p, "CFN / ID"),
                    FighterName = Get(p, "Fighter Name"),
                    UserCode = Get(p, "User Code (CFN)"),
                    Title = Get(p, "Title"),
                    MainCharacter = Get(p, "Main Character"),
                    Rank = Get(p, "Selected Char Rank"),
                    LeaguePoints = Get(p, "Selected Char LP"),
                    Kudos = Get(p, "Selected Char Kudos"),
                    Comment = Get(p, "Comment"),
                    SkillIndex = Get(p, "Skill Index")
                }
            };

            if (string.IsNullOrWhiteSpace(snapshot.Profile.FighterName))
                throw new InvalidDataException("Sheet \"Profile Overview\" has no Fighter Name.");

            foreach (DataRow r in Rows(data, "Character Stats"))
            {
                var name = Get(r, "Character");
                if (name.Length == 0) continue;

                snapshot.CharacterStats.Add(new CharacterStatRow
                {
                    Character = name,
                    WinsBattles = FormatWinsBattles(Get(r, "Wins / Battles")),
                    WinRate = Get(r, "Win Rate (%)"),
                    LeaguePoints = Get(r, "League Points (LP)"),
                    MasterRate = Get(r, "Master Rate (MR)"),
                    Kudos = Get(r, "Kudos")
                });
            }

            foreach (DataRow r in Rows(data, "Battle Log"))
            {
                var match = Get(r, "Match #");
                if (match.Length == 0) continue;

                var oppChar = Get(r, "Opponent Character");
                snapshot.Battles.Add(new BattleRow
                {
                    MatchNumber = match,
                    Date = Get(r, "Date"),
                    MyCharacter = Get(r, "My Character"),
                    Result = Get(r, "Result"),
                    OpponentName = Get(r, "Opponent Name"),
                    OpponentCharacter = oppChar.Length == 0 ? "Unknown" : oppChar,
                    OpponentRank = Get(r, "Opponent LP / Rank")
                });
            }

            foreach (DataRow r in Rows(data, "Player Clubs"))
            {
                var name = Get(r, "Club Name");
                if (name.Length == 0) continue;

                snapshot.Clubs.Add(new ClubRow
                {
                    Name = name,
                    Tags = Get(r, "Tags"),
                    Leader = Get(r, "Leader Name"),
                    Points = Get(r, "CP (Last 30 days)"),
                    Members = Get(r, "Members"),
                    Online = Get(r, "Online"),
                    Url = Get(r, "Club URL")
                });
            }

            return snapshot;
        }

        private static IEnumerable<DataRow> Rows(DataSet data, string sheet)
        {
            var table = data.Tables[sheet];
            if (table == null) yield break;
            foreach (DataRow row in table.Rows) yield return row;
        }

        private static string Get(DataRow row, string column)
        {
            if (!row.Table.Columns.Contains(column)) return "";

            var value = row[column];
            if (value == null || value is DBNull) return "";

            return value switch
            {
                double d => d.ToString("0.######", CultureInfo.InvariantCulture),
                float f => f.ToString("0.######", CultureInfo.InvariantCulture),
                DateTime dt => dt.ToString("MM/dd/yyyy HH:mm", CultureInfo.InvariantCulture),
                _ => Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? ""
            };
        }

        private static string FormatWinsBattles(string raw)
        {
            var m = Regex.Match(raw, @"Wins:\s*(\d+)\s*/\s*Battles:\s*(\d+)", RegexOptions.IgnoreCase);
            return m.Success ? $"{m.Groups[1].Value} / {m.Groups[2].Value}" : raw;
        }
    }
}