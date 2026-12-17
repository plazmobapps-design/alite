namespace Alite;

/// <summary>Everything a conversation can read or change. World is null for docked (bar) conversations in tests.</summary>
public sealed class DialogueContext
{
    public CommanderState Cmd { get; init; } = null!;
    public StarSystem? System { get; init; }
    public StarSystem[]? Systems { get; init; }
    public SpaceWorld? World { get; init; }
    public Random Rng { get; init; } = new();
    /// <summary>Short feedback line for the HUD banner (set by choice effects).</summary>
    public string Outcome { get; set; } = "";
    /// <summary>Set by a story scene when the commander takes the job.</summary>
    public bool AcceptedJob { get; set; }
}

public sealed class DialogueChoice
{
    public string Label { get; init; } = "";
    /// <summary>Node to go to after this choice; null ends the conversation.</summary>
    public string? Next { get; init; }
    /// <summary>Hidden entirely unless this returns true.</summary>
    public Func<DialogueContext, bool>? Visible { get; init; }
    /// <summary>Shown greyed out with the returned reason when it returns non-null.</summary>
    public Func<DialogueContext, string?>? Disabled { get; init; }
    /// <summary>Runs when chosen; may return a node id that overrides <see cref="Next"/> (e.g. success / failure).</summary>
    public Func<DialogueContext, string?>? Effect { get; init; }
    /// <summary>Ends the conversation after the effect (same as Next == null, but explicit for readability).</summary>
    public bool Ends => Next == null;
}

public sealed class DialogueNode
{
    public string Id { get; init; } = "";
    public string Speaker { get; init; } = "";
    /// <summary>Text, or a function producing it when the node is entered (for results that depend on effects).</summary>
    public string Text { get; init; } = "";
    public Func<DialogueContext, string>? TextFn { get; init; }
    public List<DialogueChoice> Choices { get; init; } = [];
}

public sealed class DialogueTree
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    /// <summary>Portrait: a bartender/host gallery key, or empty to use <see cref="Species"/>.</summary>
    public string PortraitKey { get; init; } = "";
    public string Species { get; init; } = "Human Colonist";
    public int PortraitVariant { get; init; }
    public string Start { get; init; } = "start";
    public Dictionary<string, DialogueNode> Nodes { get; } = new();

    public DialogueNode Add(string id, string speaker, string text, params DialogueChoice[] choices)
    {
        var n = new DialogueNode { Id = id, Speaker = speaker, Text = text, Choices = [.. choices] };
        Nodes[id] = n;
        return n;
    }

    public DialogueNode Add(string id, string speaker, Func<DialogueContext, string> text, params DialogueChoice[] choices)
    {
        var n = new DialogueNode { Id = id, Speaker = speaker, TextFn = text, Choices = [.. choices] };
        Nodes[id] = n;
        return n;
    }

    public static DialogueChoice Go(string label, string? next, Func<DialogueContext, string?>? effect = null,
        Func<DialogueContext, bool>? visible = null, Func<DialogueContext, string?>? disabled = null) =>
        new() { Label = label, Next = next, Effect = effect, Visible = visible, Disabled = disabled };

    public static DialogueChoice End(string label, Func<DialogueContext, string?>? effect = null,
        Func<DialogueContext, bool>? visible = null, Func<DialogueContext, string?>? disabled = null) =>
        new() { Label = label, Next = null, Effect = effect, Visible = visible, Disabled = disabled };
}

/// <summary>A running conversation: current node, visible choices and a short transcript.</summary>
public sealed class DialogueSession
{
    public DialogueTree Tree { get; }
    public DialogueContext Ctx { get; }
    public DialogueNode Current { get; private set; }
    public string CurrentText { get; private set; } = "";
    public bool Ended { get; private set; }
    /// <summary>What the commander said last (shown above the reply).</summary>
    public string LastPlayerLine { get; private set; } = "";
    public int Steps { get; private set; }

    public DialogueSession(DialogueTree tree, DialogueContext ctx)
    {
        Tree = tree;
        Ctx = ctx;
        Current = tree.Nodes[tree.Start];
        Enter(Current);
    }

    private void Enter(DialogueNode node)
    {
        Current = node;
        CurrentText = node.TextFn != null ? node.TextFn(Ctx) : node.Text;
    }

    public List<DialogueChoice> VisibleChoices() =>
        Ended ? [] : Current.Choices.Where(c => c.Visible == null || c.Visible(Ctx)).ToList();

    public string? DisabledReason(DialogueChoice c) => c.Disabled?.Invoke(Ctx);

    /// <summary>Picks a visible choice by index. Returns false when the index is invalid or the choice is disabled.</summary>
    public bool Choose(int index)
    {
        var vis = VisibleChoices();
        if (index < 0 || index >= vis.Count) return false;
        var c = vis[index];
        if (DisabledReason(c) != null) return false;
        LastPlayerLine = c.Label;
        Steps++;
        string? next = c.Effect?.Invoke(Ctx) ?? c.Next;
        if (next == null || !Tree.Nodes.TryGetValue(next, out var node))
        {
            Ended = true;
            return true;
        }
        Enter(node);   // a node without choices is a closing line: the UI shows it and offers "continue" (Close)
        return true;
    }

    /// <summary>Ends a terminal node (one without choices).</summary>
    public void Close() => Ended = true;
}

/// <summary>Per-commander conversation memory helpers (persisted in <see cref="CommanderState.DialogueMemory"/>).</summary>
public static class DialogueMemory
{
    public static int Recall(CommanderState cmd, string key) => cmd.DialogueMemory.TryGetValue(key, out int v) ? v : 0;
    public static void Remember(CommanderState cmd, string key, int value) => cmd.DialogueMemory[key] = value;
    public static int Bump(CommanderState cmd, string key, int by = 1)
    {
        int v = Recall(cmd, key) + by;
        cmd.DialogueMemory[key] = v;
        return v;
    }
    public static bool Has(CommanderState cmd, string key) => Recall(cmd, key) > 0;

    // Galaxy-wide favours earned in the bar and spent in space hails
    public const string PirateCode = "favour:pirate_code";      // uses left
    public const string Scrambler = "favour:scrambler";         // uses left
    public const string PatrolPass = "favour:patrol_pass";      // uses left
}
