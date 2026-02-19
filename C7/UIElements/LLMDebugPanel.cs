using Godot;
using System;
using C7Engine.AI.LLM;
using Serilog;

/// <summary>
/// Debug panel showing LLM AI activity.
/// Toggle with F12 or backtick (~).
/// </summary>
public partial class LLMDebugPanel : Control {
    private static readonly ILogger log = Log.ForContext<LLMDebugPanel>();
    
    private Panel _panel;
    private VBoxContainer _content;
    private Label _headerLabel;
    private Label _statusLabel;
    private RichTextLabel _promptLabel;
    private RichTextLabel _responseLabel;
    private RichTextLabel _actionsLabel;
    private ScrollContainer _scrollContainer;
    
    private const int PANEL_WIDTH = 450;
    private const int PANEL_HEIGHT = 500;
    private const float UPDATE_INTERVAL = 0.5f;
    private float _updateTimer = 0;

    public override void _Ready() {
        // Size this control to match panel
        Size = new Vector2(PANEL_WIDTH, PANEL_HEIGHT);
        MouseFilter = MouseFilterEnum.Stop;  // Capture mouse events
        
        // Create semi-transparent background panel
        _panel = new Panel();
        _panel.Size = new Vector2(PANEL_WIDTH, PANEL_HEIGHT);
        _panel.MouseFilter = MouseFilterEnum.Stop;  // Capture mouse events
        
        // Semi-transparent dark theme
        var style = new StyleBoxFlat();
        style.BgColor = new Color(0.1f, 0.1f, 0.15f, 0.85f);
        style.BorderColor = new Color(0.3f, 0.5f, 0.8f, 1.0f);
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(5);
        _panel.AddThemeStyleboxOverride("panel", style);
        AddChild(_panel);

        // Scroll container for content
        _scrollContainer = new ScrollContainer();
        _scrollContainer.Position = new Vector2(10, 10);
        _scrollContainer.Size = new Vector2(PANEL_WIDTH - 20, PANEL_HEIGHT - 20);
        _scrollContainer.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        _scrollContainer.VerticalScrollMode = ScrollContainer.ScrollMode.Auto;
        _scrollContainer.MouseFilter = MouseFilterEnum.Stop;
        _panel.AddChild(_scrollContainer);

        // Vertical layout for content
        _content = new VBoxContainer();
        _content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _content.SizeFlagsVertical = SizeFlags.ExpandFill;
        _content.CustomMinimumSize = new Vector2(PANEL_WIDTH - 40, 0);
        _scrollContainer.AddChild(_content);

        // Header
        _headerLabel = new Label();
        _headerLabel.Text = "🤖 LLM AI Debug";
        _headerLabel.AddThemeColorOverride("font_color", new Color(0.4f, 0.8f, 1.0f));
        _headerLabel.AddThemeFontSizeOverride("font_size", 18);
        _content.AddChild(_headerLabel);

        AddSeparator();

        // Status line
        _statusLabel = new Label();
        _statusLabel.Text = "Status: Idle";
        _statusLabel.AddThemeColorOverride("font_color", new Color(0.8f, 0.8f, 0.8f));
        _content.AddChild(_statusLabel);

        AddSeparator();

        // Last Prompt section
        AddSectionHeader("📝 Last Prompt");
        _promptLabel = CreateRichTextLabel(100);
        _content.AddChild(_promptLabel);

        AddSeparator();

        // Last Response section
        AddSectionHeader("💬 Last Response");
        _responseLabel = CreateRichTextLabel(120);
        _content.AddChild(_responseLabel);

        AddSeparator();

        // Actions section
        AddSectionHeader("⚡ Actions This Turn");
        _actionsLabel = CreateRichTextLabel(80);
        _content.AddChild(_actionsLabel);

        // Start hidden
        Visible = LLMDebugState.Instance.ShowPanel;
    }

    private void AddSeparator() {
        var sep = new HSeparator();
        sep.AddThemeConstantOverride("separation", 10);
        _content.AddChild(sep);
    }

    private void AddSectionHeader(string text) {
        var header = new Label();
        header.Text = text;
        header.AddThemeColorOverride("font_color", new Color(0.6f, 0.9f, 0.6f));
        header.AddThemeFontSizeOverride("font_size", 14);
        _content.AddChild(header);
    }

    private RichTextLabel CreateRichTextLabel(int minHeight) {
        var label = new RichTextLabel();
        label.BbcodeEnabled = true;
        label.FitContent = true;
        label.CustomMinimumSize = new Vector2(PANEL_WIDTH - 40, minHeight);
        label.ScrollActive = false;  // Let parent ScrollContainer handle scrolling
        label.MouseFilter = MouseFilterEnum.Pass;  // Pass mouse events to scroll container
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.AddThemeColorOverride("default_color", new Color(0.9f, 0.9f, 0.9f));
        label.AddThemeFontSizeOverride("normal_font_size", 11);
        return label;
    }

