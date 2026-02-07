using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Serilog;

namespace C7Engine.AI.LLM {
    /// <summary>
    /// Bootstraps Ollama - ensures it's running and the model is loaded.
    /// </summary>
    public class OllamaBootstrap {
        private static readonly ILogger log = Log.ForContext<OllamaBootstrap>();
        private static readonly HttpClient _client = new HttpClient { 
            Timeout = TimeSpan.FromSeconds(10) 
        };
        
        private const string DEFAULT_URL = "http://localhost:11434";
        private const string DEFAULT_MODEL = "qwen3-coder-30b";

        /// <summary>
        /// Ensure Ollama is running and the model is available.
        /// Returns true if ready, false if failed.
        /// </summary>
        public static async Task<BootstrapResult> EnsureReady(
            string baseUrl = DEFAULT_URL, 
            string model = DEFAULT_MODEL
        ) {
            log.Information("Bootstrapping Ollama at {Url} with model {Model}...", baseUrl, model);

            // Step 1: Check if Ollama is responding
            if (!await IsOllamaRunning(baseUrl)) {
                log.Warning("Ollama not responding, attempting to start...");
                
                if (!TryStartOllama()) {
                    return new BootstrapResult {
                        Success = false,
                        Error = "Failed to start Ollama. Please run 'ollama serve' manually."
                    };
                }

                // Wait for Ollama to be ready
                for (int i = 0; i < 10; i++) {
                    await Task.Delay(1000);
                    if (await IsOllamaRunning(baseUrl)) break;
                }

                if (!await IsOllamaRunning(baseUrl)) {
                    return new BootstrapResult {
                        Success = false,
                        Error = "Ollama started but not responding after 10 seconds."
                    };
                }
            }

            log.Information("Ollama is running.");

            // Step 2: Check if model is available
            var modelStatus = await CheckModel(baseUrl, model);
            if (!modelStatus.Available) {
                return new BootstrapResult {
                    Success = false,
                    Error = $"Model '{model}' not found. Run 'ollama pull {model}' first.\nAvailable models: {modelStatus.AvailableModels}"
                };
            }

            // Step 3: Warm up the model (optional - loads it into memory)
            log.Information("Model {Model} is available. Warming up...", model);
            var warmupResult = await WarmupModel(baseUrl, model);
            
            if (!warmupResult) {
                log.Warning("Model warmup failed, but continuing anyway.");
            }

            log.Information("Ollama bootstrap complete. Ready for LLM AI.");
            return new BootstrapResult {
                Success = true,
                Model = model,
                BaseUrl = baseUrl
            };
        }

        private static async Task<bool> IsOllamaRunning(string baseUrl) {
            try {
                var response = await _client.GetAsync($"{baseUrl}/api/tags");
                return response.IsSuccessStatusCode;
            } catch {
                return false;
            }
        }

        private static bool TryStartOllama() {
            try {
                var startInfo = new ProcessStartInfo {
                    FileName = "ollama",
                    Arguments = "serve",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                var process = Process.Start(startInfo);
                if (process == null) {
                    log.Error("Failed to start Ollama process.");
                    return false;
                }

                log.Information("Started Ollama serve (PID: {Pid})", process.Id);
                return true;
            } catch (Exception ex) {
                log.Error(ex, "Exception starting Ollama");
                return false;
            }
        }

        private static async Task<(bool Available, string AvailableModels)> CheckModel(string baseUrl, string model) {
            try {
                var response = await _client.GetAsync($"{baseUrl}/api/tags");
                if (!response.IsSuccessStatusCode) {
                    return (false, "(failed to list models)");
                }

                var json = await response.Content.ReadAsStringAsync();
                var doc = JsonDocument.Parse(json);
                
                var models = new System.Collections.Generic.List<string>();
                if (doc.RootElement.TryGetProperty("models", out var modelsArray)) {
                    foreach (var m in modelsArray.EnumerateArray()) {
                        if (m.TryGetProperty("name", out var name)) {
                            var modelName = name.GetString();
                            models.Add(modelName);
                            
                            // Check if this is our target model (exact or prefix match)
                            if (modelName == model || modelName.StartsWith(model + ":")) {
                                return (true, string.Join(", ", models));
                            }
                        }
                    }
                }

                return (false, string.Join(", ", models));
            } catch (Exception ex) {
                log.Warning(ex, "Failed to check model availability");
                return (false, "(error checking models)");
            }
        }

        private static async Task<bool> WarmupModel(string baseUrl, string model) {
            try {
                var request = new {
                    model = model,
                    prompt = "Hello",
                    stream = false,
                    options = new { num_predict = 1 }
                };

                var json = JsonSerializer.Serialize(request);
                var content = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json");

                // Increase timeout for warmup (model loading can take a while)
                using var warmupClient = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
                var response = await warmupClient.PostAsync($"{baseUrl}/api/generate", content);
                
                return response.IsSuccessStatusCode;
            } catch (Exception ex) {
                log.Warning(ex, "Model warmup failed");
                return false;
            }
        }
    }

    public class BootstrapResult {
        public bool Success { get; set; }
        public string Error { get; set; }
        public string Model { get; set; }
        public string BaseUrl { get; set; }
    }
}
