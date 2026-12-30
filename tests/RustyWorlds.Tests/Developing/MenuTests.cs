using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;
using RustyWorlds.Developing;

namespace RustyWorlds.Tests.Developing;

/// <summary>What the pages of the developer menu say, and how they come and go.</summary>
public sealed class MenuTests
{
    [Fact]
    public void A_page_is_written_as_things_are_when_it_is_read()
    {
        int read = 0;
        bool pushed = false;
        DeveloperPage storm = new("storm", "The storm", page =>
        {
            read++;
            page.Says($"Read {read} times.");
            page.Switch("Push it away", pushed, "storm.push", "storm.let-go", "It turns.");
            page.Slider("Hour", "jump.hour {value}", 30, 0, 24, .5, "h");
            page.Choice("Kind", "rain", [("rain", "storm.kind rain"), ("hail", "storm.kind hail")]);
            page.Button("Go", "storm.go", whyNot: "It is over.");
            page.Row("cart", "on its way", true, [("Bring", PageLines.Command("jump.bring", "the first \"cart\""))]);
            page.Picture("The road", "<svg/>");
        });
        DeveloperPage[] here = [new("first", "First", page => page.Ask("Go to", "jump.to {value}")), storm];
        MenuDebugModule menu = new(() => here);
        Assert.Equal("first: First\nstorm: The storm", menu.List().Message);

        // Nobody asks for the page that isn't looked at.
        JsonNode first = Read("");
        Assert.Equal((0, "first", "ask"), (read, (string)first["page"]!, (string)first["lines"]![0]!["kind"]!));
        pushed = true;
        JsonArray lines = Read("storm")["lines"]!.AsArray();
        Assert.Equal(["says", "switch", "slider", "choice", "button", "row", "picture"], lines.Select(line => (string)line!["kind"]!));
        Assert.Equal(("Read 1 times.", true, 24), ((string)lines[0]!["text"]!, (bool)lines[1]!["isOn"]!, (double)lines[2]!["value"]!));
        Assert.Equal("It is over.", (string)lines[4]!["whyNot"]!);
        Assert.Equal("jump.bring \"the first \\\"cart\\\"\"", (string)lines[5]!["choices"]![0]!["command"]!);

        Assert.Equal(("The road", "<svg/>"), ((string)lines[6]!["text"]!, (string)lines[6]!["svg"]!));

        // With the scene its page goes, and whoever had it open sees the first.
        here = here[..1];
        Assert.Equal("first", (string)Read("storm")["page"]!);
        here = [];
        Assert.Null(Read("storm")["page"]);
        here = [storm, storm];
        Assert.Throws<InvalidOperationException>(() => menu.List());

        JsonNode Read(string page)
        {
            DebugCommandResult read = menu.Data(page);
            Assert.True(read.Succeeded);
            return JsonNode.Parse(read.Message)!;
        }
    }

    [Fact]
    public void What_could_not_work_is_refused_where_it_is_written()
    {
        Assert.Throws<ArgumentException>(() => new DeveloperPage("two words", "Two", _ => { }));
        Assert.Throws<ArgumentException>(() => Write(page => page.Slider("Hour", "jump.hour 3", 0, 0, 24, 1)));
        Assert.Throws<ArgumentException>(() => Write(page => page.Ask("Go to", "jump.to")));
        Assert.Throws<ArgumentException>(() => Write(page => page.Picture("The square", "<img>")));
        Assert.Throws<ArgumentException>(() => Write(page => page.Button("Go", " ")));
        Assert.Throws<ArgumentOutOfRangeException>(() => Write(page => page.Slider("Hour", "jump.hour {value}", 0, 24, 0, 1)));
        Assert.Equal("time.speed 0.25 true 3 \"\" guard", PageLines.Command("time.speed", .25, true, 3, "", "guard"));

        static void Write(Action<PageLines> write) => new MenuDebugModule(() => [new("page", "Page", write)]).Data("page");
    }

    [Fact]
    public void A_panel_shows_heading_and_lines_and_Starts_can_place_one_on_the_first_page()
    {
        DeveloperPage starts = EveryGamesPages.Starts(
            [("street", "A cobbled street."), ("village", "A quiet village.")],
            () => "street",
            name => $"start {name}",
            "restart",
            first: page => page.Panel("How to play now — street", ["WASD: walk.", " ", "E: use."]));
        MenuDebugModule menu = new(() => [starts]);
        JsonNode data = JsonNode.Parse(menu.Data("scenes").Message)!;
        JsonNode panel = data["lines"]![0]!;
        Assert.Equal("panel", (string)panel["kind"]!);
        Assert.Equal("How to play now — street", (string)panel["text"]!);
        Assert.Equal(["WASD: walk.", "E: use."], panel["lines"]!.AsArray().Select(line => (string)line!));
    }
}
