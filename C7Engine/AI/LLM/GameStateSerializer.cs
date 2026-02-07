using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using C7GameData;
using Serilog;

namespace C7Engine.AI.LLM {
    /// <summary>
    /// Serializes game state into a format suitable for LLM consumption.
    /// Balances detail with token efficiency.
    /// </summary>
    public class GameStateSerializer {
        private static ILogger log = Log.ForContext<GameStateSerializer>();

        /// <summary>
        /// Serialize the current game state from a player's perspective.
        /// </summary>
        public static string Serialize(Player player) {
            var gameData = EngineStorage.gameData;
            var state = new Dictionary<string, object> {
                ["turn"] = gameData?.turn ?? 0,
                ["myEmpire"] = SerializePlayer(player, gameData),
                ["threats"] = AnalyzeThreats(player),
            };

            return JsonSerializer.Serialize(state, new JsonSerializerOptions { 
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });
        }

        private static object SerializePlayer(Player player, GameData gameData) {
            // Look up the current tech being researched
            string currentTechName = "None";
            if (player.currentlyResearchedTech != null && gameData?.techs != null) {
                var tech = gameData.techs.Find(t => t.id == player.currentlyResearchedTech);
                currentTechName = tech?.Name ?? "Unknown";
            }

            return new {
                civilization = player.civilization?.name ?? "Unknown",
                government = player.government?.name ?? "Despotism",
                gold = player.gold,
                luxuryRate = player.luxuryRate,
                scienceRate = player.scienceRate,
                taxRate = player.taxRate,
                researchingTech = currentTechName,
                cityCount = player.cities.Count,
                unitCount = player.units.Count,
                cities = player.cities.Select(c => new {
                    name = c.name,
                    residentCount = c.residents.Count,
                    shieldsStored = c.shieldsStored,
                    foodStored = c.foodStored,
                    isCapital = c.capital,
                    inCivilDisorder = c.isInCivilDisorder
                }).ToList(),
                militarySummary = SummarizeMilitary(player),
                knownTechs = GetKnownTechNames(player, gameData)
            };
        }

        private static List<string> GetKnownTechNames(Player player, GameData gameData) {
            if (player.knownTechs == null || gameData?.techs == null) {
                return new List<string>();
            }
            return player.knownTechs
                .Select(techId => gameData.techs.Find(t => t.id == techId)?.Name ?? "Unknown")
                .Where(name => name != "Unknown")
                .ToList();
        }

        private static object SummarizeMilitary(Player player) {
            var unitGroups = player.units
                .GroupBy(u => u.unitType?.name ?? "Unknown")
                .Select(g => new { unit = g.Key, count = g.Count() })
                .OrderByDescending(g => g.count)
                .ToList();

            return new {
                totalUnits = player.units.Count,
                breakdown = unitGroups
            };
        }

        private static object AnalyzeThreats(Player player) {
            var threats = new List<object>();
            
            // Check for civil disorder
            foreach (var city in player.cities.Where(c => c.isInCivilDisorder)) {
                threats.Add(new {
                    type = "CIVIL_DISORDER",
                    city = city.name
                });
            }

            return threats;
        }

        /// <summary>
        /// Create a compact summary for mid-turn decisions (less tokens).
        /// </summary>
        public static string SerializeCompact(Player player) {
            var gameData = EngineStorage.gameData;
            string currentTechName = "None";
            if (player.currentlyResearchedTech != null && gameData?.techs != null) {
                var tech = gameData.techs.Find(t => t.id == player.currentlyResearchedTech);
                currentTechName = tech?.Name ?? "Unknown";
            }

            return $@"Turn {gameData?.turn ?? 0}: {player.civilization?.name ?? "Unknown"}
Cities: {player.cities.Count} | Units: {player.units.Count} | Gold: {player.gold}
Researching: {currentTechName}";
        }
    }
}
