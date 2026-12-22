using Nuqla.Application.Common;

namespace Nuqla.IntegrationTests;

public sealed class CodeWaitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_first_code_needs_no_wait() => Assert.Null(AppFault.CodeWait([], Now));

    [Fact]
    public void The_next_code_waits_for_the_rest_of_the_minute()
    {
        Assert.Equal(TimeSpan.FromSeconds(45), AppFault.CodeWait([Now.AddSeconds(-15)], Now));
        Assert.Null(AppFault.CodeWait([Now.AddSeconds(-60)], Now));
    }

    [Fact]
    public void After_five_codes_the_wait_lasts_until_the_oldest_is_an_hour_old()
    {
        var sent = Enumerable.Range(1, 5).Select(i => Now.AddMinutes(-10 * i)).ToArray();
        Assert.Equal(TimeSpan.FromMinutes(10), AppFault.CodeWait(sent, Now));
        var fault = AppFault.TooMany("wait", TimeSpan.FromSeconds(0.2));
        Assert.Equal((429, 1), (fault.Status, fault.RetryAfterSeconds));
    }
}