    public override void _Process(double delta) {
        // Handle toggle key
        if (Input.IsActionJustPressed("toggle_llm_debug") || 
            Input.IsKeyPressed(Key.F12) && Input.IsActionJustPressed("ui_focus_next") == false) {
            // Simple F12 toggle since we might not have the action defined
        }

        // Check for F12 or backtick
        if (Input.IsPhysicalKeyPressed(Key.F12)) {
            if (!_wasF12Pressed) {
                TogglePanel();
                _wasF12Pressed = true;
            }
        } else {
            _wasF12Pressed = false;
        }

        if (Input.IsPhysicalKeyPressed(Key.Quoteleft)) {
            if (!_wasBacktickPressed) {
                TogglePanel();
                _wasBacktickPressed = true;
            }
        } else {
            _wasBacktickPressed = false;
        }

        // Update content periodically
        if (Visible) {
            // Keep panel in top-right corner
            var viewportSize = GetViewportRect().Size;
            Position = new Vector2(viewportSize.X - PANEL_WIDTH - 10, 10);
            
            _updateTimer += (float)delta;
            if (_updateTimer >= UPDATE_INTERVAL) {
                _updateTimer = 0;
                UpdateContent();
            }
        }
    }

    public override void _Input(InputEvent @event) {
        if (!Visible) return;
        
        // Ctrl+Scroll to scroll the debug panel
        if (@event is InputEventMouseButton mouseButton && 
            Input.IsKeyPressed(Key.Ctrl)) {
            
            if (mouseButton.ButtonIndex == MouseButton.WheelUp) {
                _scrollContainer.ScrollVertical -= 50;
                GetViewport().SetInputAsHandled();
            }
            else if (mouseButton.ButtonIndex == MouseButton.WheelDown) {
                _scrollContainer.ScrollVertical += 50;
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private bool _wasF12Pressed = false;
    private bool _wasBacktickPressed = false;

    private void TogglePanel() {
        LLMDebugState.Instance.TogglePanel();
        Visible = LLMDebugState.Instance.ShowPanel;
        log.Debug("LLM Debug Panel: {State}", Visible ? "Shown" : "Hidden");
    }

    private void UpdateContent() {
        var state = LLMDebugState.Instance;

        // Update status
        if (state.LastError != null && state.LastError.Length > 0) {
            _statusLabel.Text = $"❌ Error: {state.LastError}";
            _statusLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.4f, 0.4f));
        } else if (state.LastDurationMs > 0) {
            _statusLabel.Text = $"✅ Turn {state.CurrentTurn} | {state.CurrentCiv} | {state.LastDurationMs}ms | {state.TotalTokensUsed} tokens";
            _statusLabel.AddThemeColorOverride("font_color", new Color(0.6f, 1.0f, 0.6f));
        } else {
            _statusLabel.Text = "⏳ Waiting for LLM activity...";
            _statusLabel.AddThemeColorOverride("font_color", new Color(0.8f, 0.8f, 0.8f));
        }

        // Update prompt (truncated)
        if (!string.IsNullOrEmpty(state.LastPrompt)) {
            var truncatedPrompt = state.LastPrompt.Length > 500 
                ? state.LastPrompt.Substring(0, 500) + "..." 
                : state.LastPrompt;
            _promptLabel.Text = $"[code]{EscapeBBCode(truncatedPrompt)}[/code]";
        } else {
            _promptLabel.Text = "[i]No prompt yet[/i]";
        }

        // Update response
        if (state.LastDecision != null) {
            var decision = state.LastDecision;
            var responseText = $"[b]Reasoning:[/b] {EscapeBBCode(decision.Reasoning ?? "")}\n\n";
            
            if (decision.Priorities.Count > 0) {
                responseText += "[b]Priorities:[/b]\n";
                foreach (var p in decision.Priorities) {
                    responseText += $"  • {p.Key}: {p.Value.Weight} ({EscapeBBCode(p.Value.Note ?? "")})\n";
                }
            }

            if (!string.IsNullOrEmpty(decision.RecommendedTech)) {
                responseText += $"\n[b]Recommended Tech:[/b] {decision.RecommendedTech}";
            }

            _responseLabel.Text = responseText;
        } else if (!string.IsNullOrEmpty(state.LastResponse)) {
            var truncatedResponse = state.LastResponse.Length > 400 
                ? state.LastResponse.Substring(0, 400) + "..." 
                : state.LastResponse;
            _responseLabel.Text = $"[code]{EscapeBBCode(truncatedResponse)}[/code]";
        } else {
            _responseLabel.Text = "[i]No response yet[/i]";
        }

        // Update actions
        if (state.ActionsThisTurn.Count > 0) {
            var actionsText = "";
            foreach (var action in state.ActionsThisTurn) {
                actionsText += $"• {EscapeBBCode(action)}\n";
            }
            _actionsLabel.Text = actionsText;
        } else {
            _actionsLabel.Text = "[i]No actions this turn[/i]";
        }
    }

    private string EscapeBBCode(string text) {
        if (string.IsNullOrEmpty(text)) return "";
        return text
            .Replace("[", "[ ")
            .Replace("]", " ]");
    }
}
