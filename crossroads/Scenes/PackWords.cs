using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Presentation;

namespace Crossroads.Scenes;

/// <summary>What the page of the pack says in Crossroads, in the words of the scene now playing.</summary>
internal sealed class PackWords(Stage stage) : IPackWords
{
    public string Title(Search search, bool own) => own ? "You carry" : $"{(stage.Hands!.IsPerson(search.Showing!) ? "On" : "In")} the {search.Showing}";
    public string Call(in SearchLine line) => line.Name;
    public string About(in SearchLine line) => stage.Scene.About(line.Lot);
    public string Holds(Search search, bool own) => stage.Scene.Holds(own);
}
