using NUnit.Framework;

namespace AslHelp.Engines.Measuring.Cli.Tests;

public sealed class MeasureErrorTests
{
    // An error without a cause has its message alone.
    [Test]
    public void Message_NoCause_IsTheMessage()
    {
        Assert.That(new MeasureError("The server exited.").Message, Is.EqualTo("The server exited."));
    }

    // The cause comes after the message, because a dead server makes the search fail and the exit is the reason.
    [Test]
    public void Message_Cause_PutsTheCauseAfterTheMessage()
    {
        Assert.That(
            new MeasureError("The server exited.", new MeasureError("The search failed.")).Message,
            Is.EqualTo("The server exited. The search failed."));
    }

    // A cause with braces stays as it was, because the cause doesn't go through a format.
    [Test]
    public void Message_CauseWithPlaceholders_KeepsTheCause()
    {
        Assert.That(new MeasureError("The read failed.", new MeasureError("Can't read {0} or {x}.")).Message, Does.EndWith(" Can't read {0} or {x}."));
    }
}
