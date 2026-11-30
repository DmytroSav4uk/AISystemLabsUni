using Microsoft.ML.Data;

namespace StreetFighterML.Models
{
    public class ClubData
    {
        public string ClubId { get; set; } = "";
        public string ClubName { get; set; } = "";
        public string LeaderName { get; set; } = "";
        public string MembersCount { get; set; } = "";
        public string CpLast30Days { get; set; } = "";
        public float AvgSkillIndex { get; set; }
        public string ScannedMembers { get; set; } = "";
        public string ClubUrl { get; set; } = "";
    }

    public class ClubClusterPrediction
    {
        [ColumnName("PredictedLabel")]
        public uint PredictedClusterId { get; set; }
        public float[] Score { get; set; } = Array.Empty<float>();
    }
}