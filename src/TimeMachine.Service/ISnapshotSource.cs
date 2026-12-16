using TimeMachine.Core;

namespace TimeMachine.Service;

/// <summary>Talks to the Volume Shadow Copy service. Every call needs admin rights.</summary>
public interface ISnapshotSource
{
    /// <summary>All shadow copies on local drive-letter volumes, oldest first. <see cref="Snapshot.Owned"/> is false here; the scheduler sets it.</summary>
    IReadOnlyList<Snapshot> List();

    /// <summary>Takes a snapshot of <paramref name="volume"/> ("C:\") and returns its shadow id.</summary>
    string Create(string volume);

    void Delete(string shadowId);

    /// <summary>Makes sure the volume has shadow storage, capped at <paramref name="maxPercent"/> of the volume.</summary>
    void EnsureStorage(string volume, int maxPercent);

    /// <summary>Space used by saves, per volume that has a storage area.</summary>
    IReadOnlyList<VolumeStorage> Storage();
}
