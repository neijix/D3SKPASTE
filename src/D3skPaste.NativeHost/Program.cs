[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("D3skPaste.NativeHost.Tests")]

namespace D3skPaste.NativeHost;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        // stdout belongs to the frames: anything a library prints goes to stderr, never into the browser's pipe.
        var stdout = Console.OpenStandardOutput();
        Console.SetOut(Console.Error);
        AppDomain.CurrentDomain.UnhandledException += static (_, _) => Environment.Exit(1);

        try
        {
            return await HostRunner.RunAsync(args, Console.OpenStandardInput(), stdout, HostSettings.Production(), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Nothing a failure says is worth showing; the browser gets one typed frame.
            try
            {
                await StdioFraming.WriteAsync(stdout, HostRunner.ErrorFrame(Contracts.ErrorCode.Internal), CancellationToken.None).ConfigureAwait(false);
            }
            catch (IOException)
            {
            }

            return 1;
        }
    }
}
