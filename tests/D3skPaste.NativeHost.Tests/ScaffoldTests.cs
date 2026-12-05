using System.Reflection;

namespace D3skPaste.NativeHost.Tests;

public class ScaffoldTests
{
    [Fact]
    public void Source_runs_build_with_the_dev_identity()
    {
        var identity = typeof(ScaffoldTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "D3skIdentity").Value;

        Assert.Equal("dev", identity);
    }
}
