using System.Numerics;
using RustyWorlds.Playing;

namespace RustyWorlds.Maps;

/// <summary>
/// The map that the player has open: which one, which part of it, and the spot on it that they mean. Whatever the map is of, they move about it
/// and zoom in the same way. Moving with keys or a stick takes the cross along. A click sets the cross and leaves the map where it is.
/// <para>What is written on a mark, and whether one is taken out, is asked here too. Whoever goes back ends that first, and only then
/// closes the map.</para>
/// <para>It takes no time in the world and changes nothing there. What the world does behind it the game says (<see cref="Time.PlayTime.Screen(string, Func{bool}, Time.Behind)"/>).</para>
/// </summary>
public sealed class MapView(MapBook book)
{
    /// <summary>How much of the shorter side of the view one zoom takes away, and the least there is to see across, in metres.</summary>
    private const float ZoomBy = 1.4f, Least = 6;

    /// <summary>How far a tap moves the map, and a second of holding, as shares of what is seen across.</summary>
    private const float Tap = .04f, Second = .9f;

    /// <summary>How near the cross something has to be to be meant, as a share of what is seen across.</summary>
    private const float Reach = .045f;

    private readonly List<MapPoint> all = [];
    private Vector2 held, stick;
    private float heldFor;
    private int word;

    public MapBook Book => book;
    public bool IsOpen { get; private set; }

    /// <summary>The map they look at. Only while it is open.</summary>
    public MapSheet Sheet { get; private set; } = new("", "", default, default);

    /// <summary>The middle of what they see, and the spot they mean, X to the east and Y to the south, in the map's coordinates.</summary>
    public Vector2 Centre { get; private set; }
    public Vector2 Cross { get; private set; }

    /// <summary>How many metres they see across the shorter side.</summary>
    public float Across { get; private set; }

    /// <summary>Whether they hold the map with the pointer and pull it along. The page moves it meanwhile, and says where it is when they let go.</summary>
    public bool IsDragged { get; private set; }

    /// <summary>Whether they are writing on a mark, and on which when it is one that was there already.</summary>
    public bool IsWriting { get; private set; }
    public int? Writes { get; private set; }

    /// <summary>What stands on the mark if they type nothing, while they write.</summary>
    public string Ready => book.Rules.Words.Count == 0 ? "" : book.Rules.Words[word];

    /// <summary>The mark they are asked about, whether it shall go, or null.</summary>
    public int? Asks { get; private set; }

    /// <summary>Everything there is to point to on this map, as of the last <see cref="Look"/>.</summary>
    public IReadOnlyList<MapPoint> Shown => all;

    /// <summary>What lies at the cross, the nearest to it, or null.</summary>
    public MapPoint? Chosen
    {
        get
        {
            MapPoint? nearest = null;
            float least = Across * Reach;
            foreach (MapPoint one in all)
                if (Vector2.Distance(Flat(one.At), Cross) is var off && off <= least) (nearest, least) = (one, off);
            return nearest;
        }
    }

    /// <summary>Opens the map they are on, where they are. Why there is none, or null.</summary>
    public Refusal? Open()
    {
        MapPlace here = book.Rules.Here;
        if (book.Sheet(here.Map) is not MapSheet sheet) return new(RefusalKind.AgainstTheRules, book.Rules.WhyNone);
        IsOpen = true;
        Turn(sheet);
        return null;
    }

    /// <summary>Opens one of their maps by its name, or turns to it.</summary>
    public Refusal? Open(string map)
    {
        if (book.Sheet(map) is not MapSheet sheet) return new(RefusalKind.AgainstTheRules, $"You have no map '{map}'.");
        IsOpen = true;
        Turn(sheet);
        return null;
    }

    public void Close()
    {
        (IsOpen, held, stick) = (false, default, default);
        End();
    }

    /// <summary>One step back: from what they are in the middle of, and otherwise out of the map.</summary>
    public void Back()
    {
        if (IsDragged || IsWriting || Asks is not null) End();
        else Close();
    }

    /// <summary>The next of their maps, or the one before.</summary>
    public Refusal? Other(int by)
    {
        if (!IsOpen || IsWriting) return null;
        IReadOnlyList<MapSheet> maps = book.Rules.Maps;
        if (maps.Count < 2) return new(RefusalKind.AgainstTheRules, "You have no other map.");
        int at = 0;
        while (at < maps.Count && maps[at].Id != Sheet.Id) at++;
        Turn(maps[((at + by) % maps.Count + maps.Count) % maps.Count]);
        return null;
    }

