using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;

namespace RustyWorlds.Developing;

/// <summary>What the developer menu of a game's page shows (<c>worlds-developer.ts</c>). A game registers it with its other commands.</summary>
/// <param name="pages">Every page there is now, in the order of their tabs. It is asked each time, so that a scene's pages come and go with it.</param>
public sealed class MenuDebugModule(Func<IEnumerable<DeveloperPage>> pages) : IDebugCommandModule
{
    [DebugCommand("menu.list", Description = "Name every page of the developer menu here.")]
    public DebugCommandResult List() => DebugCommandResult.Success(string.Join('\n', Here().Select(one => $"{one.Name}: {one.Title}")));

    [DebugCommand("menu.data", Description = "A page of the developer menu as data, with the names of all of them. When there is none of that name here, it is the first.")]
    public DebugCommandResult Data(string page)
    {
        DeveloperPage[] here = Here();
        DeveloperPage? shown = Array.Find(here, one => one.Name == page) ?? here.FirstOrDefault();
        return DebugCommandResult.Success(new JsonObject
        {
            ["pages"] = new JsonArray([.. here.Select(one => new JsonObject { ["name"] = one.Name, ["title"] = one.Title })]),
            ["page"] = shown?.Name,
            ["lines"] = shown?.Lines() ?? [],
        }.ToJsonString());
    }

    private DeveloperPage[] Here()
    {
        DeveloperPage[] here = [.. pages()];
        if (here.GroupBy(one => one.Name).FirstOrDefault(same => same.Count() > 1) is { Key: string twice }) throw new InvalidOperationException($"There are two pages called '{twice}'.");
        return here;
    }
}
