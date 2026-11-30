using Microsoft.ML;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using StreetFighterML.Models;
using StreetFighterML.Components.Services;

namespace StreetFighterML.Components.Services
{
    public class MatchmakingService
    {
        private readonly MLContext _mlContext;
        private ITransformer _model;
        private PredictionEngine<PlayerData, PlayerClusterPrediction> _predictionEngine;

        public MatchmakingService()
        {
            _mlContext = new MLContext(seed: 0);
        }

        public void LoadOrTrainModel(List<PlayerData> dataset, string modelFileName = "matchmaking_model.zip")
        {
            string modelPath = Path.Combine(FileSystem.AppDataDirectory, modelFileName);

            if (File.Exists(modelPath))
            {
                _model = _mlContext.Model.Load(modelPath, out _);
            }
            else
            {
                IDataView dataView = _mlContext.Data.LoadFromEnumerable(dataset);
                var pipeline = _mlContext.Transforms.Concatenate("Features", nameof(PlayerData.SkillIndex))
                    .Append(_mlContext.Transforms.NormalizeMinMax("Features"))
                    .Append(_mlContext.Clustering.Trainers.KMeans(featureColumnName: "Features", numberOfClusters: 5));

                _model = pipeline.Fit(dataView);
                _mlContext.Model.Save(_model, dataView.Schema, modelPath);
            }

            _predictionEngine = _mlContext.Model.CreatePredictionEngine<PlayerData, PlayerClusterPrediction>(_model);
        }

        public List<PlayerData> FindOpponents(PlayerData currentUser, List<PlayerData> allPlayers, int topCount = 10)
        {
            var userPrediction = _predictionEngine.Predict(currentUser);

            return allPlayers
                .Where(p => p.CfnId != currentUser.CfnId)
                .Select(p => new {
                    Player = p,
                    Prediction = _predictionEngine.Predict(p),
                    SkillDiff = Math.Abs(p.SkillIndex - currentUser.SkillIndex)
                })
                .Where(m => m.Prediction.PredictedClusterId == userPrediction.PredictedClusterId)
                .OrderBy(m => m.SkillDiff)
                .Select(m => m.Player)
                .Take(topCount)
                .ToList();
        }
    }
}