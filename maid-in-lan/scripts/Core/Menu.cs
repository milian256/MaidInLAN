using System.Collections.Generic;
using System.Linq;

namespace MaidInLAN.Core;

/// <summary>Things customers can order. Add a value here and an entry in Menu.Items to add a new product.</summary>
public enum MenuItem { Coffee, Soda, Chips, EnergyDrink, Noodles }

/// <param name="RequiredPrestigeLevel">The café must reach this prestige level before customers order it.</param>
public record MenuEntry(MenuItem Item, string Name, int Price, float PrepSeconds, int RequiredPrestigeLevel = 1);

public static class Menu
{
    public static readonly IReadOnlyDictionary<MenuItem, MenuEntry> Items = new Dictionary<MenuItem, MenuEntry>
    {
        [MenuItem.Coffee] = new(MenuItem.Coffee, "Coffee", 4, 4f),
        [MenuItem.Soda] = new(MenuItem.Soda, "Soda", 3, 2f),
        [MenuItem.Chips] = new(MenuItem.Chips, "Chips", 3, 3f),
        [MenuItem.EnergyDrink] = new(MenuItem.EnergyDrink, "Energy drink", 5, 2f, RequiredPrestigeLevel: 2),
        [MenuItem.Noodles] = new(MenuItem.Noodles, "Noodles", 7, 6f, RequiredPrestigeLevel: 3),
    };

    public static string NameOf(MenuItem item) => Items[item].Name;

    public static List<MenuItem> AvailableAt(int prestigeLevel) =>
        Items.Values.Where(e => e.RequiredPrestigeLevel <= prestigeLevel).Select(e => e.Item).ToList();
}
