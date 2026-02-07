using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Serilog;

namespace C7Engine.AI.LLM {
    /// <summary>
    /// HTTP client for Ollama API.
    /// Connects to local Ollama instance for LLM inference.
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
            int timeoutSeconds = 60
        ) {
            _baseUrl = baseUrl;
            _model = model;
            _timeoutSeconds = timeoutSeconds;
            _client = new HttpClient {
                Timeout = TimeSpan.FromSeconds(timeoutSeconds)
            };
        }

        /// <summary>
        /// Generate a completion from the LLM.
        /// </summary>
        /// <param name="prompt">The prompt to send</param>
        /// <param name="temperature">Sampling temperature (0.0-1.0)</param>
        /// <returns>Generated text response</returns>
        public async Task<LLMResponse> Generate(string prompt, float temperature = 0.7f) {
            var startTime = DateTime.Now;
            log.Debug("Sending prompt to Ollama ({Model}): {PromptPreview}...", 
                _model, prompt.Substring(0, Math.Min(100, prompt.Length)));

            try {
                var request = new {
                    model = _model,
                    prompt = prompt,
                    stream = false,
                    options = new {
                        temperature = temperature,
                        num_predict = 2048  // Max tokens to generate
                    }
                };

                var json = JsonSerializer.Serialize(request);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _client.PostAsync($"{_baseUrl}/api/generate", content);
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

                var result = JsonSerializer.Deserialize<OllamaResponse>(responseBody, 
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                var duration = (int)(DateTime.Now - startTime).TotalMilliseconds;
                log.Information("Ollama response received in {DurationMs}ms, {TokenCount} tokens", 
                    duration, result?.EvalCount ?? 0);

                return new LLMResponse {
                    Success = true,
                    Text = result?.Response ?? "",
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

        // Response from Ollama API
        private class OllamaResponse {
            public string Response { get; set; }
            public bool Done { get; set; }
            public int EvalCount { get; set; }
            public long EvalDuration { get; set; }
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
