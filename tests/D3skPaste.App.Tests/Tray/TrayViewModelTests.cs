using D3skPaste.App.Tray;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;

namespace D3skPaste.App.Tests.Tray;

public class TrayViewModelTests
{
    private sealed class Actions : ITrayActions
    {
        public List<string> Calls { get; } = [];

        public Exception? Fail { get; set; }

        public void OpenPreview() => Do("preview");

        public void OpenSettings() => Do("settings");

        public void Quit() => Do("quit");

        private void Do(string name)
        {
            Calls.Add(name);
            if (Fail is not null)
            {
                throw Fail;
            }
        }
    }

    private sealed class Autostart(AutostartState state) : IAutostart
    {
        public AutostartState State { get; set; } = state;

        public Exception? Fail { get; set; }

        public AutostartState GetState() => State;

        public void SetEnabled(bool enabled)
        {
            if (Fail is not null)
            {
                throw Fail;
            }

            State = enabled ? AutostartState.On : AutostartState.Off;
        }
    }

    private static (TrayViewModel Vm, Actions Actions, Autostart Auto) Make(AutostartState state = AutostartState.Off)
    {
        var actions = new Actions();
        var auto = new Autostart(state);
        return (new TrayViewModel(actions, auto, "1.2.3"), actions, auto);
    }

    [Fact]
    public void Commands_call_the_actions()
    {
        var (vm, actions, _) = Make();

        vm.PreviewCommand.Execute(null);
        vm.SettingsCommand.Execute(null);
        vm.QuitCommand.Execute(null);

        Assert.Equal(["preview", "settings", "quit"], actions.Calls);
        Assert.False(vm.HasError);
    }

    [Fact]
    public void Shows_the_version()
    {
        Assert.Equal("D3SKPASTE 1.2.3", Make().Vm.VersionText);
    }

    [Theory]
    [InlineData(AutostartState.On, true)]
    [InlineData(AutostartState.Off, false)]
    [InlineData(AutostartState.Stale, false)]
    public void Start_at_login_reflects_the_state(AutostartState state, bool expected)
    {
        Assert.Equal(expected, Make(state).Vm.StartAtLogin);
    }

    [Fact]
    public void Toggle_turns_start_at_login_on_then_off()
    {
        var (vm, _, auto) = Make();

        vm.ToggleStartAtLoginCommand.Execute(null);
        Assert.Equal(AutostartState.On, auto.State);
        Assert.True(vm.StartAtLogin);

        vm.ToggleStartAtLoginCommand.Execute(null);
        Assert.Equal(AutostartState.Off, auto.State);
        Assert.False(vm.StartAtLogin);
    }

    [Fact]
    public void Toggle_repairs_a_stale_entry()
    {
        var (vm, _, auto) = Make(AutostartState.Stale);

        vm.ToggleStartAtLoginCommand.Execute(null);

        Assert.Equal(AutostartState.On, auto.State);
        Assert.True(vm.StartAtLogin);
    }

    [Fact]
    public void A_typed_failure_shows_its_message_and_action_then_clears()
    {
        var (vm, actions, _) = Make();
        actions.Fail = new AppException(ErrorCode.PortInUse);

        vm.PreviewCommand.Execute(null);

        var expected = AppErrors.Of(ErrorCode.PortInUse);
        Assert.True(vm.HasError);
        Assert.Contains(expected.Message, vm.ErrorMessage);
        Assert.Contains(expected.Action, vm.ErrorMessage);

        actions.Fail = null;
        vm.PreviewCommand.Execute(null);
        Assert.False(vm.HasError);
    }

    [Fact]
    public void An_unexpected_failure_shows_the_generic_error_without_its_text()
    {
        var (vm, actions, _) = Make();
        actions.Fail = new InvalidOperationException("secret-path C:/Example/x");

        vm.SettingsCommand.Execute(null);

        Assert.Contains(AppErrors.Of(ErrorCode.Internal).Message, vm.ErrorMessage);
        Assert.DoesNotContain("secret-path", vm.ErrorMessage);
    }

    [Fact]
    public void A_failing_autostart_shows_the_error_and_keeps_the_real_state()
    {
        var (vm, _, auto) = Make();
        auto.Fail = new IOException("denied");

        vm.ToggleStartAtLoginCommand.Execute(null);

        Assert.True(vm.HasError);
        Assert.False(vm.StartAtLogin);
    }
}
