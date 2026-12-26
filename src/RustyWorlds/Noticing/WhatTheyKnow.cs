using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace RustyWorlds.Noticing;

/// <summary>Has everything somebody knows told when a developer asks about them, the latest first.</summary>
/// <param name="knowledge">What anybody knows.</param>
/// <param name="holder">Under which name somebody's knowledge is kept, or null for whoever has none.</param>
public sealed class WhatTheyKnow(Knowledge knowledge, Func<ActorId, string?> holder) : IExplains
{
    public void Explain(Inspected of)
    {
        if (holder(of.Who) is not string name) return;
        foreach (string line in knowledge.Tell(name, of.Now)) of.Add(About.Knows, line);
    }
}
