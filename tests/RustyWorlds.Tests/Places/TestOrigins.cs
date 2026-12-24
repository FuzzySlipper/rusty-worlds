using Rusty.Engine;

namespace RustyWorlds.Tests.Places;

/// <summary>Origins without the Engine, for a test that decides whether a move is refused.</summary>
internal sealed class TestOrigins : IWorldOriginService
{
    private readonly Dictionary<SpatialSession, (long X, long Y, long Z)> origins = [];
    private readonly Dictionary<ulong, (SpatialSession Session, long X, long Y, long Z)> prepared = [];
    private ulong last;

    internal bool RefusesToPrepare { get; set; }
    internal bool RefusesToCommit { get; set; }

    /// <summary>How many moves are ready and neither made nor called off.</summary>
    internal int Ready => prepared.Count;

    internal static SpatialSession Session() => new(default, () => { });

    public WorldOriginPrepared Prepare(WorldOriginPrepareRequest request)
    {
        if (RefusesToPrepare) throw new EngineCallException("prepare", "It was refused.", 1);
        ulong own = ++last;
        prepared.Add(own, (request.Session, request.TargetCellX, request.TargetCellY, request.TargetCellZ));
        return new WorldOriginPrepared(new WorldOriginPreparedHandle(own), () => prepared.Remove(own));
    }

    public WorldOriginReadout Read(WorldOriginReadRequest request)
    {
        (long x, long y, long z) = origins.GetValueOrDefault(request.Session);
        return new WorldOriginReadout(x, y, z, 0, 16_384, 0, 0);
    }

    public WorldOriginPreparedResult ReadPrepared(WorldOriginPreparedReadRequest request) => throw new NotSupportedException();

    public WorldOriginCommitReceipt Commit(WorldOriginCommitRequest request)
    {
        if (RefusesToCommit) throw new EngineCallException("commit", "It was refused.", 1);
        (SpatialSession session, long x, long y, long z) = prepared[request.Prepared.Handle.Value];
        (long X, long Y, long Z) was = origins.GetValueOrDefault(session);
        origins[session] = (x, y, z);
        return new WorldOriginCommitReceipt(0, 1, was.X, was.Y, was.Z, x, y, z, 0, 0, 0, 0, 16_384);
    }
}
