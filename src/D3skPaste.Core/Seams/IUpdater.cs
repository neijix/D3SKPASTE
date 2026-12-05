using D3skPaste.Contracts;

namespace D3skPaste.Core.Seams;

public enum UpdateStatus
{
    /// <summary>The updater is left out of this build (public source build).</summary>
    NotInThisBuild,
    Idle,
    Checking,
    UpToDate,
    Available,
    Downloading,
    Verifying,
    Applying,

    /// <summary>The release was unsigned, wrongly signed or damaged; <c>Reason</c> says which.</summary>
    Refused,
    Failed,
}

/// <param name="Progress">0 to 1 while downloading; otherwise null.</param>
/// <param name="Reason">Why a release was refused or the update failed; never a path or a key.</param>
public sealed record UpdateState(
    UpdateStatus Status,
    string CurrentVersion,
    string? AvailableVersion = null,
    double? Progress = null,
    string? Reason = null);

/// <summary>The in-app updater behind a seam, so the app builds without it.</summary>
public interface IUpdater
{
    UpdateState State { get; }

    /// <summary>Raised on every state change, from any thread.</summary>
    event Action<UpdateState>? StateChanged;

    Task<UpdateState> CheckAsync(CancellationToken cancellationToken);

    /// <summary>Downloads, verifies and applies the available release; refused for a dev identity.</summary>
    Task InstallAsync(CancellationToken cancellationToken);
}

/// <summary>The updater of a build without one: always "not in this build".</summary>
public sealed class NullUpdater(string currentVersion) : IUpdater
{
    public UpdateState State { get; } = new(UpdateStatus.NotInThisBuild, currentVersion);

    public event Action<UpdateState>? StateChanged
    {
        add { }
        remove { }
    }

    public Task<UpdateState> CheckAsync(CancellationToken cancellationToken) => Task.FromResult(State);

    public Task InstallAsync(CancellationToken cancellationToken) =>
        throw new AppException(ErrorCode.NotInThisBuild);
}
