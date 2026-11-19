using System.Collections.Generic;

namespace MaidInLAN.Core;

/// <summary>Things customers can order. Add a value here and an entry in Menu.Items to add a new product.</summary>
public enum MenuItem { Coffee, Soda, Chips }

public record MenuEntry(MenuItem Item, string Name, int Price, float PrepSeconds);

public static class Menu
{
    public static readonly IReadOnlyDictionary<MenuItem, MenuEntry> Items = new Dictionary<MenuItem, MenuEntry>
    {
        [MenuItem.Coffee] = new(MenuItem.Coffee, "Coffee", 4, 4f),
        [MenuItem.Soda] = new(MenuItem.Soda, "Soda", 3, 2f),
        [MenuItem.Chips] = new(MenuItem.Chips, "Chips", 3, 3f),
    };

    public static string NameOf(MenuItem item) => Items[item].Name;
}
