using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace Crossroads.Scenes;

/// <summary>The pictures of the things in Crossroads, which the project opens to the page. item-pictures.py draws them. What isn't here is only named.</summary>
internal static class Pictures
{
    internal static readonly string[] Things = ["antlers", "apple", "berries", "bread", "coat", "coin", "copper", "cup", "flour", "hide", "house-key", "knife", "lantern", "meat", "oil", "ring", "silver", "sword", "torch", "used-torch"];

    private static readonly Dictionary<string, string> files = Things.ToDictionary(thing => thing, thing => $"pictures/{thing}.svg");

    internal static string? Of(in Lot lot) => files.GetValueOrDefault(lot.Item.Value);

    /// <summary>For a request it is the picture of the thing that is asked for: the apple of "eat apple".</summary>
    internal static string? Of(Asked? asked, Lot? lot) => lot is Lot pile ? Of(pile) : asked?.To is string thing ? files.GetValueOrDefault(thing) : null;
}
