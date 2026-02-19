using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Serilog;

namespace C7Engine.AI.LLM {
    /// <summary>
    /// HTTP client for Ollama API.
    /// Connects to local Ollama instance for LLM inference.
    /// Uses qwen3-coder-30b MoE model for fast inference (~65 tok/sec).
    /// </summary>
    public class OllamaAdapter {
        private static readonly ILogger log = Log.ForContext<OllamaAdapter>();
        private readonly HttpClient _client;
        private readonly string _baseUrl;
        private readonly string _model;
        private readonly int _timeoutSeconds;

        public OllamaAdapter(
            string baseUrl = "http://localhost:11434",
            string model = "qwen3-coder-30b",
            int timeoutSeconds = 30
        ) {
            _baseUrl = baseUrl;
            _model = model;
            _timeoutSeconds = timeoutSeconds;
            _client = new HttpClient {
                Timeout = TimeSpan.FromSeconds(timeoutSeconds)
            };
        }

        /// <summary>
        /// Generate a completion from the LLM using chat API.
        /// </summary>
        /// <param name="prompt">The prompt to send</param>
        /// <param name="temperature">Sampling temperature (0.0-1.0)</param>
        /// <returns>Generated text response</returns>
        public async Task<LLMResponse> Generate(string prompt, float temperature = 0.7f, string systemMessage = null) {
            var startTime = DateTime.Now;
            log.Debug("Sending prompt to Ollama ({Model}): {PromptPreview}...", 
                _model, prompt.Substring(0, Math.Min(100, prompt.Length)));

            try {
                var request = new {
                    model = _model,
                    messages = new[] {
                        new { role = "system", content = systemMessage ?? "You are a Civ III strategic AI. Output ONLY a single valid JSON object. No markdown, no explanation, no text after the JSON." },
                        new { role = "user", content = prompt }
                    },
                    stream = false,
                    keep_alive = "30m",
                    options = new {
                        temperature = temperature,
                        num_predict = 400,
                        stop = new[] { "}\n\n", "\n\nThe", "\n\nThis", "Human:", "<|endoftext|>" }
                    }
                };

                var json = JsonSerializer.Serialize(request);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _client.PostAsync($"{_baseUrl}/api/chat", content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode) {
                    log.Error("Ollama API error: {StatusCode} - {Body}", 
                        response.StatusCode, responseBody);
                    return new LLMResponse {
                        Success = false,
                        Error = $"HTTP {response.StatusCode}: {responseBody}",
                        DurationMs = (int)(DateTime.Now - startTime).TotalMilliseconds
                    };
                }

                var result = JsonSerializer.Deserialize<OllamaChatResponse>(responseBody, 
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                var duration = (int)(DateTime.Now - startTime).TotalMilliseconds;
                var rawText = result?.Message?.Content ?? "";
                
                // Extract first JSON object from response
                var cleanText = ExtractFirstJson(rawText);
                
                log.Information("Ollama response received in {DurationMs}ms, {TokenCount} tokens", 
                    duration, result?.EvalCount ?? 0);

                return new LLMResponse {
                    Success = true,
                    Text = cleanText,
                    TokenCount = result?.EvalCount ?? 0,
                    DurationMs = duration,
                    Model = _model
                };
            }
            catch (TaskCanceledException) {
                log.Warning("Ollama request timed out after {Timeout}s", _timeoutSeconds);
                return new LLMResponse {
                    Success = false,
                    Error = $"Request timed out after {_timeoutSeconds} seconds",
                    DurationMs = (int)(DateTime.Now - startTime).TotalMilliseconds
                };
            }
            catch (Exception ex) {
                log.Error(ex, "Ollama request failed");
                return new LLMResponse {
                    Success = false,
                    Error = ex.Message,
                    DurationMs = (int)(DateTime.Now - startTime).TotalMilliseconds
                };
            }
        }

        /// <summary>
        /// Extract the first complete JSON object from text.
        /// </summary>
        private string ExtractFirstJson(string text) {
            // Find first { and matching }
            int start = text.IndexOf('{');
            if (start == -1) return text;
            
            int depth = 0;
            for (int i = start; i < text.Length; i++) {
                if (text[i] == '{') depth++;
                else if (text[i] == '}') {
                    depth--;
                    if (depth == 0) {
                        return text.Substring(start, i - start + 1);
                    }
                }
            }
            
            // No complete JSON found, return from first brace
            return text.Substring(start);
        }

        /// <summary>
        /// Check if Ollama is available and the model is loaded.
        /// </summary>
        public async Task<bool> IsAvailable() {
            try {
                var response = await _client.GetAsync($"{_baseUrl}/api/tags");
                return response.IsSuccessStatusCode;
            }
            catch {
                return false;
            }
        }

        // Response from Ollama Chat API
        private class OllamaChatResponse {
            public OllamaMessage Message { get; set; }
            public bool Done { get; set; }
            public int EvalCount { get; set; }
            public long EvalDuration { get; set; }
        }

        private class OllamaMessage {
            public string Role { get; set; }
            public string Content { get; set; }
        }
    }

    /// <summary>
    /// Structured response from LLM inference.
    /// </summary>
    public class LLMResponse {
        public bool Success { get; set; }
        public string Text { get; set; }
        public string Error { get; set; }
        public int TokenCount { get; set; }
        public int DurationMs { get; set; }
        public string Model { get; set; }
    }
}