    private void Turn(MapSheet sheet)
    {
        End();
        bool same = Sheet.Id == sheet.Id && Across > 0;
        Sheet = sheet;
        Gather();
        (Vector2 least, Vector2 most) = Whole(points: false);
        MapPlace here = book.Rules.Here;
        // Of a map of somewhere else they see all there is.
        Centre = Cross = here.Map == sheet.Id ? Flat(here.Feet) : (least + most) / 2;
        float size = MathF.Max(MathF.Max(most.X - least.X, most.Y - least.Y) * 1.1f, Least);
        if (!same) Across = here.Map == sheet.Id ? MathF.Min(size, 60) : size;
    }

    /// <summary>Takes in what has changed on the map while it is open. Given at every update.</summary>
    public void Look()
    {
        if (!IsOpen) return;
        if (book.Sheet(Sheet.Id) is not MapSheet sheet)
        {
            Close();
            return;
        }
        Sheet = sheet;
        Gather();
        // What they were asked about, or wrote on, may be gone by now.
        if (Asks is int asks && !Has(asks) || Writes is int writes && !Has(writes)) End();

        bool Has(int number)
        {
            foreach (MapPoint one in all) if (one.Mark == number) return true;
            return false;
        }
    }

    private void Gather()
    {
        all.Clear();
        book.All(Sheet.Id, all);
    }

    /// <summary>A direction is held down or let go, by keys. A tap moves the map a little, and holding it moves on.</summary>
    /// <param name="right">1 to the right, -1 to the left.</param>
    /// <param name="down">1 down, -1 up.</param>
    /// <param name="isDown">Whether it goes down or comes up.</param>
    public void Press(int right, int down, bool isDown)
    {
        Vector2 way = new(right, down);
        if (!isDown)
        {
            if (Vector2.Dot(held, way) > 0) held -= way;
            return;
        }
        if (!IsOpen) return;
        if (IsWriting)
        {
            Word(right != 0 ? right : down);
            return;
        }
        (held, heldFor) = (Vector2.Clamp(held + way, -Vector2.One, Vector2.One), 0);
        Go(way * Tap);
    }

    /// <summary>The stick as it is pushed now, up is Y above 0.</summary>
    public void Push(Vector2 by) => stick = IsOpen && !IsWriting ? new(by.X, -by.Y) : default;

    /// <summary>Goes on in the direction that is held. Given at every update.</summary>
    public void Step(float seconds)
    {
        if (!IsOpen || IsWriting) return;
        heldFor += seconds;
        // A tap is over before the map begins to run.
        Vector2 way = stick + (heldFor > .25f ? held : default);
        if (way != Vector2.Zero) Go(way * Second * seconds);
    }

    /// <summary>Everything that was held ends, because the keys belong to something else.</summary>
    public void LetGo() => (held, stick) = (default, default);

    private void Go(Vector2 share)
    {
        Asks = null;
        Vector2 to = Within(Centre + share * Across);
        // The cross may have been left behind outside of what they see, when they pulled the map along with the pointer.
        bool seen = Vector2.Abs(Cross - Centre) is var off && off.X < Across && off.Y < Across / 2;
        Cross = Within(seen ? Cross + (to - Centre) : to);
        Centre = to;
    }

    /// <summary>They pull the map along with the pointer, or are done with it.</summary>
    /// <param name="centre">Where its middle has come to, when they let go of it, or null as they begin.</param>
    public void Drag(Vector2? centre)
    {
        if (!IsOpen || centre is not null && !IsDragged) return;
        Asks = null;
        IsDragged = centre is null;
        if (centre is Vector2 to && float.IsFinite(to.X) && float.IsFinite(to.Y)) Centre = Within(to);
    }

    /// <summary>Zooms in, or out.</summary>
    /// <param name="steps">How many steps nearer, or further off when it is less than 0.</param>
    /// <param name="about">What stays where it is in the view, such as what the pointer is on, or null for the cross.</param>
    public void Zoom(int steps, Vector2? about = null)
    {
        if (!IsOpen || IsDragged) return;
        Vector2 stays = about ?? Cross;
        (Vector2 least, Vector2 most) = Whole(points: true);
        float to = Math.Clamp(Across * MathF.Pow(ZoomBy, -steps), Least, MathF.Max(Least, MathF.Max(most.X - least.X, most.Y - least.Y) * 1.25f));
        Centre = Within(stays + (Centre - stays) * (to / Across));
        Across = to;
    }

