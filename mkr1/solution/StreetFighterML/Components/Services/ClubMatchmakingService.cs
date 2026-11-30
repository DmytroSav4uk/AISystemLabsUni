using Microsoft.ML;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Maui.Storage;
using StreetFighterML.Models;

namespace StreetFighterML.Components.Services
{
    public class ClubMatchmakingService
    {
        private readonly MLContext _mlContext;
        private ITransformer _model;
        private PredictionEngine<ClubData, ClubClusterPrediction> _predictionEngine;

        public ClubMatchmakingService()
        {
            _mlContext = new MLContext(seed: 0);
        }

        public void LoadOrTrainModel(List<ClubData> dataset, string modelFileName = "club_model.zip")
        {
            string modelPath = Path.Combine(FileSystem.AppDataDirectory, modelFileName);

            if (File.Exists(modelPath))
            {
                _model = _mlContext.Model.Load(modelPath, out _);
            }
            else
            {
                IDataView dataView = _mlContext.Data.LoadFromEnumerable(dataset);
                var pipeline = _mlContext.Transforms.Concatenate("Features", nameof(ClubData.AvgSkillIndex))
                    .Append(_mlContext.Transforms.NormalizeMinMax("Features"))
                    .Append(_mlContext.Clustering.Trainers.KMeans(featureColumnName: "Features", numberOfClusters: 4));

                _model = pipeline.Fit(dataView);
                _mlContext.Model.Save(_model, dataView.Schema, modelPath);
            }

            _predictionEngine = _mlContext.Model.CreatePredictionEngine<ClubData, ClubClusterPrediction>(_model);
        }

        public List<ClubData> FindClubs(PlayerData currentUser, List<ClubData> allClubs, int topCount = 2)
        {
            var virtualUserClub = new ClubData
            {
                ClubId = "virtual_user",
                ClubName = "User Target",
                AvgSkillIndex = currentUser.SkillIndex
            };

            var userPrediction = _predictionEngine.Predict(virtualUserClub);

            return allClubs
                .Select(c => new {
                    Club = c,
                    Prediction = _predictionEngine.Predict(c),
                    SkillDiff = Math.Abs(c.AvgSkillIndex - currentUser.SkillIndex)
                })
                .Where(m => m.Prediction.PredictedClusterId == userPrediction.PredictedClusterId)
                .OrderBy(m => m.SkillDiff)
                .Select(m => m.Club)
                .Take(topCount)
                .ToList();
        }
    }
}