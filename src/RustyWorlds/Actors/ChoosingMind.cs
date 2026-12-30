using RustyWorlds.Developing;

namespace RustyWorlds.Actors;

/// <summary>
/// A mind that chooses from a list (<see cref="Chooser{T}"/>), for anybody in a <see cref="Roster"/>. It looks when it is time to, and at every other step it wants what it has chosen.
/// </summary>
/// <param name="chooser">What they could do, and what they are at.</param>
/// <param name="sees">What they go by, out of what they know. It is asked only when they look.</param>
/// <param name="wishes">What they want now that they have chosen this: where to go, which way to look, what to do. It is asked at every step, because whoever they are after moves.</param>
public sealed class ChoosingMind<T>(Chooser<T> chooser, Func<Knowing, T> sees, Func<Choice<T>, Knowing, Wish> wishes) : IMind, IExplains
{
    public Chooser<T> Chooser => chooser;

    public Wish Choose(Knowing knowing)
    {
        ArgumentNullException.ThrowIfNull(knowing);
        chooser.Step(knowing.Seconds, knowing, sees);
        return chooser.Chosen is { } chosen ? wishes(chosen, knowing) : default;
    }

    /// <summary>
    /// What is done to them they feel at once, and when a deed of theirs is over they choose anew. That something is about to go off they have to see first. A wish that was refused is no news: they
    /// want it still, until they look again.
    /// </summary>
    public void Told(in News news)
    {
        switch (news.Kind)
        {
            case NewsKind.Hurt or NewsKind.Ready:
                chooser.Happens();
                break;
            case NewsKind.GotUp or NewsKind.Landed or NewsKind.Missed or NewsKind.Used or NewsKind.BrokeOff or NewsKind.Lost or NewsKind.PutAway or NewsKind.Ended:
                chooser.Ends();
                break;
            case NewsKind.AboutToGoOff:
                chooser.Sees();
                break;
        }
    }

    public void Explain(Inspected of) => chooser.Explain(of);
}
