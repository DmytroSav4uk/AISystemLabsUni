namespace StreetFighterML.Components.Services;

public static class CharacterNames
{
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["blanka"] = "Blanka",
        ["cammy"] = "Cammy",
        ["chunli"] = "Chun-Li",
        ["deejay"] = "Dee Jay",
        ["dhalsim"] = "Dhalsim",
        ["guile"] = "Guile",
        ["honda"] = "E. Honda",
        ["jaime"] = "Jamie",
        ["jp"] = "JP",
        ["juri"] = "Juri",
        ["ken"] = "Ken",
        ["kimberly"] = "Kimberly",
        ["lily"] = "Lily",
        ["luke"] = "Luke",
        ["manon"] = "Manon",
        ["marisa"] = "Marisa",
        ["ryu"] = "Ryu",
        ["zangief"] = "Zangief",
    };

    public static string ToDisplay(string modelClass) =>
        Map.TryGetValue(modelClass, out var name) ? name : modelClass;
}