using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Presentation;

namespace Crossroads.Scenes;

/// <summary>What the page of the pack says in Crossroads, in the words of the scene now playing.</summary>
internal sealed class PackWords(Stage stage) : IPackWords
{
    public string Title(Search search, bool own) => own ? "You carry" : stage.Scene.Titled(search.Showing!) ?? $"{(stage.Hands!.IsPerson(search.Showing!) ? "On" : "In")} the {search.Showing}";
    public string Call(in SearchLine line) => line.Name == line.Lot.Item.Value ? stage.Scene.Call(line.Lot) : line.Name;
    public string? Picture(in SearchLine line) => Pictures.Of(line.Lot);
    public string About(in SearchLine line) => stage.Scene.About(line.Lot);
    public (double Has, double Most)? Load(Search search, bool own) => stage.Scene.Load(own);
    public string Holds(Search search, bool own) => stage.Scene.Holds(own);
    public IReadOnlyList<string> Wears(Search search) => stage.Scene.Wears;
    public string Sort(Search search, bool own) => search.OnlySortsFrom(own) is int from ? $"Sort from {from} on" : "";

    /// <summary>The first places are those of the hotbar, and have its numbers. What a place there asks for besides stands with it as long as nothing lies there.</summary>
    public string Mark(Search search, bool own, int place)
    {
        if (!own || place >= stage.Scene.OfThePack || stage.Quick is not { Bar: { } bar, Fills: { } fills }) return "";
        return bar.IsTaken(place + 1) ? $"{place + 1} {fills.Says(0, place + 1)}" : $"{place + 1}";
    }
}
