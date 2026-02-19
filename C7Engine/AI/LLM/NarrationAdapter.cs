using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Serilog;

namespace C7Engine.AI.LLM {
    /// <summary>
    /// Generates speech using Chatterbox-Turbo TTS via HTTP API.
    /// Connects to local Chatterbox server on port 5114.
    /// </summary>
    public class NarrationAdapter {
        private static readonly ILogger log = Log.ForContext<NarrationAdapter>();
        private readonly HttpClient _client;
        private readonly string _baseUrl;
        private readonly string _voice;
        private readonly int _timeoutSeconds;

        public NarrationAdapter(
            string baseUrl = "http://localhost:5114",
            string voice = "higgins",
            int timeoutSeconds = 180
        ) {
            _baseUrl = baseUrl;
            _voice = voice;
            _timeoutSeconds = timeoutSeconds;
            _client = new HttpClient {
                Timeout = TimeSpan.FromSeconds(timeoutSeconds)
            };
        }

        /// <summary>
        /// Generate speech from text using the configured voice.
        /// Returns path to generated audio file, or null on failure.
        /// </summary>
        public async Task<string> GenerateSpeech(string text, string outputPath = null) {
            var startTime = DateTime.Now;
            log.Debug("Generating narration: {TextPreview}...", 
                text.Substring(0, Math.Min(50, text.Length)));

            try {
                if (string.IsNullOrEmpty(outputPath)) {
                    outputPath = Path.Combine(
                        Path.GetTempPath(), 
                        $"narration_{DateTime.Now:yyyyMMdd_HHmmss}.wav"
                    );
                }

                var request = new {
                    text = text,
                    voice = _voice
                };

                var json = JsonSerializer.Serialize(request);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _client.PostAsync($"{_baseUrl}/tts", content);
                
                if (!response.IsSuccessStatusCode) {
                    var errorBody = await response.Content.ReadAsStringAsync();
                    log.Error("Chatterbox TTS error: {StatusCode} - {Body}", 
                        response.StatusCode, errorBody);
                    return null;
                }

                // Save the audio response
                var audioBytes = await response.Content.ReadAsByteArrayAsync();
                await File.WriteAllBytesAsync(outputPath, audioBytes);

                var elapsed = (DateTime.Now - startTime).TotalSeconds;
                log.Information("Narration generated in {Elapsed:F1}s: {Path}", elapsed, outputPath);
                
                return outputPath;
            } catch (TaskCanceledException) {
                log.Warning("Narration generation timed out after {Timeout}s", _timeoutSeconds);
                return null;
            } catch (Exception ex) {
                log.Error(ex, "Failed to generate narration");
                return null;
            }
        }

        /// <summary>
        /// Check if the TTS service is available.
        /// </summary>
        public async Task<bool> IsAvailable() {
            try {
                var response = await _client.GetAsync($"{_baseUrl}/health");
                return response.IsSuccessStatusCode;
            } catch {
                return false;
            }
        }
    }
}
