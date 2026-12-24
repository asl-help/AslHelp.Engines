using AslHelp.Engines.Measuring.Cli.Unreal3;
using AslHelp.Memory;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Tests.Unreal3;

[TestFixtureSource(nameof(_fixtures))]
public sealed class UdkMeasuredObjectsTests(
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

    private FakeImage _image = null!;
    private UdkMeasuredObjects _measured = null!;

    private static IReadOnlyList<string> FirstNames => _targets.Values.OfType<UdkNameArrayTarget>().Single().FirstNames;

    [SetUp]
    public void SetUp()
    {
        _image = new FakeImage(layout, FirstNames);

        var names = UdkArrays.FindNames(_image.Memory, FakeImage.Base, _image.Sections, FirstNames).Unwrap();
        var objects = UdkArrays.FindObjects(_image.Memory, FakeImage.Base, _image.Sections, names.Rvas).Unwrap();

        _measured = UdkMembers.Measure(_image.Memory, names, objects, [], []).Unwrap();
    }

    // Only the exact name of the class counts.
    [TestCase("World", true)]
    [TestCase("world", false)]
    [TestCase("Worl", false)]
    public void ClassNameIs_ObjectOfWorld_ComparesTheExactName(string name, bool expected)
    {
        var world = _measured.ObjectsByBaseName["TheWorld"].Single();

        Assert.That(_measured.ClassNameIs(world, name), Is.EqualTo(expected));
    }

    // The search for the inner property passes null pointers too, so 0 doesn't have a class even when its memory reads.
    [Test]
    public void ClassNameIs_NullObject_ReturnsFalse()
    {
        _image.Memory.Add(Address.Zero, new byte[0x100]);
        _image.Memory.WritePointer(Address.Zero + layout.Class, _image.ClassCalled("World"));

        Assert.That(_measured.ClassNameIs(Address.Zero, "World"), Is.False);
    }

    // The search for the inner property passes any int as a pointer, so the object or its class can be memory that doesn't read.
    [Test]
    public void ClassNameIs_ObjectOrClassUnreadable_ReturnsFalse()
    {
        var world = _measured.ObjectsByBaseName["TheWorld"].Single();
        var otherWorld = _measured.ObjectsByBaseName["OtherWorld"].Single();
        _image.Memory.WritePointer(world + layout.Class, _unreadable);
        _image.Memory.WritePointer(otherWorld + layout.Class, Address.Zero);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_measured.ClassNameIs(_unreadable, "World"), Is.False);
            Assert.That(_measured.ClassNameIs(world, "World"), Is.False);
            Assert.That(_measured.ClassNameIs(otherWorld, "World"), Is.False);
        }
    }

    // The image has a property called Class in front of the class and a spawned object called FixtureData behind the class.
    [TestCase("Class")]
    [TestCase(UdkFixtureCheck.ClassName)]
    public void FindClass_OtherObjectWithTheSameBaseName_ReturnsTheClass(string name)
    {
        Assert.That(_measured.FindClass(name), Is.EqualTo(_image.ClassCalled(name)));
    }

    // Linker is only the name of a property.
    [Test]
    public void FindClass_NameWithoutAClass_ReturnsZero()
    {
        Assert.That(_measured.FindClass("Linker"), Is.EqualTo(Address.Zero));
    }

    // The search compares the case of a name too and returns 0 for a name that no object has.
    [TestCase("fixturedata")]
    [TestCase("NoSuchName")]
    public void FindClass_NameWithoutAnObject_ReturnsZero(string name)
    {
        Assert.That(_measured.FindClass(name), Is.EqualTo(Address.Zero));
    }
}
