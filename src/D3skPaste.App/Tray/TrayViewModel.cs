using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;

namespace D3skPaste.App.Tray;

/// <summary>The tray menu: Preview, Settings, Start at login, version, Quit. No Avalonia types, so plain xUnit tests it.</summary>
public sealed partial class TrayViewModel : ObservableObject
{
    private readonly ITrayActions _actions;
    private readonly IAutostart _autostart;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private bool _startAtLogin;

    public TrayViewModel(ITrayActions actions, IAutostart autostart, string version)
    {
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _autostart = autostart ?? throw new ArgumentNullException(nameof(autostart));
        VersionText = $"D3SKPASTE {version}";
        StartAtLogin = ReadState();
    }

    public string VersionText { get; }

    /// <summary>True while the last command failed; the menu shows <see cref="ErrorMessage"/>.</summary>
    public bool HasError => ErrorMessage.Length > 0;

    /// <summary>Re-reads the start-at-login state (another run may have changed it).</summary>
    public void Refresh() => Run(() => StartAtLogin = _autostart.GetState() == AutostartState.On);

    /// <summary>Reads the state without touching a shown error.</summary>
    private bool ReadState()
    {
        try
        {
            return _autostart.GetState() == AutostartState.On;
        }
        catch (Exception)
        {
            return false;
        }
    }

    [RelayCommand]
    private void Preview() => Run(_actions.OpenPreview);

    [RelayCommand]
    private void Settings() => Run(_actions.OpenSettings);

    /// <summary>A stale entry counts as off, so toggling it on repairs it.</summary>
    [RelayCommand]
    private void ToggleStartAtLogin()
    {
        Run(() => _autostart.SetEnabled(_autostart.GetState() != AutostartState.On));
        StartAtLogin = ReadState();
    }

    [RelayCommand]
    private void Quit() => Run(_actions.Quit);

    private void Run(Action action)
    {
        try
        {
            action();
            ErrorMessage = string.Empty;
        }
        catch (AppException e)
        {
            ErrorMessage = Describe(e.Error);
        }
        catch (Exception)
        {
            // The exception text is never shown: it may hold a path or an address; the typed error says what to do.
            ErrorMessage = Describe(AppErrors.Of(ErrorCode.Internal));
        }
    }

    private static string Describe(AppError error) => $"{error.Message} {error.Action}";
}
