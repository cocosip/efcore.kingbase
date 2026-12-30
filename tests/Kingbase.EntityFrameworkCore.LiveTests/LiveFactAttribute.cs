using System.Runtime.CompilerServices;
using Xunit;

namespace Kingbase.EntityFrameworkCore.LiveTests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (Environment.GetEnvironmentVariable("KINGBASE_RUN_LIVE_TESTS") != "1")
        {
            Skip = "Live Kingbase tests are opt-in: set KINGBASE_RUN_LIVE_TESTS=1 and configure User Secrets.";
        }
    }
}
