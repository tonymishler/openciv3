using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using C7GameData;
using Serilog;

namespace C7Engine.AI.LLM {
    /// <summary>
    /// Manages turn narration using voice synthesis.
    /// Generates synopsis of AI actions and plays audio.
    /// </summary>
    public class NarrationManager {
        private static readonly ILogger log = Log.ForContext<NarrationManager>();
        private readonly NarrationAdapter _adapter;
        private readonly OllamaAdapter _llm;
        private readonly bool _enabled;
        
        // Queue of pending narrations
        private readonly Queue<string> _audioQueue = new();
        private string _currentAudioPath;
        private bool _isPlaying;

        // Singleton for easy access
        private static NarrationManager _instance;
        public static NarrationManager Instance => _instance ??= new NarrationManager();

        public bool Enabled { get; set; } = true;

        public NarrationManager(bool enabled = true) {
            _enabled = enabled;
            _adapter = new NarrationAdapter();
            _llm = new OllamaAdapter(model: "qwen3:8b");
        }

        /// <summary>
        /// Generate a turn synopsis based on what happened.
        /// Call this at the end of all AI turns, before player's turn.
        /// </summary>
        public async Task<string> GenerateTurnSynopsis(int turn, List<TurnEvent> events) {
            if (!Enabled) return null;

            // If no events, generate a brief status update every 5 turns
            if (events.Count == 0) {
                if (turn % 5 != 0) return null; // Only narrate every 5 turns if quiet
                _ = GenerateAndQueueAudio("A quiet turn, my liege. The empires continue their slow march of progress.");
                return "quiet turn";
            }

            // Build a concise summary of events
            var eventSummary = SummarizeEvents(events);
            
            // Generate narrator script via LLM
            var prompt = BuildNarratorPrompt(turn, eventSummary);
            var response = await _llm.Generate(prompt, temperature: 0.8f, systemMessage: "You are Higgins, a British butler narrating events. Output only the narration text, no JSON or formatting.");

            if (!response.Success) {
                log.Warning("Failed to generate narration script: {Error}", response.Error);
                return null;
            }

            var script = CleanScript(response.Text);
            log.Information("Narration script: {Script}", script);

            // Generate audio in background
            _ = GenerateAndQueueAudio(script);

            return script;
        }

        /// <summary>
        /// Quick narration for simple events (no LLM, just template).
        /// </summary>
        public async Task NarrateSimple(string text) {
            if (!Enabled) return;
            await GenerateAndQueueAudio(text);
        }

        private string SummarizeEvents(List<TurnEvent> events) {
            var lines = new List<string>();
            
            var byType = events.GroupBy(e => e.Type);
            foreach (var group in byType) {
                switch (group.Key) {
                    case TurnEventType.CityFounded:
                        var cities = group.Select(e => $"{e.Civilization} founded {e.Details}");
                        lines.Add($"Cities founded: {string.Join(", ", cities)}");
                        break;
                    case TurnEventType.UnitMoved:
                        var movers = group.GroupBy(e => e.Civilization)
                            .Select(g => $"{g.Key}: {g.Count()} units moved");
                        lines.Add($"Movement: {string.Join(", ", movers)}");
                        break;
                    case TurnEventType.Combat:
                        foreach (var e in group) {
                            lines.Add($"Combat: {e.Details}");
                        }
                        break;
                    case TurnEventType.TechResearched:
                        foreach (var e in group) {
                            lines.Add($"{e.Civilization} researched {e.Details}");
                        }
                        break;
                    case TurnEventType.DiplomaticContact:
                        foreach (var e in group) {
                            lines.Add($"Diplomatic: {e.Details}");
                        }
                        break;
                }
            }

            return string.Join("\n", lines);
        }

        private string BuildNarratorPrompt(int turn, string eventSummary) {
            return $@"You are Higgins, a distinguished British butler narrating a game of Civilization.
Your tone is dry, witty, and slightly sardonic — like a gentleman's gentleman observing the follies of empire.

Turn {turn} has concluded. Here's what happened:
{eventSummary}

Write a brief narration (2-3 sentences, under 50 words) summarizing the turn's events.
Be concise but entertaining. Reference specific civilizations and events.
Do NOT use quotation marks or say 'Here is' — just speak directly as the narrator.

Narration:";
        }

        private string CleanScript(string raw) {
            // Remove any LLM artifacts
            var clean = raw.Trim();
            
            // Try to parse as JSON if it looks like JSON
            if (clean.StartsWith("{")) {
                try {
                    using var doc = System.Text.Json.JsonDocument.Parse(clean);
                    if (doc.RootElement.TryGetProperty("narration", out var narrationElement)) {
                        clean = narrationElement.GetString() ?? clean;
                    }
                } catch {
                    // Not valid JSON, continue with raw text
                }
            }
            
            // Remove quotes if wrapped
            if (clean.StartsWith("\"") && clean.EndsWith("\"")) {
                clean = clean.Substring(1, clean.Length - 2);
            }
            
            // Remove "Narration:" prefix if present
            if (clean.StartsWith("Narration:", StringComparison.OrdinalIgnoreCase)) {
                clean = clean.Substring(10).Trim();
            }

            return clean;
        }

        private async Task GenerateAndQueueAudio(string text) {
            try {
                var audioPath = await _adapter.GenerateSpeech(text);
                if (audioPath != null) {
                    lock (_audioQueue) {
                        _audioQueue.Enqueue(audioPath);
                    }
                    
                    // Notify that audio is ready
                    NarrationReady?.Invoke(this, audioPath);
                }
            }
            catch (Exception ex) {
                log.Error(ex, "Failed to generate narration audio");
            }
        }

        /// <summary>
        /// Get next queued audio path, or null if none.
        /// </summary>
        public string DequeueAudio() {
            lock (_audioQueue) {
                return _audioQueue.Count > 0 ? _audioQueue.Dequeue() : null;
            }
        }

        /// <summary>
        /// Check if narration audio is ready.
        /// </summary>
        public bool HasPendingAudio => _audioQueue.Count > 0;

        /// <summary>
        /// Event fired when narration audio is ready to play.
        /// </summary>
        public event EventHandler<string> NarrationReady;

        /// <summary>
        /// Initialize the narration system (train voice if needed).
        /// </summary>
        public async Task Initialize() {
            var available = await _adapter.IsAvailable();
            if (!available) {
                log.Warning("Narration API not available at startup");
                Enabled = false;
                return;
            }

            log.Information("Narration system initialized");
        }
    }

    /// <summary>
    /// Event that occurred during a turn.
    /// </summary>
    public class TurnEvent {
        public TurnEventType Type { get; set; }
        public string Civilization { get; set; }
        public string Details { get; set; }
        public int Turn { get; set; }
    }

    public enum TurnEventType {
        CityFounded,
        UnitMoved,
        Combat,
        TechResearched,
        DiplomaticContact,
        Wonder,
        Other
    }
}
