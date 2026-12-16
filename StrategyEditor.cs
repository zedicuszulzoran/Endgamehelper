using System;
using System.Collections.Generic;
using System.Linq;
using Hexa.NET.ImGui;
using Vector2 = System.Numerics.Vector2;

namespace AtlasGuide;

/// <summary>Lets the player change a strategy or write a new one, from the plugin's settings.</summary>
public class StrategyEditor(StrategyBook book, Action<string> message)
{
    private const int MaxLine = 200, MaxBox = 4000;
    private const float BoxLines = 5.5f;
    private Strategy _edit;
    private readonly Dictionary<string, string> _boxes = new();

    public void Draw()
    {
        foreach (var (s, i) in book.All.Select((s, i) => (s, i)))
        {
            if (i % 4 != 0) ImGui.SameLine();
            if (ImGui.Button($"{s.name}{(s.Mine ? " *" : "")}##edit{s.id}")) Open(StrategyBook.Copy(s));
        }
        if (ImGui.Button("+ New strategy")) Open(new Strategy { name = "My strategy" });
        if (_edit == null) return;

        ImGui.Separator();
        Line("Name", ref _edit.name);
        Line("Word to look for on the Atlas", ref _edit.search);
        Line("Rating", ref _edit.rating);
        Line("What it needs", ref _edit.needs);
        Line("Cost", ref _edit.cost);
        ImGui.TextUnformatted("One entry on each line:");
        _edit.setup = Box("Do once", _edit.setup);
        _edit.loop = Box("Every map", _edit.loop);
        _edit.tablets = Box("Tablets", _edit.tablets);
        _edit.atlas = Box("Atlas tree", _edit.atlas);
        _edit.sell = Box("What to sell (exact item names)", _edit.sell);
        _edit.avoid = Box("Avoid", _edit.avoid);

        if (ImGui.Button("Save")) Try(() => { book.Save(_edit); message($"Saved {_edit.name}."); _edit = null; });
        ImGui.SameLine();
        if (ImGui.Button("Cancel")) _edit = null;
        if (_edit is not { Mine: true }) return;
        ImGui.SameLine();
        if (ImGui.Button("Remove my version (hold Ctrl)") && ImGui.GetIO().KeyCtrl) Try(() => { book.Remove(_edit.id); message($"Removed your {_edit.name}."); _edit = null; });
    }

    private void Open(Strategy s)
    {
        bool mine = book.All.Any(x => x.id == s.id && x.Mine);
        s.Mine = mine;
        _edit = s;
        _boxes.Clear();
    }

    private void Try(Action act)
    {
        try { act(); }
        catch (Exception e) { message("That didn't work: " + e.Message); }
    }

    private static void Line(string label, ref string value)
    {
        value ??= "";
        ImGui.InputText(label, ref value, (nuint)MaxLine);
    }

    // The text is kept as typed, so an empty last line doesn't vanish while you're writing
    private List<string> Box(string label, List<string> lines)
    {
        if (!_boxes.TryGetValue(label, out var text)) text = string.Join("\n", lines ?? []);
        ImGui.TextUnformatted(label);
        ImGui.InputTextMultiline("##" + label, ref text, (nuint)MaxBox, new Vector2(-1f, ImGui.GetTextLineHeight() * BoxLines));
        _boxes[label] = text;
        return text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
    }
}
