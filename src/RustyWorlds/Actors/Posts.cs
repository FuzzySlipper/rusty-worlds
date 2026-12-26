using RustyWorlds.Developing;

namespace RustyWorlds.Actors;

/// <summary>Someone standing in at a post, as a game saves it. A post its usual holder fills isn't saved.</summary>
public sealed record PostEntry(string Post, ActorOrigin StandIn);

/// <summary>What the game decides about who fills a post.</summary>
public interface IPostRules
{
    /// <summary>
    /// Whether someone can be at their post these days. Unless the game says otherwise, that is anyone alive, on their feet
    /// and still in the place they belong to.
    /// </summary>
    bool Fills(string post, ActorId who, bool usually) => usually;

    /// <summary>Who stands in while this one can't, or null for nobody. They are someone in particular, with a number of their own.</summary>
    ActorOrigin? StandIn(string post, ActorId missing);

    /// <summary>Someone takes up a post, or gives it back.</summary>
    void Changed(string post, ActorId? was, ActorId? now) { }
}

/// <summary>
/// The posts of a place, such as its shopkeeper and the guard at its gate, apart from the people who fill them. Each has a
/// usual holder and sometimes someone standing in, who steps back when the usual one can fill it again.
/// </summary>
public sealed class Posts(Ledger ledger, IPostRules rules) : IExplains
{
    private readonly Dictionary<string, Post> posts = [];

    private sealed class Post(ActorId usual)
    {
        internal ActorId Usual { get; } = usual;
        internal ActorOrigin? StandIn { get; set; }
    }

    /// <summary>Says that there is this post and who usually holds it. Saying it again changes nothing.</summary>
    public void Found(string post, ActorOrigin usual)
    {
        ActorId who = ledger.Know(usual);
        if (!posts.TryGetValue(post, out Post? found)) posts.Add(post, new Post(who));
        else if (found.Usual != who) posts[post] = new Post(who) { StandIn = found.StandIn };
    }

    /// <summary>Which posts somebody holds, or would if they could.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        foreach ((string post, Post one) in posts)
        {
            ActorId? holds = Holder(post);
            if (holds == of.Who) of.Add(About.Does, $"holds the post '{post}'{(one.Usual == of.Who ? "" : $", standing in for {of.Name(one.Usual)}")}");
            else if (one.Usual == of.Who) of.Add(About.Does, $"doesn't hold their post '{post}' now{(holds is ActorId other ? $": {of.Name(other)} does" : "")}");
        }
    }

    public ActorId Usual(string post) => posts[post].Usual;

    /// <summary>Who holds a post now, or null when nobody can.</summary>
    public ActorId? Holder(string post)
    {
        Post found = posts[post];
        ActorId who = found.StandIn is ActorOrigin standIn ? ledger.Know(standIn) : found.Usual;
        return Fills(post, who) ? who : null;
    }

    /// <summary>
    /// Has whoever can't fill their post replaced, and whoever stood in for someone who now can step back. Call it when
    /// someone arrives at a place, when what became of someone or where they are has changed, and when a day has passed.
    /// </summary>
    public void Review()
    {
        foreach ((string name, Post post) in posts)
        {
            ActorId? was = post.StandIn is ActorOrigin stood ? ledger.Know(stood) : post.Usual;
            if (Fills(name, post.Usual))
            {
                if (post.StandIn is null) continue;
                post.StandIn = null;
                rules.Changed(name, was, post.Usual);
                continue;
            }
            if (post.StandIn is not null && Fills(name, was.Value)) continue;
            if (rules.StandIn(name, was.Value) is not ActorOrigin next || post.StandIn == next) continue;
            post.StandIn = next;
            rules.Changed(name, was, ledger.Know(next));
        }
    }

    public IReadOnlyList<PostEntry> Read() =>
        [.. posts.Where(post => post.Value.StandIn is not null).OrderBy(post => post.Key, StringComparer.Ordinal).Select(post => new PostEntry(post.Key, post.Value.StandIn!))];

    /// <summary>Takes up saved stand-ins, once the game has founded the posts.</summary>
    public void Restore(IEnumerable<PostEntry> entries)
    {
        foreach (PostEntry entry in entries)
        {
            if (!posts.TryGetValue(entry.Post, out Post? post)) continue;
            // Known from here on, for the save of the people leaves out whoever is as they were, and asking who holds a post makes nobody known.
            ledger.Know(entry.StandIn);
            post.StandIn = entry.StandIn;
        }
    }

    private bool Fills(string post, ActorId who) => rules.Fills(post, who, ledger.AtHome(who));
}
