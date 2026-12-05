namespace D3skPaste.Core.Seams;

/// <summary>Where a module adds its services; the host (row 51) adapts this to its container.</summary>
public interface IModuleServices
{
    void AddSingleton<TService>(Func<IServiceProvider, TService> factory)
        where TService : class;
}

/// <summary>
/// One unit of the app. Each module lives in a <c>*Module.cs</c> file of its own folder, listed once in
/// <c>CoreModule</c> or <c>PlatformModule</c>; the owning row fills its stub and never edits the list.
/// </summary>
public interface IModule
{
    string Name { get; }

    void Register(IModuleServices services);
}
