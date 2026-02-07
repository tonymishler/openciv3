# OpenCiv3 LLM AI Hack

## Current Status

| Component | Status |
|-----------|--------|
| Project cloned | ✅ On Framework + Mac |
| Build system | ✅ dotnet build working |
| Godot .NET | ✅ godot-mono installed |
| GameStateSerializer | ✅ Done - Serializes game state to JSON |
| OllamaAdapter | ✅ Done - HTTP client for Ollama API |
| LLMStrategicAdvisor | ✅ Done - Prompts LLM, parses decisions |
| LLMPlayerAI | ✅ Done - Drop-in AI replacement |
| LLMLogger | ✅ Done - Full logging to logs/llm_ai_*.log |
| LLMDebugPanel | ✅ Done - F12/` toggleable UI overlay |
| Personality System | 🔲 Phase 2 |

## Architecture

```
┌─────────────────────────────────────────────────────────┐
│                    OpenCiv3 Game                         │
├─────────────────────────────────────────────────────────┤
│  PlayerAI.PlayTurn()                                     │
│       │                                                  │
│       ├── Standard AI Path (existing)                    │
│       │   └── StrategicPriorityArbitrator               │
│       │                                                  │
│       └── LLM AI Path (new) ─────────────────────────┐  │
│           │                                          │  │
│           ▼                                          │  │
│   ┌───────────────────┐    ┌───────────────────┐    │  │
│   │GameStateSerializer│───▶│   Ollama/Claude   │    │  │
│   │  (C# → JSON)      │    │   (LLM Inference) │    │  │
│   └───────────────────┘    └─────────┬─────────┘    │  │
│                                      │              │  │
│                                      ▼              │  │
│                            ┌─────────────────┐      │  │
│                            │ Decision Parser │      │  │
│                            │ (JSON → Actions)│      │  │
│                            └─────────────────┘      │  │
└─────────────────────────────────────────────────────────┘
```

## Files Created

```
C7Engine/AI/LLM/
├── GameStateSerializer.cs   ← Converts game state to JSON for LLM
├── OllamaAdapter.cs         ← HTTP client for Ollama API (localhost:11434)
├── LLMStrategicAdvisor.cs   ← Prompts LLM, parses JSON decisions
├── LLMPlayerAI.cs           ← Drop-in replacement for PlayerAI
└── LLMLogger.cs             ← Logs all LLM activity + debug state

C7/UIElements/
└── LLMDebugPanel.cs         ← Toggleable debug overlay (F12 or `)
```

## Usage

```csharp
// Enable LLM AI for all non-human players
LLMPlayerAI.EnableForAllAI("balanced");

// Or enable for a specific player with personality
LLMPlayerAI.EnableForPlayer(player, "aggressive");

// Disable
LLMPlayerAI.DisableAll();
```

**Personalities:** `aggressive`, `diplomatic`, `scientific`, `expansionist`, `balanced`

**Debug Panel:** Press F12 or backtick (`) during game to toggle the LLM debug overlay.

## Roadmap

### Phase 1: Core LLM Integration (Weekend Project)
- [ ] **OllamaAdapter.cs** - HTTP client to call local Ollama
- [ ] **LLMStrategicAdvisor.cs** - Prompts LLM, parses response
- [ ] **LLMPlayerAI.cs** - Drop-in replacement for PlayerAI
- [ ] **Config toggle** - Enable/disable LLM AI per player

**Estimated effort:** 4-6 hours

### Phase 2: Personality System
- [ ] **Personality profiles** - Aggressive, Diplomatic, Scientific, etc.
- [ ] **Civ-specific personas** - Rome is warlike, Greece is intellectual
- [ ] **Memory/grudges** - "Greece betrayed us in 500 BC"
- [ ] **Mood system** - Happy when winning, desperate when losing

**Example prompt injection:**
```
You are playing as ROME. Your personality: Aggressive, expansionist, 
proud of military might. You hold grudges and respect strength.

Current mood: CONFIDENT (3 cities, strong military)
Grudges: None yet
Allies: None
```

### Phase 3: Natural Language Diplomacy
- [ ] **Trade negotiations** - LLM generates counter-offers
- [ ] **Alliance proposals** - With reasoning
- [ ] **War declarations** - Dramatic speeches
- [ ] **Player chat** - Talk to AI civs mid-game

**Example:**
```
Player: "I'll give you 50 gold for Iron"
Rome AI: "Gold alone does not interest Rome. Add your map of the 
         northern territories, and we have a deal. Refuse, and 
         perhaps we shall take what we need."
```

### Phase 4: Narrative & Commentary
- [ ] **Turn narrator** - "The Greeks have discovered Philosophy!"
- [ ] **Battle reports** - Dramatic combat descriptions
- [ ] **Era transitions** - "Your civilization enters the Medieval Age..."
- [ ] **Advisor commentary** - Wise counsel on decisions
- [ ] **Voice synthesis** - Use Qwen3-TTS for audio narration

### Phase 5: Advanced Features
- [ ] **Alliance coordination** - AI civs discuss joint wars
- [ ] **Espionage roleplay** - Spy reports with personality
- [ ] **Historical scenarios** - "What if Rome never fell?"
- [ ] **Post-game analysis** - LLM explains what happened and why
- [ ] **Multiplayer banter** - AI trash-talks human players

---

## Implementation Details

### OllamaAdapter.cs (Phase 1)

```csharp
public class OllamaAdapter {
    private readonly HttpClient _client = new HttpClient();
    private readonly string _baseUrl = "http://localhost:11434";
    private readonly string _model = "dolphin-llama3:70b";
    
    public async Task<string> Generate(string prompt) {
        var request = new {
            model = _model,
            prompt = prompt,
            stream = false
        };
        
        var response = await _client.PostAsJsonAsync(
            $"{_baseUrl}/api/generate", request);
        var result = await response.Content.ReadFromJsonAsync<OllamaResponse>();
        return result.Response;
    }
}
```

### LLM Prompt Template

```
You are an AI playing Civilization III as {CIV_NAME}.

PERSONALITY: {PERSONALITY_DESCRIPTION}
CURRENT MOOD: {MOOD}

GAME STATE:
{GAME_STATE_JSON}

Based on the current situation, decide your strategic priorities.
Respond with JSON:
{
  "priorities": [
    {"type": "EXPANSION", "weight": 80, "reasoning": "..."},
    {"type": "MILITARY", "weight": 60, "reasoning": "..."}
  ],
  "immediate_actions": [
    {"action": "BUILD_SETTLER", "city": "Rome"},
    {"action": "MOVE_UNIT", "unit_id": 5, "target": [12, 34]}
  ],
  "diplomatic_stance": {
    "Greece": "FRIENDLY",
    "Persia": "SUSPICIOUS"
  }
}
```

### Cost Estimates (Local Ollama = FREE)

Using dolphin-llama3:70b on Framework:
- **Inference speed:** ~20 tokens/sec
- **Cost:** $0 (local hardware)
- **Per turn:** ~2-3 seconds for strategic decisions
- **Full game:** ~10-15 minutes of AI thinking time total

---

## Cool Hacks to Build

### 1. 🎭 Historical Figure Mode
Make each civ leader speak like their historical counterpart:
- Caesar quotes Latin, speaks of glory
- Cleopatra is diplomatic and cunning  
- Genghis Khan is terrifying

### 2. 🎙️ Voice-Acted Diplomacy
Hook into Qwen3-TTS on Framework:
- Each civ has a distinct voice
- Declarations of war are spoken aloud
- Trade negotiations are audio conversations

### 3. 🧠 Learning AI
Store game outcomes and let the AI learn:
- "Last game, early aggression against Greece worked"
- "Neglecting tech research led to defeat"

### 4. 📜 Chronicle Generator
After each game, generate a narrative history:
- "The Rise and Fall of the Roman Empire: A History"
- Complete with dramatic battles, betrayals, alliances

### 5. 🎮 Twitch Integration
For streaming:
- Chat votes on AI decisions
- AI responds to chat comments
- Dramatic narration of key moments

### 6. 🤖 AI vs AI Mode
Watch civilizations play against each other:
- Each with distinct personalities
- Commentary track explaining strategies
- Speed up for entertainment

### 7. 🗺️ AI Scenario Generator
Describe a scenario, AI creates the map:
- "Create a World War I scenario"
- "Make an alternate history where Rome never fell"
- Places civs, sets alliances, configures resources

---

## Quick Start (When Ready to Code)

```bash
# On Framework
cd ~/projects/openciv3

# Create the LLM adapter
touch C7Engine/AI/LLM/OllamaAdapter.cs
touch C7Engine/AI/LLM/LLMStrategicAdvisor.cs  
touch C7Engine/AI/LLM/LLMPlayerAI.cs

# Build
cd C7 && dotnet build

# Test Ollama connection
curl http://localhost:11434/api/generate \
  -d '{"model": "dolphin-llama3:70b", "prompt": "Hello", "stream": false}'

# Run game
godot-mono --path . 
```

---

## Resources

- **OpenCiv3 Repo:** https://github.com/C7-Game/Prototype
- **Ollama API:** https://github.com/ollama/ollama/blob/main/docs/api.md
- **Framework Ollama:** http://localhost:11434 (dolphin-llama3:70b ready)
- **GameStateSerializer:** `C7Engine/AI/LLM/GameStateSerializer.cs`

---

*Last updated: Feb 7, 2026*