    /// <summary>A click on the map: they mean that spot, or what lies there.</summary>
    public void Point(Vector2 at)
    {
        if (!IsOpen || !float.IsFinite(at.X) || !float.IsFinite(at.Y)) return;
        End();
        Cross = Within(at);
    }

    /// <summary>They mean one of what there is to point to.</summary>
    /// <param name="id">Which one it is.</param>
    /// <param name="follow">Whether the map goes there. After a click on it, it stays where it is.</param>
    public Refusal? Point(string id, bool follow = true)
    {
        foreach (MapPoint one in all)
        {
            if (one.Id != id) continue;
            End();
            Cross = Flat(one.At);
            if (follow) Centre = Cross;
            return null;
        }
        return new(RefusalKind.Changed, "It isn't on the map any more.");
    }

    /// <summary>Begins to write: on the mark of their own at the cross, or on a new one there. While they write, this puts it there.</summary>
    /// <param name="words">What they have typed, or null for what stands ready (<see cref="Ready"/>).</param>
    public Refusal? Mark(string? words = null)
    {
        if (!IsOpen) return null;
        if (!IsWriting)
        {
            Asks = null;
            Writes = Chosen?.Mark;
            (IsWriting, IsDragged, word) = (true, false, 0);
            LetGo();
            return null;
        }
        if (string.IsNullOrWhiteSpace(words)) words = Ready;
        // On a map one sees no heights. Where they stand it is theirs, and elsewhere that of the ground they stand on.
        Refusal? no = Writes is int number ? book.Change(number, words) : book.Add(Sheet.Id, new(Cross.X, book.Rules.Here is { } here && here.Map == Sheet.Id ? here.Feet.Y : 0, Cross.Y), words);
        if (no is not null) return no;
        End();
        Gather();
        return null;
    }

    /// <summary>Another of the words that stand ready.</summary>
    public void Word(int by)
    {
        int count = book.Rules.Words.Count;
        if (IsWriting && count > 0) word = ((word + by) % count + count) % count;
    }

    /// <summary>Asks whether the mark of their own at the cross shall go, and the second time takes it out.</summary>
    public Refusal? TakeOut()
    {
        if (!IsOpen || IsWriting) return null;
        if (Asks is int number)
        {
            Asks = null;
            Refusal? no = book.Remove(number);
            Gather();
            return no;
        }
        if (Chosen is not MapPoint one) return new(RefusalKind.AgainstTheRules, "There is no mark there.");
        if (one.Mark is not int own) return new(RefusalKind.AgainstTheRules, $"{one.Name} isn't a mark of yours.");
        Asks = own;
        return null;
    }

    /// <summary>What lies at the cross, or what they are asked, in a sentence.</summary>
    public string Said
    {
        get
        {
            if (!IsOpen) return "";
            if (Asks is int number)
                foreach (MapPoint one in all) if (one.Mark == number) return $"Take out '{one.Name}'?";
            if (IsWriting) return Writes is null ? "What shall stand there?" : "What shall stand there instead?";
            if (Chosen is not MapPoint at) return "";
            MapPlace here = book.Rules.Here;
            return here.Map == Sheet.Id ? $"{at.Name}, {Bearing.Of(at.At - here.Feet, here.Yaw) switch { { Far: < 1 } => "where you are", var way => $"{Distance.Say(way.Far)}, {way.Wind}" }}" : at.Name;
        }
    }

    private void End() => (IsDragged, IsWriting, Writes, Asks) = (false, false, null, null);

    /// <summary>All that is on the map: what is drawn, what has been seen, where they are, and what there is to point to.</summary>
    private (Vector2 Least, Vector2 Most) Whole(bool points)
    {
        (Vector2 least, Vector2 most) = Sheet.Least == Sheet.Most ? (new(float.PositiveInfinity), new(float.NegativeInfinity)) : (Sheet.Least, Sheet.Most);
        if (book.Seen(Sheet.Id)?.Bounds is var (from, to)) (least, most) = (Vector2.Min(least, from), Vector2.Max(most, to));
        MapPlace here = book.Rules.Here;
        if (here.Map == Sheet.Id) Takes(Flat(here.Feet));
        if (points) foreach (MapPoint one in all) Takes(Flat(one.At));
        return least.X <= most.X ? (least, most) : (default, default);

        void Takes(Vector2 point) => (least, most) = (Vector2.Min(least, point), Vector2.Max(most, point));
    }

    private Vector2 Within(Vector2 point)
    {
        (Vector2 least, Vector2 most) = Whole(points: true);
        return Vector2.Clamp(point, least, most);
    }

    private static Vector2 Flat(Vector3 at) => new(at.X, at.Z);
}
