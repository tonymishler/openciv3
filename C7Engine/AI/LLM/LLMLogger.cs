using System;
using System.IO;
using System.Text.Json;
using C7GameData;
using Serilog;

namespace C7Engine.AI.LLM {
    /// <summary>
    /// Logs all LLM interactions for debugging and analysis.
    /// Writes to logs/llm_ai_YYYY-MM-DD.log in JSON format.
    /// </summary>
    public class LLMLogger {
        private static readonly ILogger log = Log.ForContext<LLMLogger>();
        private readonly string _logDirectory;
        private readonly object _lock = new();

        public LLMLogger(string logDirectory = "logs") {
            _logDirectory = logDirectory;
            EnsureDirectoryExists();
        }

        private void EnsureDirectoryExists() {
            try {
                if (!Directory.Exists(_logDirectory)) {
                    Directory.CreateDirectory(_logDirectory);
                }
            }
            catch (Exception ex) {
                log.Warning(ex, "Could not create log directory: {Directory}", _logDirectory);
            }
        }

        private string GetLogPath() {
            return Path.Combine(_logDirectory, $"llm_ai_{DateTime.Now:yyyy-MM-dd}.log");
        }

        private void WriteEntry(object entry) {
            try {
                var json = JsonSerializer.Serialize(entry, new JsonSerializerOptions {
                    WriteIndented = false
                });

                lock (_lock) {
                    File.AppendAllText(GetLogPath(), json + Environment.NewLine);
                }
            }
            catch (Exception ex) {
                log.Warning(ex, "Failed to write LLM log entry");
            }
        }

        public void LogPrompt(Player player, string prompt) {
            var turn = EngineStorage.gameData?.turn ?? 0;
            var civ = player.civilization?.name ?? "Unknown";

            WriteEntry(new {
                timestamp = DateTime.Now.ToString("o"),
                type = "PROMPT",
                turn = turn,
                civilization = civ,
                playerId = player.id.ToString(),
                prompt = prompt,
                promptTokenEstimate = EstimateTokens(prompt)
            });

            // Also update the debug panel if available
            LLMDebugState.Instance.LastPrompt = prompt;
            LLMDebugState.Instance.CurrentCiv = civ;
            LLMDebugState.Instance.CurrentTurn = turn;
        }

        public void LogResponse(Player player, LLMResponse response) {
            var turn = EngineStorage.gameData?.turn ?? 0;
            var civ = player.civilization?.name ?? "Unknown";

            WriteEntry(new {
                timestamp = DateTime.Now.ToString("o"),
                type = "RESPONSE",
                turn = turn,
                civilization = civ,
                playerId = player.id.ToString(),
                success = response.Success,
                text = response.Text,
                error = response.Error,
                tokenCount = response.TokenCount,
                durationMs = response.DurationMs,
                model = response.Model
            });

            // Update debug panel
            LLMDebugState.Instance.LastResponse = response.Text;
            LLMDebugState.Instance.LastDurationMs = response.DurationMs;
            LLMDebugState.Instance.LastError = response.Error;
            LLMDebugState.Instance.TotalTokensUsed += response.TokenCount;
        }

        public void LogDecision(Player player, StrategicDecision decision) {
            var turn = EngineStorage.gameData?.turn ?? 0;
            var civ = player.civilization?.name ?? "Unknown";

            WriteEntry(new {
                timestamp = DateTime.Now.ToString("o"),
                type = "DECISION",
                turn = turn,
                civilization = civ,
                playerId = player.id.ToString(),
                reasoning = decision.Reasoning,
                priorities = decision.Priorities,
                recommendedTech = decision.RecommendedTech,
                urgentActions = decision.UrgentActions,
                diplomaticStance = decision.DiplomaticStance,
                isFallback = decision.IsFallback
            });

            // Update debug panel
            LLMDebugState.Instance.LastDecision = decision;
        }

        public void LogAction(Player player, string action, object details = null) {
            var turn = EngineStorage.gameData?.turn ?? 0;
            var civ = player.civilization?.name ?? "Unknown";

            WriteEntry(new {
                timestamp = DateTime.Now.ToString("o"),
                type = "ACTION",
                turn = turn,
                civilization = civ,
                playerId = player.id.ToString(),
                action = action,
                details = details
            });

            LLMDebugState.Instance.ActionsThisTurn.Add($"{action}: {JsonSerializer.Serialize(details)}");
        }

        // Rough token estimate (actual tokenization varies by model)
        private int EstimateTokens(string text) {
            if (string.IsNullOrEmpty(text)) return 0;
            // Rough estimate: ~4 characters per token for English
            return text.Length / 4;
        }
    }

    /// <summary>
    /// Singleton state for the debug UI panel.
    /// Updated by LLMLogger, read by the UI.
    /// </summary>
    public class LLMDebugState {
        private static LLMDebugState _instance;
        public static LLMDebugState Instance => _instance ??= new LLMDebugState();

        public bool ShowPanel { get; set; } = false;
        public string CurrentCiv { get; set; } = "";
        public int CurrentTurn { get; set; } = 0;
        public string LastPrompt { get; set; } = "";
        public string LastResponse { get; set; } = "";
        public int LastDurationMs { get; set; } = 0;
        public string LastError { get; set; } = "";
        public StrategicDecision LastDecision { get; set; }
        public int TotalTokensUsed { get; set; } = 0;
        public System.Collections.Generic.List<string> ActionsThisTurn { get; set; } = new();

        public void ClearTurnActions() {
            ActionsThisTurn.Clear();
        }

        public void TogglePanel() {
            ShowPanel = !ShowPanel;
        }
    }
}
