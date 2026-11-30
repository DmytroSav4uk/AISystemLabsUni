using Microsoft.ML.Data;

namespace StreetFighterML.Models
{
    public class PlayerData
    {
        public string? CfnId { get; set; }
        public string? FighterName { get; set; }
        public string? UserCodeCfn { get; set; }
        public string? Title { get; set; }
        public string? MainCharacter { get; set; }
        public float SkillIndex { get; set; }
    }

    public class PlayerClusterPrediction
    {
        [ColumnName("PredictedLabel")]
        public uint PredictedClusterId;

        [ColumnName("Score")]
        public float[] Distances;
    }
}