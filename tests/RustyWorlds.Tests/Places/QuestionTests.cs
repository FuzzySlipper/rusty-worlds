using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using Xunit;

namespace RustyWorlds.Tests.Places;

public sealed class QuestionTests
{
    /// <summary>The house is built both ways from one plan, and whoever asks what it is like can't tell.</summary>
    [Fact]
    public void A_house_joined_and_the_same_house_apart_give_the_same_answers()
    {
        Atlas joined = new Parish(joined: true).Atlas, apart = new Parish(joined: false).Atlas;
        for (float x = .5f; x < 8; x += 1.5f)
            for (float z = .5f; z < 6; z += 1)
            {
                Spot at = new(Parish.House, new(x, 0, z));
                Assert.Equal(Parish.House, joined.At(at).Name);
                Assert.Equal(Parish.House, apart.At(at).Name);
                Assert.Equal(Answers(joined, at), Answers(apart, at));
            }
        Assert.Equal((true, .8f, "the reeve", false), Answers(apart, new Spot(Parish.House, new(1, 0, 5))));
        // Behind another door it is still the village's law.
        Assert.Equal((true, 1f, "the reeve", false), Answers(joined, new Spot(Parish.Cellar, default)));

        static (bool, float, string?, bool) Answers(Atlas atlas, Spot at) => (atlas.Ask(Parish.Roof, at), atlas.Ask(Parish.Dark, at), atlas.Ask(Parish.Law, at), atlas.Ask(Parish.Camp, at));
    }

    [Fact]
    public void None_is_an_answer_and_silence_is_not()
    {
        Atlas atlas = new Parish().Atlas;
        Spot cave = new(Parish.Cave, new(5, -8, 20));
        // The cave is nobody's, though it lies in the king's land. It says nothing about camping, so the land does.
        Assert.Null(atlas.Ask(Parish.Law, cave));
        Assert.True(atlas.Ask(Parish.Camp, cave));
        atlas[Parish.Cave].SaysNothingOf(Parish.Law);
        Assert.Equal("the king", atlas.Ask(Parish.Law, cave));
        Assert.Equal("nothing", atlas.Ask(new Question<string>("music", "nothing"), cave));
    }

    [Fact]
    public void The_light_fades_little_by_little_on_the_way_down_and_starts_from_how_it_is_outside()
    {
        Atlas atlas = new Parish().Atlas;
        foreach (float night in new[] { 0, .6f })
        {
            atlas[Parish.Land].Says(Parish.Dark, night);
            float last = night;
            for (float x = -30; x < 20; x += .1f)
            {
                Spot at = new(Parish.Village, new(x, Math.Clamp(-(x + 20) / 2, -8, 0), 20));
                float dark = atlas.Ask(Parish.Dark, at with { Place = atlas.At(at).Name, Feet = atlas.In(atlas.At(at).Name, at).Feet });
                Assert.InRange(dark - last, 0, .02f);
                last = dark;
            }
            Assert.Equal(1, last);
        }
    }

    /// <summary>A porch has a roof and the yard doesn't, and neither is a place of its own.</summary>
    [Fact]
    public void A_spot_answers_before_its_place_and_one_that_cannot_tell_leaves_it_to_the_place()
    {
        Atlas atlas = new Parish().Atlas;
        bool loaded = true;
        atlas.SpotFirst(Parish.Roof, (in Spot at, out bool roof) =>
        {
            roof = at is { Place: Parish.Village, Feet.X: > 8 and < 10 };
            return loaded;
        });
        Spot porch = new(Parish.Village, new(9, 0, 12)), yard = new(Parish.Village, new(5, 0, 12)), room = new(Parish.House, new(1, 0, 1));
        Assert.Equal((true, false, false), (atlas.Ask(Parish.Roof, porch), atlas.Ask(Parish.Roof, yard), atlas.Ask(Parish.Roof, room)));
        loaded = false;
        Assert.Equal((false, false, true), (atlas.Ask(Parish.Roof, porch), atlas.Ask(Parish.Roof, yard), atlas.Ask(Parish.Roof, room)));
    }

    /// <summary>What differs from spot to spot in a land is asked of where the place apart lies in it, however big it is inside.</summary>
    [Fact]
    public void A_place_apart_is_where_its_door_is_for_whatever_lies_around_it()
    {
        Atlas atlas = new();
        Question<string?> region = new("region", null);
        Place land = atlas.Outermost("land", squares: 512).Varies(region, at => at.Feet.X switch { < 0 => null, < 1000 => "the coast", _ => "the hills" });
        atlas.Apart("halls", atlas.Apart("mine", land, new(990, 0, 0)), new(5000, 0, 0));
        Assert.Equal("the coast", atlas.Ask(region, new Spot("halls", new(-700, 0, 0))));
        Assert.Equal("the hills", atlas.Ask(region, new Spot("land 1,0", new(500, 0, 0))));
        // The open sea belongs to no region.
        Assert.Null(atlas.Ask(region, new Spot("land -1,0", new(500, 0, 0))));
    }
}
