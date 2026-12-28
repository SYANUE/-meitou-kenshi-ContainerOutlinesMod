using System.Numerics;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

namespace ContainerOutlines;

/// <summary>
/// The simulation half: every few ticks it walks the world's containers (fixtures with an inventory), skips the buildings that make goods, and
/// classifies each remaining one by what it holds and whether it is locked:
/// rare item → gold; locked (rare with the "turn red" setting on, or anything else) → red; some items → blue; empty → white.
/// </summary>
public sealed class ContainerScanSystem : ITickSystem
{
    /// <summary>How often the containers are classified (ticks); the frame callback only reads the result.</summary>
    const int EveryTicks = 10;

    /// <summary>The colour of a container that holds a rare item.</summary>
    static readonly Vector4 Gold = new(1f, 0.78f, 0.20f, 1f);

    /// <summary>The colour of a container that holds something, and no rare item.</summary>
    static readonly Vector4 Blue = new(0.22f, 0.56f, 1f, 1f);

    /// <summary>The colour of an empty, unlocked container.</summary>
    static readonly Vector4 White = new(1f, 1f, 1f, 1f);

    /// <summary>The colour of a locked container that is not shown gold.</summary>
    static readonly Vector4 Red = new(1f, 0.15f, 0.15f, 1f);

    /// <summary>Item names (English record name or shown name) that are rare whatever their price or grade.</summary>
    static readonly string[] RareNameParts =
    [
        "ai core", "人工智能核心",
        "ancient science book", "古代科学书",
        "engineering research", "工程研究",
        "古代兵器",
    ];

    readonly ContainerSettings _settings;
    readonly OutlineState _state;

    /// <summary>BUILDING records that make goods (a production building with a recipe) and so are not containers.</summary>
    readonly HashSet<string> _makers = new(StringComparer.Ordinal);

    /// <summary>ITEM records that are rare by name (research books, AI cores, ancient weapon research).</summary>
    readonly HashSet<string> _rareRecords = new(StringComparer.Ordinal);

    /// <summary>The player sale price per unit of an item, by its record, grade model, uniform and maker-ness.</summary>
    readonly Dictionary<(string Record, int Gear, string Uniform, bool Crafter), int> _priceCache = [];

    Market? _market;
    World? _world;
    long _lastTick = long.MinValue;
    PopulationData? _population;
    int _passes;
    bool _warnedNoPopulation;
    bool _loggedContents;

    /// <summary>Gives the scan the world's population data (the build data), the way the population system has it.</summary>
    public void Bind(PopulationData? population) => _population = population;

    /// <summary>Reads the game data once: which buildings are makers, which items are rare by name.</summary>
    public ContainerScanSystem(GameDatabase data, ContainerSettings settings, OutlineState state)
    {
        _settings = settings;
        _state = state;

        foreach (var record in data.OfType(FcsRecordType.Building))
        {
            var machine = MachineData.From(data, record);
            if (machine is null) continue;

            // A building with a recipe (consumes/produces) or a farm makes goods: the original's crafting benches, refineries, furnaces,
            // rain collectors and farms. Storing-only buildings (the resource and general storages, research benches, shop counters) stay.
            if (machine.Output is not null || machine.Inputs.Count > 0 || machine.Farm is not null)
                _makers.Add(record.StringId);
        }

        foreach (var record in data.OfType(FcsRecordType.Item))
        {
            string text = (record.BaseName + " " + record.Name).ToLowerInvariant();
            foreach (var part in RareNameParts)
            {
                if (text.Contains(part, StringComparison.Ordinal))
                {
                    _rareRecords.Add(record.StringId);
                    break;
                }
            }
        }
    }

    /// <summary>Number of buildings classified as makers (for the startup log).</summary>
    internal int MakerCount => _makers.Count;

    /// <summary>Number of item records classified as rare by name (for the startup log).</summary>
    internal int RareRecordCount => _rareRecords.Count;

    /// <summary>Re-classifies the containers when a few ticks have passed since the last pass.</summary>
    public void SlowWorld(World world)
    {
        if (ReferenceEquals(_world, world) && world.Tick - _lastTick < EveryTicks)
            return;

        _lastTick = world.Tick;
        if (!ReferenceEquals(_world, world))
        {
            _world = world;
            _market = null;
            _priceCache.Clear();
        }

        if ((_population ?? world.SystemOf<PopulationSystem>()?.Data) is not { } population)
        {
            if (!_warnedNoPopulation) { _warnedNoPopulation = true; Log.Info("scan: no population data, containers not classified"); }
            return;
        }

        _market ??= new Market(population, world.Seed);
        _passes++;

        var entries = new List<OutlineState.Entry>();
        int playerFaction = world.Player.Faction;
        int withContents = 0, skippedMakers = 0;
        foreach (var fixture in world.Fixtures.All)
        {
            if (fixture.Contents is not { } contents) continue;
            withContents++;
            if (_makers.Contains(fixture.RecordId)) { skippedMakers++; continue; }

            bool locked = fixture.Lock?.EffectivelyLocked == true;
            bool hasItems = contents.Items.Count > 0;
            bool rare = false;
            if (hasItems)
            {
                foreach (var item in contents.Items)
                {
                    if (IsRare(item, playerFaction))
                    {
                        rare = true;
                        break;
                    }
                }
            }

            Vector4 colour = rare
                ? (locked && _settings.LockedRareRed ? Red : Gold)
                : locked ? Red : hasItems ? Blue : White;

            entries.Add(new OutlineState.Entry(fixture.Id, fixture.Position, colour));
        }

        _state.Set(entries.ToArray());
        if (_passes <= 3 || _passes % 60 == 0 || (withContents > 0 && !_loggedContents))
        {
            if (withContents > 0) _loggedContents = true;
            Log.Info($"scan#{_passes}: fixtures={world.Fixtures.All.Count}, withContents={withContents}, makersSkipped={skippedMakers}, entries={entries.Count}");
        }
        if (_passes % 60 == 0 && entries.Count > 0)
        {
            var first = entries[0];
            Log.Info($"scan sample: {first.Id} at {first.Position} colour=({first.Colour.X:0.00},{first.Colour.Y:0.00},{first.Colour.Z:0.00},{first.Colour.W:0.00})");
        }
    }

    /// <summary>
    /// Whether <paramref name="item"/> is rare: a named rare item, a blueprint, a graded item of grade 4 or 5 (Edge and Meitou weapons,
    /// Specialist and Masterwork armour, high-grade crossbows and limbs), or anything whose player sale price per unit reaches
    /// the Rare by price setting (default 5000) cats.
    /// </summary>
    bool IsRare(ItemInstance item, int playerFaction)
    {
        if (_rareRecords.Contains(item.Record)) return true;
        if (item.Type == FcsRecordType.Blueprint) return true;

        if (ShopQuality.HasQuality(item.Type) && ShopQuality.GradeOf(item.Type, item.GearLevel) >= 4)
            return true;

        var key = (item.Record, item.GearLevel, item.Uniform, item.Crafter.Length > 0);
        if (_priceCache.TryGetValue(key, out int cachedPrice))
            return cachedPrice >= _settings.RarePrice;

        // The price the player gets when selling one unit: the game's own sell price with no trader modifier (the "loot price" reduction
        // still applies), so a 25000-cat AI Core is not rare by price, and a 100000-cat boss's CPU is.
        int price = _market!.UnitPrice(item, sell: true, Trader.None, playerFaction);
        _priceCache[key] = price;
        return price >= _settings.RarePrice;
    }
}
