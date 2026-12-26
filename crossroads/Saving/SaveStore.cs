using Rusty.Engine;
using Rusty.Engine.Persistence;

namespace Crossroads.Saving;

/// <summary>Where saved games are kept, each under the name of its slot. What was there before stays until the new one is written whole.</summary>
internal interface ISaveStore : IDisposable
{
    /// <summary>Whether what is written here is still there when the program has ended.</summary>
    bool Lasts { get; }

    byte[]? Read(string slot);

    /// <summary>Begins to write, beside the game.</summary>
    void Begin(string slot, byte[] save);

    /// <summary>Whether what was begun last is written, or null while it is under way.</summary>
    bool? Written { get; }

    /// <summary>Writes something small beside the game. Nobody asks whether that worked.</summary>
    void Note(string name, byte[] what);

    /// <summary>Writes, and comes back once it is done. False when it couldn't be.</summary>
    bool Write(string slot, byte[] save);
}

/// <summary>In memory, for a game without a window: its script plays it again, and must find the same saves each time.</summary>
internal sealed class InMemory : ISaveStore
{
    private readonly Dictionary<string, byte[]> slots = [];

    public bool Lasts => false;
    public byte[]? Read(string slot) => slots.GetValueOrDefault(slot);
    public void Begin(string slot, byte[] save) => slots[slot] = save;
    public void Note(string name, byte[] what) => slots[name] = what;
    public bool? Written => true;

    public bool Write(string slot, byte[] save)
    {
        Begin(slot, save);
        return true;
    }

    public void Dispose() { }
}

/// <summary>
/// On the disk, by the Engine. It writes what is begun on a thread of its own, puts the new file in the place of the old one only once it
/// is whole, and finishes what is under way when the game closes.
/// </summary>
internal sealed class OnDisk : ISaveStore
{
    private readonly IPersistenceService disk;
    private readonly PersistenceStore store;
    private ulong ticket;

    private OnDisk(IPersistenceService disk, PersistenceStore store) => (this.disk, this.store) = (disk, store);

    /// <summary>Null where the Engine was given no folder to keep anything in.</summary>
    internal static OnDisk? Open(IEngineContext engine)
    {
        try
        {
            return new(engine.Persistence, engine.Persistence.OpenStore(new PersistenceOpenRequest("crossroads/saves")));
        }
        catch (EngineCallException)
        {
            return null;
        }
    }

    public bool Lasts => true;

    public byte[]? Read(string slot)
    {
        try
        {
            using PersistenceBlob blob = disk.Load(new PersistenceLoadRequest(store, slot));
            return disk.DescribeBlob(blob).Present ? disk.ReadBlobBytes(blob).ToArray() : null;
        }
        catch (EngineCallException)
        {
            return null;
        }
    }

    public void Begin(string slot, byte[] save) => ticket = disk.Save(new PersistenceSaveRequest(store, slot, PersistenceRevisionGuard.Any, 0, save, true)).Ticket;
    public void Note(string name, byte[] what) => disk.Save(new PersistenceSaveRequest(store, name, PersistenceRevisionGuard.Any, 0, what, true));

    public bool? Written
    {
        get
        {
            PersistenceSaveReadout now = disk.ReadSaves(store);
            return now.Finished < ticket ? null : now.LastFailed != ticket;
        }
    }

    public bool Write(string slot, byte[] save)
    {
        try
        {
            return disk.Save(new PersistenceSaveRequest(store, slot, PersistenceRevisionGuard.Any, 0, save)).Outcome == PersistenceSaveOutcome.Saved;
        }
        catch (EngineCallException)
        {
            return false;
        }
    }

    public void Dispose() => store.Dispose();
}
