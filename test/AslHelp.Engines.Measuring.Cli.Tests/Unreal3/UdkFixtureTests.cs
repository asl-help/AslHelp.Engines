using AslHelp.Engines.Measuring.Cli.Unreal3;
using AslHelp.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Tests.Unreal3;

[TestFixtureSource(nameof(_fixtures))]
public sealed class UdkFixtureTests(
    FakeLayout layout)
{
    private static readonly TestFixtureData[] _fixtures =
    [
        new TestFixtureData(FakeLayout.Expected).SetArgDisplayNames("Expected"),
        new TestFixtureData(FakeLayout.Shifted).SetArgDisplayNames("Shifted"),
    ];

    private static readonly IReadOnlyDictionary<string, UdkTarget> _targets = UdkTargets.ReadFile(TestTargets.Unreal3).Unwrap();

    // Use an address outside every block of the image.
    private static readonly Address _unreadable = new(0x0600_0000);

    private UdkFixture _fixture = null!;
    private FakeImage _image = null!;

    private Address FirstField => _image.Memory.ReadPointer(_fixture.Class + layout.Children).Unwrap();

    private static IReadOnlyList<string> FirstNames => _targets.Values.OfType<UdkNameArrayTarget>().Single().FirstNames;

    [SetUp]
    public void SetUp()
    {
        _image = new FakeImage(layout, FirstNames);

        var names = UdkArrays.FindNames(_image.Memory, FakeImage.Base, _image.Sections, FirstNames).Unwrap();
        var objects = UdkArrays.FindObjects(_image.Memory, FakeImage.Base, _image.Sections, names.Rvas).Unwrap();
        Dictionary<string, int> offsets = [];
        var measured = UdkMembers.Measure(_image.Memory, names, objects, offsets, []).Unwrap();

        _fixture = UdkFixtureCheck.Run(_image.Memory, measured, offsets, NullLogger.Instance).Unwrap();
    }

    // The fields come in chain order without the 2nd one, because the name table doesn't have its id.
    [Test]
    public void NamedFieldsOf_NameUnreadable_SkipsTheField()
    {
        var first = FirstField;
        var second = NextOf(first);
        var third = NextOf(second);
        _image.Memory.WriteInt32(second + layout.Name, -1);
        _image.Memory.WritePointer(third + layout.Next, Address.Zero);

        Assert.That(_fixture.NamedFieldsOf(_fixture.Class), Is.EqualTo([("IntValue", first), ("bFirst", third)]));
    }

    // The fields in front of a damaged link still count.
    [Test]
    public void NamedFieldsOf_LinkUnreadable_EndsAtTheLink()
    {
        var first = FirstField;
        var second = NextOf(first);
        _image.Memory.WritePointer(second + layout.Next, _unreadable);

        Assert.That(_fixture.NamedFieldsOf(_fixture.Class), Is.EqualTo([("IntValue", first), ("BoolValue", second)]));
    }

    // The class World doesn't have any fields, and address 0 stands for a class that wasn't found.
    [Test]
    public void NamedFieldsOf_NoFields_ReturnsNone()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_fixture.NamedFieldsOf(_image.ClassCalled("World")), Is.Empty);
            Assert.That(_fixture.NamedFieldsOf(Address.Zero), Is.Empty);
        }
    }

    // The read of the class World fails at a 1st field that belongs to another class, so no field comes back.
    [Test]
    public void NamedFieldsOf_FirstFieldOfAnotherClass_ReturnsNone()
    {
        var world = _image.ClassCalled("World");
        _image.Memory.WritePointer(world + layout.Children, FirstField);

        Assert.That(_fixture.NamedFieldsOf(world), Is.Empty);
    }

    // Both fields come back when they share a name, like a property and a function of 1 class can.
    [Test]
    public void NamedFieldsOf_TwoFieldsWithOneName_ReturnsBoth()
    {
        var first = FirstField;
        var second = NextOf(first);
        _image.Memory.WriteInt32(second + layout.Name, _image.Memory.Read<int>(first + layout.Name).Unwrap());
        _image.Memory.WritePointer(second + layout.Next, Address.Zero);

        Assert.That(_fixture.NamedFieldsOf(_fixture.Class), Is.EqualTo([("IntValue", first), ("IntValue", second)]));
    }

    private Address NextOf(Address field)
    {
        return _image.Memory.ReadPointer(field + layout.Next).Unwrap();
    }
}
