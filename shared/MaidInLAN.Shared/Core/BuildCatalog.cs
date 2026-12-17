using System;
using System.Collections.Generic;
using System.Linq;

namespace MaidInLAN.Core;

public enum SlotKind { PcStation, Counter, Router, Decor }

public enum DecorItem { None, Plant, Beanbag, ArcadeCabinet, VendingMachine }

/// <summary>Kitchen equipment behind the counter. Each one lets customers order more of the menu (MenuEntry.Needs).</summary>
public enum KitchenItem { TeaKettle, RiceCooker, DrinksFridge, EspressoMachine, Stove, DessertFridge }

public record KitchenEntry(KitchenItem Item, string Name, int Cost);

/// <param name="Comfort">Comfort makes waiting customers more patient (see PatienceBonus).</param>
/// <param name="DailyIncome">Money the item earns by itself every day (paid at closing time).</param>
public record DecorEntry(DecorItem Item, string Name, int Cost, int Comfort, int DailyIncome);

/// <summary>
/// Everything that can be built or upgraded, what it costs and what it does.
/// Change the numbers here to rebalance building.
/// </summary>
public static class BuildCatalog
{
    public const int MaxLevel = 3;
    public const string CounterSlotId = "counter";

    public static readonly IReadOnlyDictionary<DecorItem, DecorEntry> Decor = new Dictionary<DecorItem, DecorEntry>
    {
        [DecorItem.Plant] = new(DecorItem.Plant, "Plant", 25, 1, 0),
        [DecorItem.Beanbag] = new(DecorItem.Beanbag, "Beanbag", 40, 2, 0),
        [DecorItem.ArcadeCabinet] = new(DecorItem.ArcadeCabinet, "Arcade", 150, 4, 6),
        [DecorItem.VendingMachine] = new(DecorItem.VendingMachine, "Vending", 100, 1, 8),
    };

    public static readonly IReadOnlyDictionary<KitchenItem, KitchenEntry> Kitchen = new Dictionary<KitchenItem, KitchenEntry>
    {
        [KitchenItem.TeaKettle] = new(KitchenItem.TeaKettle, "Tea kettle", 60),
        [KitchenItem.RiceCooker] = new(KitchenItem.RiceCooker, "Rice cooker", 90),
        [KitchenItem.DrinksFridge] = new(KitchenItem.DrinksFridge, "Drinks fridge", 80),
        [KitchenItem.EspressoMachine] = new(KitchenItem.EspressoMachine, "Espresso machine", 120),
        [KitchenItem.Stove] = new(KitchenItem.Stove, "Kitchen stove", 180),
        [KitchenItem.DessertFridge] = new(KitchenItem.DessertFridge, "Dessert fridge", 150),
    };

    /// <summary>The café level at which this equipment can be bought: when the first thing it makes is unlocked.</summary>
    public static int KitchenRequiredPrestige(KitchenItem item) =>
        Menu.Items.Values.Where(m => m.Needs == item).Min(m => m.RequiredPrestigeLevel);

    /// <summary>The menu items this equipment makes, e.g. "Beer, Zero Lemon Sour".</summary>
    public static string KitchenMakes(KitchenItem item) =>
        string.Join(", ", Menu.Items.Values.Where(m => m.Needs == item).Select(m => m.Name));

    /// <summary>Every extra PC costs more than the last one.</summary>
    public static int NewPcCost(int builtPcs) => 120 + 40 * Math.Max(0, builtPcs - 6);

    /// <summary>Cost to go from <paramref name="currentLevel"/> to the next level.</summary>
    public static int UpgradeCost(SlotKind kind, int currentLevel) => kind switch
    {
        SlotKind.PcStation => 70 * currentLevel,
        SlotKind.Counter => 90 * currentLevel,
        SlotKind.Router => 80 * currentLevel,
        _ => 0,
    };

    // Effects of upgrade levels
    /// <summary>How likely this PC is picked when something breaks (level 1 = 1.0).</summary>
    public static float PcBreakWeight(int level) => level switch { <= 1 => 1f, 2 => 0.6f, _ => 0.35f };
    public static int PcSessionFeeBonus(int level) => 2 * (level - 1);
    public static float CounterPrepFactor(int level) => 1f - 0.25f * (level - 1);   // -25% prep time per level
    public static float RouterBreakFactor(int level) => 1f - 0.35f * (level - 1);   // -35% router crashes per level

    /// <summary>+3% customer patience per comfort point, at most +30%.</summary>
    public static float PatienceBonus(int comfort) => Math.Min(0.03f * comfort, 0.3f);

    public static string DescribeLevel(SlotKind kind, int level) => kind switch
    {
        SlotKind.PcStation => level switch { 1 => "basic", 2 => "RGB setup", _ => "pro rig" },
        SlotKind.Counter => $"prep -{(1 - CounterPrepFactor(level)) * 100:0}%",
        SlotKind.Router => $"crashes -{(1 - RouterBreakFactor(level)) * 100:0}%",
        _ => "",
    };
}

/// <summary>A place in the café that can be built on or upgraded. Saved between days.</summary>
public class SlotState
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public SlotKind Kind { get; set; }
    /// <summary>0 = nothing built yet (empty PC spot), otherwise 1..MaxLevel.</summary>
    public int Level { get; set; }
    public DecorItem Decor { get; set; }
}

/// <summary>How a slot looks at the start of a new game (read from the level scene).</summary>
public record SlotInfo(string Id, string DisplayName, SlotKind Kind, int StartLevel = 1, DecorItem StartDecor = DecorItem.None);
