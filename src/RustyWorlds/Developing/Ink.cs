using Rusty.Engine;

namespace RustyWorlds.Developing;

/// <summary>The colours of what is drawn for a developer, so that the same one means the same in every overlay.</summary>
public static class Ink
{
    /// <summary>What is as it should be, open or within reach.</summary>
    public static Color Fine { get; } = new(.15f, .9f, .25f, 1);

    /// <summary>What is shut, refused or wrong.</summary>
    public static Color Refused { get; } = new(1, .12f, .08f, 1);

    /// <summary>What takes no part now, or is out of reach.</summary>
    public static Color Quiet { get; } = new(.62f, .62f, .7f, 1);

    /// <summary>A question somebody asks, such as which way to go, and its answer.</summary>
    public static Color Asked { get; } = new(.1f, .8f, 1, 1);

    public static Color People { get; } = new(1, .8f, .1f, 1);

    /// <summary>The room that something takes.</summary>
    public static Color Room { get; } = new(.25f, .45f, 1, 1);

    /// <summary>What is about to happen.</summary>
    public static Color Coming { get; } = new(1, .45f, .05f, 1);
}
