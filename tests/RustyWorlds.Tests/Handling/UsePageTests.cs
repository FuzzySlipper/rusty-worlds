using System.Numerics;
using System.Text;
using System.Text.Json;
using Rusty.Engine;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Handling;

/// <summary>The interactive use menu (<see cref="UsePage"/>): numbered lines, minded hold-to-confirm, rule-9 safety, and back.</summary>
public sealed class UsePageTests
{
    private static ProductInputEvent Asks(object data) => new()
    {
        Kind = InputEventKind.DirectProductPayload,
        ValueKind = InputValueKind.ProductPayload,
        Intent = Encoding.UTF8.GetBytes("worlds.use"),
        PayloadContract = Encoding.UTF8.GetBytes("worlds.use.v1"),
        PayloadData = JsonSerializer.SerializeToUtf8Bytes(data),
    };

    [Fact]
    public void Writes_numbered_choices_enforces_hold_for_minded_and_checks_rule_nine()
    {
        Cottage game = new();
        game.Add("crate", new Vector3(0, 0, -1), new Tells(Tells.One("examine"), Tells.One("pilfer")));
        game.Arranged = (_, uses) =>
        {
            for (int i = 0; i < uses.Count; i++)
                if (uses[i].Verb.Name == "pilfer") uses[i] = uses[i] with { Words = "Take coin", Minded = true };
        };
        game.At(new Vector3(0, .5f, -1));
        UseKey key = game.Key;
        UsePage page = new();

        // Hold use key long enough to open the menu.
        for (int i = 0; i < 30; i++) key.Update(true, Cottage.Seconds);
        key.Update(false, Cottage.Seconds);
        Assert.Equal("crate", key.Showing);

        UiValueBuilder values = new();
        page.Write(values, key, "Crate", (about, verb) => game.Actions.WouldRefuse(new(verb, about)));
        string text = Encoding.UTF8.GetString(values.Utf8);
        Assert.Contains("Crate", text);
        Assert.Contains("examine", text);
        Assert.Contains("Take coin", text);

        // Short click on a minded action is refused with HoldForIt.
        Assert.True(page.Do(key, Asks(new { act = "choose", thing = "crate", line = 1, verb = "pilfer", words = "Take coin", held = false }), out Refusal? refused));
        Assert.Equal(page.HoldForIt, refused?.Why);
        Assert.Empty(game.Told);

        // Rule-9 mismatch (wrong words) is refused.
        Assert.True(page.Do(key, Asks(new { act = "choose", thing = "crate", line = 0, verb = "examine", words = "Wrong label", held = false }), out refused));
        Assert.Equal(RefusalKind.Changed, refused?.Kind);

        // Held press on a minded action executes it and closes the list.
        Assert.True(page.Do(key, Asks(new { act = "choose", thing = "crate", line = 1, verb = "pilfer", words = "Take coin", held = true }), out refused));
        Assert.Null(refused);
        Assert.Equal(["player pilfer crate: Done"], game.Told);
        Assert.Null(key.Showing);

        // Reopen and verify back closes it cleanly.
        game.At(new Vector3(0, .5f, -1));
        for (int i = 0; i < 30; i++) key.Update(true, Cottage.Seconds);
        key.Update(false, Cottage.Seconds);
        Assert.Equal("crate", key.Showing);
        Assert.True(page.Do(key, Asks(new { act = "back" }), out refused));
        Assert.Null(refused);
        Assert.Null(key.Showing);
    }
}
