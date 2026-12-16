using System;
using System.Collections.Generic;
using System.Linq;
using ExileCore2;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;

namespace AtlasGuide;

/// <summary>Reads from the game's own files which modifiers an item can still get.</summary>
public class ModPool(GameController game)
{
    private readonly Dictionary<string, List<PoolMod>> _cache = [];

    public List<PoolMod> For(Entity item)
    {
        var type = game.Files.BaseItemTypes.Translate(item.Path);
        if (type == null || !item.TryGetComponent<Mods>(out var mods)) return [];
        var key = $"{item.Path}|{mods.ItemLevel}";
        if (!_cache.TryGetValue(key, out var all)) _cache[key] = all = Read(type.Tags.Concat(type.MoreTagsFromPath ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase), mods.ItemLevel, type.ClassName?.Contains("Jewel", StringComparison.Ordinal) == true);
        var taken = (mods.ExplicitMods ?? []).Select(m => m.ModRecord?.Group).Where(g => g != null).ToHashSet();
        return all.Where(m => !taken.Contains(m.Family)).ToList(); // the same kind can't appear twice
    }

    private List<PoolMod> Read(HashSet<string> tags, int level, bool jewel)
    {
        var found = new List<PoolMod>();
        foreach (var mod in game.Files.Mods.records.Values)
        {
            if (mod.AffixType is not (ModType.Prefix or ModType.Suffix) || mod.MinLevel > level || mod.IsEssence) continue;
            if (jewel ? mod.Domain is not (ModDomain.BaseJewel or ModDomain.AbyssJewel) : mod.Domain != ModDomain.Item) continue;
            // The first tag that matches decides
            if (mod.TagChances?.FirstOrDefault(t => t.Key == "default" || tags.Contains(t.Key)) is not { Key: not null, Value: > 0 }) continue;
            var best = new Dictionary<string, int>();
            for (int i = 0; i < Math.Min(mod.StatNames?.Length ?? 0, mod.StatRange?.Length ?? 0); i++)
                if (mod.StatNames[i] != null && mod.StatRange[i] != null) best[mod.StatNames[i].MatchingStat.ToString()] = mod.StatRange[i].Max;
            found.Add(new PoolMod(mod.Group, mod.AffixType == ModType.Prefix, mod.MinLevel, best));
        }
        return found;
    }
}
