using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AtlasGuide;

/// <summary>Prices straight from poe.ninja, so the plugin works without NinjaPricer. Only used, and only downloaded, when that isn't there.</summary>
public sealed class OwnPrices(Action<string> log) : IDisposable
{
    private const string BaseUrl = "https://poe.ninja/poe2/api/economy";
    private static readonly string[] Stackables = ["Currency", "Breach", "Delirium", "Essences", "Runes", "Ritual", "Fragments", "UncutGems", "Abyss", "Expedition", "Verisium", "SoulCores", "Idols", "LineageSupportGems"];
    private static readonly string[] Singles = ["UniqueWeapons", "UniqueArmours", "UniqueAccessories", "UniqueFlasks", "UniqueJewels", "UniqueCharms", "PrecursorTablets"];
    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(30), BetweenDownloads = TimeSpan.FromSeconds(1), RetryAfter = TimeSpan.FromMinutes(5);

    private readonly HttpClient _web = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly CancellationTokenSource _stop = new();
    private volatile IReadOnlyDictionary<string, double> _prices = new Dictionary<string, double>();
    private DateTime _nextTry;
    private string _league;
    private int _busy;

    /// <summary>In Exalted Orbs. Null while it's still downloading or when poe.ninja doesn't list it.</summary>
    public double? Get(string league, string name)
    {
        if (string.IsNullOrWhiteSpace(league) || string.IsNullOrEmpty(name)) return null;
        if (league != _league) { _league = league; _prices = new Dictionary<string, double>(); _nextTry = default; }
        if (DateTime.UtcNow >= _nextTry && Interlocked.CompareExchange(ref _busy, 1, 0) == 0)
        {
            _nextTry = DateTime.UtcNow + KeepFor;
            _ = Task.Run(() => Download(league));
        }
        return _prices.TryGetValue(name, out var price) ? price : null;
    }

    private async Task Download(string league)
    {
        try
        {
            if (_web.DefaultRequestHeaders.UserAgent.Count == 0) _web.DefaultRequestHeaders.UserAgent.ParseAdd("EndgameHelper-ExileCore2/1.0");
            var found = new ConcurrentDictionary<string, double>();
            foreach (var (type, path) in Stackables.Select(t => (t, "exchange/current/overview")).Concat(Singles.Select(t => (t, "stash/current/item/overview"))))
            {
                try { Read(await _web.GetStringAsync($"{BaseUrl}/{path}?league={Uri.EscapeDataString(league)}&type={type}", _stop.Token), found); }
                catch (Exception e) when (e is HttpRequestException or Newtonsoft.Json.JsonException) { log($"EndgameHelper: no {type} prices: {e.Message}"); }
                await Task.Delay(BetweenDownloads, _stop.Token); // be gentle: poe.ninja blocks heavy users
            }
            if (league == _league && found.Count > 0) _prices = found;
            else if (found.Count == 0) _nextTry = DateTime.UtcNow + RetryAfter;
        }
        catch (OperationCanceledException) { _nextTry = DateTime.UtcNow + RetryAfter; }
        catch (Exception e) { log($"EndgameHelper prices: {e.Message}"); }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    /// <summary>Adds every price in one answer from poe.ninja. The cheapest wins when a unique is listed more than once.</summary>
    public static void Read(string json, IDictionary<string, double> into)
    {
        var all = JObject.Parse(json);
        double toExalted = (string)all["core"]?["primary"] == "exalted" ? 1 : (double?)all["core"]?["rates"]?["exalted"] ?? 0;
        if (toExalted <= 0) return;
        var names = (all["items"] as JArray ?? []).Where(i => i["id"] != null).GroupBy(i => (string)i["id"]).ToDictionary(g => g.Key, g => (string)g.First()["name"]);
        foreach (var line in all["lines"] as JArray ?? [])
        {
            var name = (string)line["name"] ?? names.GetValueOrDefault((string)line["id"] ?? "");
            double price = ((double?)line["primaryValue"] ?? 0) * toExalted;
            if (string.IsNullOrEmpty(name) || price <= 0) continue;
            if (!into.TryGetValue(name, out var known) || price < known) into[name] = price;
        }
    }

    public void Dispose() { _stop.Cancel(); _web.Dispose(); }
}
