using System;
using System.Linq;
using System.Threading.Tasks;
using C7GameData;
using C7GameData.Save;
using C7Engine.AI.LLM;
using Serilog;

namespace C7Engine;

public class CreateGameParams {
    private static readonly ILogger log = Log.ForContext<CreateGameParams>();
    
    public string LuaRulesDir;
    public string DefaultBicPath;
    public bool EnableLLMAI = false;
    public string LLMPersonality = "balanced";
    public string LLMModel = "qwen3:8b";

    public Func<string, string> GetPediaIconsPath = s => s;

    public CreateGameParams(string LuaRulesDir, string DefaultBicPath) {
        this.LuaRulesDir = LuaRulesDir;
        this.DefaultBicPath = DefaultBicPath;
    }
}

public class CreateGame {
    private static readonly ILogger log = Log.ForContext<CreateGame>();
    
    public static async Task<Player> createGame(string loadFilePath, CreateGameParams options) {
        SaveGame save = SaveManager.LoadSave(loadFilePath, options.DefaultBicPath, options.GetPediaIconsPath);
        return await createGame(save, options);
    }

    public static async Task<Player> createGame(SaveGame save, CreateGameParams options) {
        GameData gameData = save.ToGameData(options.LuaRulesDir);

        EngineStorage.gameData = gameData;
        EngineStorage.gameData.onGameCreation();

        Player humanPlayer = gameData.players.Any(p => p.isHuman) switch {
            true => gameData.players.Find(p => p.isHuman),
            false => throw new Exception($"The provided save does not contain a human player"),
        };

        // Bootstrap and enable LLM AI if configured
        if (options.EnableLLMAI) {
            log.Information("LLM AI enabled, bootstrapping Ollama...");
            
            var bootstrapResult = await OllamaBootstrap.EnsureReady(
                model: options.LLMModel
            );

            if (bootstrapResult.Success) {
                LLMPlayerAI.EnableForAllAI(options.LLMPersonality);
                log.Information("LLM AI ready with personality: {Personality}", options.LLMPersonality);
                // Initialize narration system
                await NarrationManager.Instance.Initialize();
                // Test narration on startup
                await NarrationManager.Instance.NarrateSimple("Greetings, my liege. The game has begun.");
            } else {
                log.Error("LLM AI bootstrap failed: {Error}", bootstrapResult.Error);
                log.Warning("Falling back to standard AI.");
                // Don't enable LLM AI, will use standard AI
            }
        }

        EngineStorage.uiControllerID = humanPlayer.id;
        TurnHandling.OnBeginTurn();
        await TurnHandling.AdvanceTurn();

        return humanPlayer;
    }
}
