using System.Collections.Generic;
using System.Linq;

namespace MaidInLAN.Core;

/// <summary>
/// Things customers can order. Add a value at the END (saves store the number) and an entry in Menu.Items
/// to add a new product.
/// </summary>
public enum MenuItem
{
    Coffee, Soda, Chips, EnergyDrink, Noodles,
    // Maid-café menu (needs kitchen equipment, see BuildCatalog.Kitchen)
    GreenTea, Onigiri, Beer, LemonSour, MelonSoda, HeartLatte, Omurice, StrawberryCake, Parfait,
}

/// <param name="RequiredPrestigeLevel">The café must reach this prestige level before customers order it.</param>
/// <param name="Needs">Kitchen equipment the café must own before customers order it (null = none).</param>
/// <param name="Alcoholic">Only ordered in the evening (from Menu.AlcoholFromHour on the café clock).</param>
public record MenuEntry(MenuItem Item, string Name, int Price, float PrepSeconds, int RequiredPrestigeLevel = 1,
    KitchenItem? Needs = null, bool Alcoholic = false);

public static class Menu
{
    /// <summary>Prep time of things that are just taken out of a fridge or cooker ("grab and go").</summary>
    public const float GrabAndGo = 0.5f;

    /// <summary>Beer and Zero Lemon Sour are only ordered from this hour on.</summary>
    public const int AlcoholFromHour = 18;

    public static readonly IReadOnlyDictionary<MenuItem, MenuEntry> Items = new Dictionary<MenuItem, MenuEntry>
    {
        [MenuItem.Coffee] = new(MenuItem.Coffee, "Coffee", 4, 4f),
        [MenuItem.Soda] = new(MenuItem.Soda, "Soda", 3, 2f),
        [MenuItem.Chips] = new(MenuItem.Chips, "Chips", 3, 3f),
        [MenuItem.EnergyDrink] = new(MenuItem.EnergyDrink, "Energy drink", 5, 2f, RequiredPrestigeLevel: 2),
        [MenuItem.Noodles] = new(MenuItem.Noodles, "Noodles", 7, 6f, RequiredPrestigeLevel: 3),

        [MenuItem.GreenTea] = new(MenuItem.GreenTea, "Green tea", 4, 3f, 1, KitchenItem.TeaKettle),
        [MenuItem.Onigiri] = new(MenuItem.Onigiri, "Onigiri", 5, GrabAndGo, 2, KitchenItem.RiceCooker),
        [MenuItem.Beer] = new(MenuItem.Beer, "Beer", 6, GrabAndGo, 2, KitchenItem.DrinksFridge, Alcoholic: true),
        [MenuItem.LemonSour] = new(MenuItem.LemonSour, "Zero Lemon Sour", 7, GrabAndGo, 2, KitchenItem.DrinksFridge, Alcoholic: true),
        [MenuItem.MelonSoda] = new(MenuItem.MelonSoda, "Melon cream soda", 6, 2f, 2, KitchenItem.DrinksFridge),
        [MenuItem.HeartLatte] = new(MenuItem.HeartLatte, "Heart latte", 8, 5f, 3, KitchenItem.EspressoMachine),
        [MenuItem.Omurice] = new(MenuItem.Omurice, "Omurice", 12, 8f, 3, KitchenItem.Stove),
        [MenuItem.StrawberryCake] = new(MenuItem.StrawberryCake, "Strawberry cake", 9, GrabAndGo, 4, KitchenItem.DessertFridge),
        [MenuItem.Parfait] = new(MenuItem.Parfait, "Parfait", 11, 3f, 4, KitchenItem.DessertFridge),
    };

    public static string NameOf(MenuItem item) => Items[item].Name;

    /// <summary>Items unlocked by prestige alone (ignores kitchen equipment and the time of day).</summary>
    public static List<MenuItem> AvailableAt(int prestigeLevel) =>
        Items.Values.Where(e => e.RequiredPrestigeLevel <= prestigeLevel).Select(e => e.Item).ToList();

    /// <summary>What a customer may order right now: prestige level, kitchen equipment and (for alcohol) the hour.</summary>
    public static List<MenuItem> Orderable(CafeState state, int hour) =>
        Items.Values
            .Where(e => e.RequiredPrestigeLevel <= state.PrestigeLevel.Level)
            .Where(e => e.Needs == null || state.Kitchen.Contains(e.Needs.Value))
            .Where(e => !e.Alcoholic || hour >= AlcoholFromHour)
            .Select(e => e.Item).ToList();
}
