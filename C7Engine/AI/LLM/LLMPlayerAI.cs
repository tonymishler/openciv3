using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using C7GameData;
using Serilog;

namespace C7Engine.AI.LLM {
    /// <summary>
    /// LLM-powered AI player.
    /// Uses LLM for strategic decisions, falls back to standard AI for tactical execution.
    /// </summary>
    public class LLMPlayerAI {
        private static readonly ILogger log = Log.ForContext<LLMPlayerAI>();
        private readonly LLMStrategicAdvisor _advisor;
        private readonly LLMLogger _logger;
        private readonly bool _enabled;

        // Cache decisions to avoid re-querying LLM every turn
        private StrategicDecision _cachedDecision;
        private int _lastDecisionTurn = -1;
        private const int DECISION_CACHE_TURNS = 5; // Re-evaluate every N turns

        public LLMPlayerAI(bool enabled = true, string personality = "balanced") {
            _enabled = enabled;
            _advisor = new LLMStrategicAdvisor {
                CurrentPersonality = personality
            };
            _logger = new LLMLogger();
        }

        /// <summary>
        /// Play a turn for the given player using LLM guidance.
        /// </summary>
        /// <summary>
        /// Pre-fetch LLM decisions for multiple players in parallel.
        /// Call this before processing AI turns to warm up the cache.
        /// </summary>
        public static async Task PrefetchDecisions(IEnumerable<Player> players, int currentTurn) {
            var tasks = new List<Task>();
            foreach (var player in players) {
                if (!IsLLMEnabled(player) || player.isHuman || player.isBarbarians) continue;
                var llmAI = GetOrCreateLLMAI(player);
                tasks.Add(llmAI.GetStrategicDecision(player, currentTurn));
            }
            if (tasks.Count > 0) {
                log.Information("Prefetching {Count} LLM decisions in parallel...", tasks.Count);
                await Task.WhenAll(tasks);
                log.Information("Prefetch complete");
            }
        }

        public static async Task PlayTurn(Player player, Random rng, List<Tech> techs) {
            // Check if LLM AI is enabled for this player
            if (!IsLLMEnabled(player)) {
                await PlayerAI.PlayTurn(player, rng, techs);
                return;
            }

            var llmAI = GetOrCreateLLMAI(player);
            await llmAI.PlayTurnInternal(player, rng, techs);
        }

        private async Task PlayTurnInternal(Player player, Random rng, List<Tech> techs) {
            if (player.isHuman || player.isBarbarians) {
                return;
            }

            var currentTurn = EngineStorage.gameData?.turn ?? 0;
            var civName = player.civilization?.cityNames[0] ?? "AI";

            log.Information("-> Begin LLM AI turn for {Civ} (Turn {Turn})", civName, currentTurn);
            LLMDebugState.Instance.ClearTurnActions();

            // Get strategic decision from LLM (cached for a few turns)
            var decision = await GetStrategicDecision(player, currentTurn);

            // Apply LLM recommendations
            ApplyStrategicDecision(player, decision, techs);

            // Use standard AI for tactical execution (unit moves, etc.)
            // The strategic priorities from LLM will influence these decisions
            await ExecuteTacticalTurn(player, rng, techs);

            log.Information("-> End LLM AI turn for {Civ}", civName);
        }

        internal async Task<StrategicDecision> GetStrategicDecision(Player player, int currentTurn) {
            // Use cached decision if still valid
            if (_cachedDecision != null && 
                currentTurn - _lastDecisionTurn < DECISION_CACHE_TURNS) {
                log.Debug("Using cached strategic decision from turn {Turn}", _lastDecisionTurn);
                return _cachedDecision;
            }

            // Get fresh decision from LLM
            log.Information("Querying LLM for strategic decision...");
            _cachedDecision = await _advisor.GetStrategicPriorities(player);
            _lastDecisionTurn = currentTurn;

            log.Information("LLM Decision: {Reasoning}", _cachedDecision.Reasoning);

            return _cachedDecision;
        }

        private void ApplyStrategicDecision(Player player, StrategicDecision decision, List<Tech> techs) {
            // Apply tech recommendation if provided
            if (!string.IsNullOrEmpty(decision.RecommendedTech)) {
                var recommendedTech = techs.Find(t => 
                    t.Name.Equals(decision.RecommendedTech, StringComparison.OrdinalIgnoreCase));

                if (recommendedTech != null && 
                    player.GetAvailableTechsToResearch(techs).Contains(recommendedTech)) {
                    
                    player.ResearchQueue.Clear();
                    player.AddTechItemToResearchQueue(recommendedTech);
                    player.SetCurrentlyResearchedTech(recommendedTech.id);
                    
                    log.Information("LLM recommended tech: {Tech}", decision.RecommendedTech);
                    _logger.LogAction(player, "SET_RESEARCH", new { tech = decision.RecommendedTech });
                }
            }

            // Convert LLM priorities to game's StrategicPriority format
            // This influences the standard AI's unit/city decisions
            UpdatePlayerPriorities(player, decision);
        }

