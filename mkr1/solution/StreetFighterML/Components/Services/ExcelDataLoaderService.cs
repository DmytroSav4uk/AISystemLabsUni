using System;
using System.IO;
using System.Data;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Storage;
using ExcelDataReader;
using StreetFighterML.Models;

namespace StreetFighterML.Components.Services
{
    public class ExcelDataLoaderService
    {
        public ExcelDataLoaderService()
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        }

        public async Task<PlayerData?> LoadUserProfileAsync()
        {
            using var stream = await FileSystem.OpenAppPackageFileAsync("StreetFighter6_Stats.xlsx");
            //using var stream = await FileSystem.OpenAppPackageFileAsync("juriPlayer.xlsx");
            using var reader = ExcelReaderFactory.CreateReader(stream);

            var result = reader.AsDataSet(new ExcelDataSetConfiguration()
            {
                ConfigureDataTable = (_) => new ExcelDataTableConfiguration() { UseHeaderRow = true }
            });

            var profileTable = result.Tables["Profile Overview"];
            if (profileTable != null && profileTable.Rows.Count > 0)
            {
                var row = profileTable.Rows[0];
                return new PlayerData
                {
                    CfnId = row["CFN / ID"]?.ToString() ?? "",
                    FighterName = row["Fighter Name"]?.ToString() ?? "",
                    UserCodeCfn = row["User Code (CFN)"]?.ToString() ?? "",
                    Title = row["Title"]?.ToString() ?? "",
                    MainCharacter = row["Main Character"]?.ToString() ?? "",
                    SkillIndex = float.TryParse(row["Skill Index"]?.ToString(), out float val) ? val : 0f
                };
            }
            return null;
        }

        public async Task<List<PlayerData>> LoadAllPlayersAsync()
        {
            var playerList = new List<PlayerData>();

            using var stream = await FileSystem.OpenAppPackageFileAsync("parsedPlayersData.xlsx");
            using var reader = ExcelReaderFactory.CreateReader(stream);

            var result = reader.AsDataSet(new ExcelDataSetConfiguration()
            {
                ConfigureDataTable = (_) => new ExcelDataTableConfiguration() { UseHeaderRow = true }
            });

            var table = result.Tables["All Players Overview"];
            if (table != null)
            {
                foreach (DataRow row in table.Rows)
                {
                    if (float.TryParse(row["Skill Index"]?.ToString(), out float skillIndex))
                    {
                        playerList.Add(new PlayerData
                        {
                            CfnId = row["CFN / ID"]?.ToString() ?? "",
                            FighterName = row["Fighter Name"]?.ToString() ?? "",
                            UserCodeCfn = row["User Code (CFN)"]?.ToString() ?? "",
                            Title = row["Title"]?.ToString() ?? "",
                            MainCharacter = row["Main Character"]?.ToString() ?? "",
                            SkillIndex = skillIndex
                        });
                    }
                }
            }

            return playerList;
        }

        public async Task<List<CharacterStat>> LoadCharacterStatsAsync()
        {
            var stats = new List<CharacterStat>();
            await Task.Run(async () =>
            {
                using var stream = await FileSystem.OpenAppPackageFileAsync("StreetFighter6_Stats.xlsx");
                //using var stream = await FileSystem.OpenAppPackageFileAsync("juriPlayer.xlsx");

                using var reader = ExcelReaderFactory.CreateReader(stream);
                var result = reader.AsDataSet(new ExcelDataSetConfiguration()
                {
                    ConfigureDataTable = (_) => new ExcelDataTableConfiguration() { UseHeaderRow = true }
                });

                var table = result.Tables["Character Stats"];
                if (table != null)
                {
                    foreach (DataRow row in table.Rows)
                    {
                        var charName = row["Character"]?.ToString();
                        if (!string.IsNullOrEmpty(charName))
                        {
                            stats.Add(new CharacterStat
                            {
                                Character = charName,
                                WinsBattles = row["Wins / Battles"]?.ToString() ?? "",
                                WinRate = row["Win Rate (%)"]?.ToString() ?? "",
                                LeaguePoints = row["League Points (LP)"]?.ToString() ?? "",
                                Kudos = row["Kudos"]?.ToString() ?? ""
                            });
                        }
                    }
                }
            });
            return stats;
        }

        public async Task<List<BattleLogEntry>> LoadBattleLogAsync()
        {
            var logs = new List<BattleLogEntry>();
            await Task.Run(async () =>
            {
                using var stream = await FileSystem.OpenAppPackageFileAsync("StreetFighter6_Stats.xlsx");
                //using var stream = await FileSystem.OpenAppPackageFileAsync("juriPlayer.xlsx");
                using var reader = ExcelReaderFactory.CreateReader(stream);
                var result = reader.AsDataSet(new ExcelDataSetConfiguration()
                {
                    ConfigureDataTable = (_) => new ExcelDataTableConfiguration() { UseHeaderRow = true }
                });

                var table = result.Tables["Battle Log"];
                if (table != null)
                {
                    foreach (DataRow row in table.Rows)
                    {
                        if (int.TryParse(row["Match #"]?.ToString(), out int matchNum))
                        {
                            logs.Add(new BattleLogEntry
                            {
                                MatchNumber = matchNum,
                                Date = row["Date"]?.ToString() ?? "",
                                MyCharacter = row["My Character"]?.ToString() ?? "",
                                Result = row["Result"]?.ToString() ?? "",
                                OpponentName = row["Opponent Name"]?.ToString() ?? "",
                                OpponentCharacter = string.IsNullOrEmpty(row["Opponent Character"]?.ToString()) ? "Unknown" : row["Opponent Character"]?.ToString()!,
                                OpponentRank = row["Opponent LP / Rank"]?.ToString() ?? ""
                            });
                        }
                    }
                }
            });
            return logs;
        }

        public async Task<List<ClubData>> LoadAllClubsAsync()
        {
            var clubList = new List<ClubData>();

            using var stream = await FileSystem.OpenAppPackageFileAsync("parsedClubsData.xlsx");
            using var reader = ExcelReaderFactory.CreateReader(stream);

            var result = reader.AsDataSet(new ExcelDataSetConfiguration()
            {
                ConfigureDataTable = (_) => new ExcelDataTableConfiguration() { UseHeaderRow = true }
            });

            var table = result.Tables["Clubs Overview"];
            if (table != null)
            {
                foreach (DataRow row in table.Rows)
                {
                    if (float.TryParse(row["Avg Skill Index"]?.ToString(), out float avgSkill))
                    {
                        clubList.Add(new ClubData
                        {
                            ClubId = row["Club ID"]?.ToString() ?? "",
                            ClubName = row["Club Name"]?.ToString() ?? "",
                            LeaderName = row["Leader Name"]?.ToString() ?? "",
                            MembersCount = row["Members Count"]?.ToString() ?? "",
                            CpLast30Days = row["CP (Last 30 days)"]?.ToString() ?? "",
                            AvgSkillIndex = avgSkill,
                            ScannedMembers = row["Scanned Members"]?.ToString() ?? "",
                            ClubUrl = row["Club URL"]?.ToString() ?? ""
                        });
                    }
                }
            }

            return clubList;
        }
    }
  

    }