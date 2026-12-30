using RustyWorlds.Reading;

namespace Crossroads.Street;

/// <summary>What there is to read in the street: a book in the inn, two notices on the board, and what the well has told.</summary>
/// <param name="told">What the well has said so far, by the name the journal has for it.</param>
internal sealed class StreetTexts(Func<string, Text?> told) : IJournalRules
{
    private const string Notices = "Notices", Books = "Books";
    internal const string FromTheWell = "From the well";

    internal static readonly Text
        Gate = new("gate-notice", "About the gate", "Keep the gate down. There is a fox about.") { Under = Notices },
        Bag = new("bag-notice", "About a bag", "Whoever left a bag in the street, please come for it.") { Under = Notices },
        Tides = new("tides", "The causeway and its tides", """
            To whoever sleeps in this room.

            I kept the causeway for thirty-one years, and every year somebody asked me the same thing: when is it safe to cross? There is a short answer and a long one. The short answer is painted on the post at the near end, and the sea washes it off each winter. So here is the long one.
            §
            OF THE WATER

            The tide comes in twice between one morning and the next, and it goes out as often. That much every child knows. What the child doesn't know is that it comes a little later each day, by most of an hour. Whoever crossed dry at noon on Monday, and thinks to do the same at noon on Thursday, will do it swimming.

            It doesn't come from the front, as you would expect, with waves that you can see and run from. It comes from both sides and from beneath. First the sand shines. Then there is a thread of water in the ruts, no wider than a bootlace, and you think nothing of it. When the thread is as wide as your hand, you have as long as it takes to boil an egg.

            Twice in a month, when the moon is full and when there is none, the water comes higher than at any other time and goes out further. On those days the stones at the bend lie bare, and people go out to look at them. I have fetched eleven of these people back. There were twelve.
            §
            OF THE ROAD

            The road is as old as the wall, and built by the same hands. The big stones in the middle are good. Those at the edges were put in later, and lie on nothing. Keep to the middle, also when a wagon comes. The wagon will stop. I have never known one that didn't, whatever its driver shouted.

            There are forty posts. Count them. In fog you see one, and if you are lucky the next, and it is a great comfort to know that it is the twenty-third. If you have counted wrong, stay where you are and listen. On the land side you hear the mill, and on the other side nothing at all.

            Don't follow a light. It is either somebody who is as lost as you are, or somebody who would like you to be.
            §
            OF THE PEOPLE WHO CROSS

            Those who sell fish cross early, and those who buy it cross late, and I have never understood how any fish were sold.

            The priest crossed every Sunday for nineteen years without once looking at the water. When I asked him about it he said that he was in good hands. They were mine. I had been walking behind him the whole time with a rope.

            The best walker I ever saw was a cow. She belonged to the miller, and went over by herself each spring for the grass on the island. She waited at the first post until the sand had stopped shining, and not a moment longer. In the autumn she came back. Nobody taught her any of this, and nobody ever had to fetch her.

            So this is my long answer: when is it safe to cross? When the cow goes.
            §
            There were more pages here once. They have been torn out, and by the look of the hearth it was a cold winter.
            """.Replace("\r", "").Replace("\n§\n", "\f")) { By = "the last keeper of the causeway", Under = Books };

    private static readonly Text[] all = [Gate, Bag, Tides];

    public Text? Find(string id) => Array.Find(all, one => one.Id == id) ?? told(id);
    public IReadOnlyList<string> Headings { get; } = [Notices, Books, FromTheWell];
}