        private void UpdatePlayerPriorities(Player player, StrategicDecision decision) {
            // Map LLM priorities to game's priority system
            // The game uses StrategicPriorityData list

            // For now, we'll influence the turnsUntilPriorityReevaluation
            // to prevent the standard AI from overriding our decisions
            if (!decision.IsFallback) {
                player.turnsUntilPriorityReevaluation = DECISION_CACHE_TURNS + 1;
            }

            // Log the priority mapping
            foreach (var priority in decision.Priorities) {
                _logger.LogAction(player, "SET_PRIORITY", new { 
                    type = priority.Key, 
                    weight = priority.Value.Weight,
                    note = priority.Value.Note
                });
            }
        }

        private async Task ExecuteTacticalTurn(Player player, Random rng, List<Tech> techs) {
            // Reuse standard AI for tactical execution
            // This handles unit movement, combat, city production, etc.

            // Pick tech if not already set by LLM
            PlayerAI.MaybePickTechToResearch(player, techs);

            // Let standard AI handle unit actions
            // We could override this in the future for more LLM control
            await DoUnitActionsWithLogging(player);

            // Adjust sliders (standard AI logic is fine here)
            AdjustSliders(player);
        }

        private async Task DoUnitActionsWithLogging(Player player) {
            // Sort settlers last
            player.units.Sort((x, y) => 
                (x.unitType.name == "Settler").CompareTo(y.unitType.name == "Settler"));

            foreach (MapUnit unit in player.units.ToArray()) {
                if (unit.isFortified) {
                    continue;
                }

                for (int attempt = 0; attempt < 2; ++attempt) {
                    if (unit.currentAI == null) {
                        unit.currentAI = PlayerAI.GetAIForUnit(unit, player);
                        
                        // Log unit AI assignment
                        _logger.LogAction(player, "ASSIGN_UNIT_AI", new {
                            unitType = unit.unitType?.name,
                            unitId = unit.id.ToString(),
                            aiType = unit.currentAI?.GetType().Name
                        });
                    }

                    var result = await unit.currentAI.PlayTurn(player, unit);
                    
                    if (result == C7GameData.UnitAI.Result.InProgress) {
                        break;
                    }

                    if (result == C7GameData.UnitAI.Result.Error || 
                        unit.hitPointsRemaining <= 0 || 
                        unit.isFortified) {
                        unit.currentAI = null;
                        break;
                    }

                    unit.currentAI = PlayerAI.GetAIForUnit(unit, player);
                }

                player.tileKnowledge.AddTilesToKnown(unit.location);
            }
        }

        private void AdjustSliders(Player player) {
            // Use standard slider logic - it's already pretty good
            const int MAX_SLIDER_VALUE = 10;
            const int MAX_AI_LUXURY_SLIDER = 5;

            player.luxuryRate = 0;
            player.scienceRate = 0;
            player.taxRate = 0;

            while (MostCitiesUnhappy(player) && player.luxuryRate < MAX_AI_LUXURY_SLIDER) {
                ++player.luxuryRate;
            }

            player.scienceRate = MAX_SLIDER_VALUE - player.luxuryRate;
            while (player.CalculateGoldPerTurn() < 0 && player.scienceRate > 0) {
                player.scienceRate--;
                player.taxRate++;
            }
        }

        private bool MostCitiesUnhappy(Player player) {
            int unhappyCities = player.cities.Count(c => 
                c.RecalculateCitizenMoods(EngineStorage.gameData) == City.Mood.Unhappy);
            return unhappyCities / (double)player.cities.Count > .1;
        }

        // ========== Static Configuration ==========

        private static Dictionary<string, LLMPlayerAI> _playerAIs = new();
        private static HashSet<string> _enabledPlayers = new();

        /// <summary>
        /// Enable LLM AI for a specific player.
        /// </summary>
        public static void EnableForPlayer(Player player, string personality = "balanced") {
            var id = player.id.ToString();
            _enabledPlayers.Add(id);
            _playerAIs[id] = new LLMPlayerAI(true, personality);
            log.Information("LLM AI enabled for {Civ} with personality: {Personality}", 
                player.civilization?.name, personality);
        }

        /// <summary>
        /// Disable LLM AI for a specific player.
        /// </summary>
        public static void DisableForPlayer(Player player) {
            var id = player.id.ToString();
            _enabledPlayers.Remove(id);
            _playerAIs.Remove(id);
            log.Information("LLM AI disabled for {Civ}", player.civilization?.name);
        }

        /// <summary>
        /// Check if LLM AI is enabled for a player.
        /// </summary>
        public static bool IsLLMEnabled(Player player) {
            return _enabledPlayers.Contains(player.id.ToString());
        }

        /// <summary>
        /// Get or create the LLM AI instance for a player.
        /// </summary>
        private static LLMPlayerAI GetOrCreateLLMAI(Player player) {
            var id = player.id.ToString();
            if (!_playerAIs.ContainsKey(id)) {
                _playerAIs[id] = new LLMPlayerAI();
            }
            return _playerAIs[id];
        }

        /// <summary>
        /// Enable LLM AI for all non-human players.
        /// </summary>
        public static void EnableForAllAI(string personality = "balanced") {
            if (EngineStorage.gameData?.players == null) return;

            foreach (var player in EngineStorage.gameData.players) {
                if (!player.isHuman && !player.isBarbarians) {
                    EnableForPlayer(player, personality);
                }
            }
        }

        /// <summary>
        /// Disable LLM AI for all players.
        /// </summary>
        public static void DisableAll() {
            _enabledPlayers.Clear();
            _playerAIs.Clear();
            log.Information("LLM AI disabled for all players");
        }
    }
}
