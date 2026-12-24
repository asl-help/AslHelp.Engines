using AslHelp.Engines.Measuring.Cli.Unreal3;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Tests.Unreal3;

public sealed class UdkMembersTests
{
    private const string Member = "UExample.Member";

    private Dictionary<string, int> _offsets = null!;
    private Dictionary<string, string> _unmeasured = null!;

    [SetUp]
    public void SetUp()
    {
        _offsets = [];
        _unmeasured = [];
    }

    // The only offset that fits becomes the offset of the member.
    [Test]
    public void RecordOnlyFit_OneOffset_AddsTheOffset()
    {
        Record(0x90);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_offsets, Is.EqualTo(new Dictionary<string, int> { [Member] = 0x90 }));
            Assert.That(_unmeasured, Is.Empty);
        }
    }

    // A member without an offset that fits stays unmeasured with the plain reason.
    [Test]
    public void RecordOnlyFit_NoOffset_AddsTheReason()
    {
        Record();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_offsets, Is.Empty);
            Assert.That(_unmeasured, Is.EqualTo(new Dictionary<string, string> { [Member] = "none" }));
        }
    }

    // 2 offsets that fit leave the member unmeasured, with both offsets as hex in the reason.
    [Test]
    public void RecordOnlyFit_TwoOffsets_AddsTheReasonWithBothOffsets()
    {
        Record(0x90, 0xAC);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_offsets, Is.Empty);
            Assert.That(_unmeasured, Is.EqualTo(new Dictionary<string, string> { [Member] = "0x90 and 0xAC" }));
        }
    }

    // An offset of 0 counts as found, because the 1st member of a struct has it.
    [Test]
    public void RecordOnlyFit_OffsetZero_AddsTheOffset()
    {
        Record(0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_offsets, Is.EqualTo(new Dictionary<string, int> { [Member] = 0 }));
            Assert.That(_unmeasured, Is.Empty);
        }
    }

    // The search ends at the 2nd offset that fits, because the reason only has the first 2 and each further offset costs reads.
    [Test]
    public void RecordOnlyFit_EveryOffsetFits_StopsAtTheSecond()
    {
        int tried = 0;

        Record(Enumerable.Range(0x90, 0x100).Where(_ => ++tried > 0));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tried, Is.EqualTo(2));
            Assert.That(_unmeasured, Is.EqualTo(new Dictionary<string, string> { [Member] = "0x90 and 0x91" }));
        }
    }

    private void Record(params IEnumerable<int> fitting)
    {
        UdkMembers.RecordOnlyFit(Member, fitting, "none", static (first, second) => $"{first} and {second}", _offsets, _unmeasured);
    }
}
