using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>A post is not a person: someone stands in, under their own number, and steps back.</summary>
public sealed class PostTests
{
    private const string Watch = "the gate's watch";
    private static readonly ActorOrigin Guard = ActorOrigin.Seeded(Hamlet.Gate, "guard"), Cousin = ActorOrigin.Named("captain"), Another = ActorOrigin.Named("child");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_post_changes_hands_when_its_holder_is_taken_away_and_changes_back(bool saved)
    {
        (Hamlet game, Posts posts, Rules rules) = Founded(null, null);
        ActorId guard = posts.Usual(Watch);
        posts.Review();
        Assert.Equal(guard, posts.Holder(Watch));
        Assert.Empty(posts.Read());

        game.Roster.Send(guard, Whereabouts.Nowhere("arrested"));
        Assert.Null(posts.Holder(Watch));
        posts.Review();
        ActorId cousin = game.Ledger.Know(Cousin);
        Assert.Equal(cousin, posts.Holder(Watch));
        Assert.NotEqual(guard, cousin);
        if (saved) (game, posts, rules) = Founded(game.Ledger.Read(), posts.Read());
        posts.Review();
        Assert.Equal(cousin, posts.Holder(Watch));

        // The one who stands in is killed, and another takes over from him.
        game.Harm.Hurt(cousin, Blow.Everything("bite"));
        posts.Review();
        Assert.Equal(game.Ledger.Know(Another), posts.Holder(Watch));

        game.Roster.Send(guard, null);
        posts.Review();
        Assert.Equal(guard, posts.Holder(Watch));
        Assert.Empty(posts.Read());
        Assert.Equal(3 - (saved ? 1 : 0), rules.Changes);
    }

    [Fact]
    public void Someone_who_lies_hurt_or_dies_has_their_post_filled()
    {
        (Hamlet game, Posts posts, _) = Founded(null, null);
        ActorId guard = posts.Usual(Watch);
        game.Protected.Add(Hamlet.Gate);
        game.Harm.Hurt(guard, Blow.Everything("bite"));
        posts.Review();
        Assert.Equal(game.Ledger.Know(Cousin), posts.Holder(Watch));
        game.Harm.Heal(guard, 5, "salve");
        posts.Review();
        Assert.Equal(guard, posts.Holder(Watch));
        game.Harm.KillOnPurpose(guard, "the story");
        posts.Review();
        Assert.Equal(game.Ledger.Know(Cousin), posts.Holder(Watch));
    }

    private static (Hamlet, Posts, Rules) Founded(LedgerState<Kept, string>? saved, IReadOnlyList<PostEntry>? standIns)
    {
        Hamlet game = new(saved);
        Rules rules = new(game);
        Posts posts = new(game.Ledger, rules);
        posts.Found(Watch, Guard);
        posts.Found(Watch, Guard);
        posts.Restore(standIns ?? []);
        return (game, posts, rules);
    }

    private sealed class Rules(Hamlet game) : IPostRules
    {
        internal int Changes { get; private set; }
        public ActorOrigin? StandIn(string post, ActorId missing) => missing == game.Ledger.Know(Guard) ? Cousin : Another;
        public void Changed(string post, ActorId? was, ActorId? now) => Changes++;
    }
}
