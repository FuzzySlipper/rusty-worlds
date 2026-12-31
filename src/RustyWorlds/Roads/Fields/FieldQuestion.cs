namespace RustyWorlds.Roads;

/// <summary>
/// A question for ways over fields and roads that is worked out a bit at a time, from <see cref="FieldNetwork.Ask"/>. When ground or rules change on the way, it
/// begins again with them.
/// </summary>
public sealed class FieldQuestion
{
    private readonly Func<IEnumerator<RouteChoices?>> begin;
    private readonly Func<State> look;
    private State begunWith;
    private IEnumerator<RouteChoices?>? work;

    internal FieldQuestion(Func<IEnumerator<RouteChoices?>> begin, Func<State> look) => (this.begin, this.look) = (begin, look);

    /// <summary>The ground and the rules that a part of the work was done with.</summary>
    internal readonly record struct State(bool MayUseField, ulong Ground, ulong Policy, int Laid, bool Current);

    /// <summary>The ways found, or null while the question isn't worked out.</summary>
    public RouteChoices? Answer { get; private set; }

    /// <summary>
    /// Works on, for about <paramref name="searches"/> searches over the ground, and says whether <see cref="Answer"/> is there. The first step also lays whatever
    /// of the ground isn't laid yet; <see cref="FieldNetwork.PrepareStep"/> does that in steps of its own beforehand.
    /// </summary>
    public bool Step(int searches = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(searches, 1);
        for (int i = 0; i < searches && Answer is null; i++)
        {
            if (work is null || look() != begunWith) work = begin();
            if (!work.MoveNext()) throw new InvalidOperationException("The question ended without an answer.");
            begunWith = look();
            Answer = work.Current;
        }
        return Answer is not null;
    }
}
