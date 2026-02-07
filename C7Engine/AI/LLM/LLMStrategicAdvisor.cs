using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using C7GameData;
using Serilog;

namespace C7Engine.AI.LLM {
    /// <summary>
    /// Strategic advisor powered by LLM.
    /// Analyzes game state and provides strategic decisions.
    /// </summary>
    public class LLMStrategicAdvisor {
        private static readonly ILogger log = Log.ForContext<LLMStrategicAdvisor>();
        private readonly OllamaAdapter _ollama;
        private readonly LLMLogger _logger;

        // Personality templates for different play styles
        private static readonly Dictionary<string, string> Personalities = new() {
            ["aggressive"] = "You are an aggressive, militaristic ruler. Expand territory through conquest. Build military early. Attack weakness when you see it.",
            ["diplomatic"] = "You are a diplomatic, trade-focused ruler. Seek alliances and peace. Build wealth through commerce. Only fight defensive wars.",
            ["scientific"] = "You are a scientific, progress-focused ruler. Prioritize research and wonders. Build universities. Win through technology.",
            ["expansionist"] = "You are an expansionist ruler. Grab territory early with settlers. Secure resources. Build wide, not tall.",
            ["balanced"] = "You are a balanced ruler. Adapt to circumstances. Keep options open. React to threats but don't overcommit."
        };

        public string CurrentPersonality { get; set; } = "balanced";

        public LLMStrategicAdvisor(OllamaAdapter ollama = null) {
            _ollama = ollama ?? new OllamaAdapter();
            _logger = new LLMLogger();
        }

        /// <summary>
        /// Get strategic priorities for this turn.
        /// </summary>
        public async Task<StrategicDecision> GetStrategicPriorities(Player player) {
            var gameState = GameStateSerializer.Serialize(player);
            var prompt = BuildPrompt(player, gameState);

            _logger.LogPrompt(player, prompt);

            var response = await _ollama.Generate(prompt, temperature: 0.6f);

            _logger.LogResponse(player, response);

            if (!response.Success) {
                log.Warning("LLM failed, falling back to default priorities: {Error}", response.Error);
                return GetFallbackDecision();
            }

            var decision = ParseDecision(response.Text);
            _logger.LogDecision(player, decision);

            return decision;
        }

        private string BuildPrompt(Player player, string gameState) {
            var personality = Personalities.GetValueOrDefault(CurrentPersonality, Personalities["balanced"]);
            var civName = player.civilization?.name ?? "Your Empire";

            return $@"You are playing Civilization III as {civName}.

PERSONALITY: {personality}

CURRENT GAME STATE:
{gameState}

Based on the situation, decide your strategic priorities for this turn.

Respond with ONLY valid JSON in this exact format (no other text):
{{
  ""reasoning"": ""Brief explanation of your strategic thinking"",
  ""priorities"": [
    {{""type"": ""EXPANSION"", ""weight"": 70, ""note"": ""why""}},
    {{""type"": ""MILITARY"", ""weight"": 50, ""note"": ""why""}},
    {{""type"": ""RESEARCH"", ""weight"": 60, ""note"": ""why""}},
    {{""type"": ""ECONOMY"", ""weight"": 40, ""note"": ""why""}}
  ],
  ""recommendedTech"": ""Tech name to research or null"",
  ""urgentActions"": [""list of urgent things to do""],
  ""diplomaticStance"": {{
    ""default"": ""NEUTRAL""
  }}
}}

Priority types: EXPANSION, MILITARY, RESEARCH, ECONOMY, DEFENSE, DIPLOMACY, CULTURE
Weights should be 0-100 indicating importance.
Keep response under 500 tokens.
IMPORTANT: Respond for THIS TURN ONLY. Do not simulate future turns or continue the conversation.
";
        }

        private StrategicDecision ParseDecision(string responseText) {
            try {
                // Try to extract JSON from response (in case there's extra text)
                var jsonStart = responseText.IndexOf('{');
                var jsonEnd = responseText.LastIndexOf('}');
                
                if (jsonStart == -1 || jsonEnd == -1 || jsonEnd <= jsonStart) {
                    log.Warning("No JSON found in LLM response");
                    return GetFallbackDecision();
                }

                var jsonText = responseText.Substring(jsonStart, jsonEnd - jsonStart + 1);
                
                var options = new JsonSerializerOptions {
                    PropertyNameCaseInsensitive = true,
                    AllowTrailingCommas = true
                };

                var parsed = JsonSerializer.Deserialize<LLMDecisionResponse>(jsonText, options);

                var decision = new StrategicDecision {
                    Reasoning = parsed?.Reasoning ?? "No reasoning provided",
                    RecommendedTech = parsed?.RecommendedTech,
                    UrgentActions = parsed?.UrgentActions ?? new List<string>(),
                    RawResponse = responseText
                };

                // Convert priorities
                if (parsed?.Priorities != null) {
                    foreach (var p in parsed.Priorities) {
                        decision.Priorities[p.Type.ToUpperInvariant()] = new PriorityInfo {
                            Weight = p.Weight,
                            Note = p.Note
                        };
                    }
                }

                // Convert diplomatic stance
                if (parsed?.DiplomaticStance != null) {
                    foreach (var kvp in parsed.DiplomaticStance) {
                        decision.DiplomaticStance[kvp.Key] = kvp.Value;
                    }
                }

                return decision;
            }
            catch (Exception ex) {
                log.Warning(ex, "Failed to parse LLM decision, using fallback");
                return GetFallbackDecision();
            }
        }

        private StrategicDecision GetFallbackDecision() {
            return new StrategicDecision {
                Reasoning = "Fallback: LLM unavailable, using balanced approach",
                Priorities = new Dictionary<string, PriorityInfo> {
                    ["EXPANSION"] = new() { Weight = 60, Note = "Default priority" },
                    ["MILITARY"] = new() { Weight = 50, Note = "Default priority" },
                    ["RESEARCH"] = new() { Weight = 70, Note = "Default priority" },
                    ["ECONOMY"] = new() { Weight = 50, Note = "Default priority" }
                },
                UrgentActions = new List<string>(),
                IsFallback = true
            };
        }

        // JSON deserialization classes
        private class LLMDecisionResponse {
            public string Reasoning { get; set; }
            public List<PriorityEntry> Priorities { get; set; }
            public string RecommendedTech { get; set; }
            public List<string> UrgentActions { get; set; }
            public Dictionary<string, string> DiplomaticStance { get; set; }
        }

        private class PriorityEntry {
            public string Type { get; set; }
            public int Weight { get; set; }
            public string Note { get; set; }
        }
    }

    /// <summary>
    /// Strategic decision from the LLM.
    /// </summary>
    public class StrategicDecision {
        public string Reasoning { get; set; }
        public Dictionary<string, PriorityInfo> Priorities { get; set; } = new();
        public string RecommendedTech { get; set; }
        public List<string> UrgentActions { get; set; } = new();
        public Dictionary<string, string> DiplomaticStance { get; set; } = new();
        public bool IsFallback { get; set; } = false;
        public string RawResponse { get; set; }

        public int GetPriorityWeight(string type) {
            return Priorities.TryGetValue(type.ToUpperInvariant(), out var info) ? info.Weight : 50;
        }
    }

    public class PriorityInfo {
        public int Weight { get; set; }
        public string Note { get; set; }
    }
}
