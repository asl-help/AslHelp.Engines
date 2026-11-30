using AslHelp.Engines.Unreal.Names;
using AslHelp.Engines.Unreal.Objects;
using AslHelp.Engines.Unreal.Properties;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using NUnit.Framework;
using System;
using System.Buffers.Binary;
using System.Linq;

namespace AslHelp.Engines.Unreal.Tests;

// The memory layout owns the byte order, so a game in either byte order reads the same values through the reads that decode raw bytes.
[TestFixture(ByteOrder.LittleEndian)]
[TestFixture(ByteOrder.BigEndian)]
public sealed class ByteOrderTests(
    ByteOrder order)
{
    private static readonly Address _array = new(0x1000);
    private static readonly Address _data = new(0x2000);

    private FakeMemory _memory = null!;

    [SetUp]
    public void SetUp()
    {
        _memory = new FakeMemory { Layout = new MemoryLayout(sizeof(uint), order) };
    }

    // 3 ints right after each other read in 1 read, with each int in the byte order of the game.
    [Test]
    public void ReadMany_IntArray_ReadsTheSameInts()
    {
        int[] expected = [100, 200, -300];
        int[] values = new int[3];
        _memory.Add(_data, Ints(expected));
        var access = (ValueAccess<int>)IntProperty().Bind().Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(access.ReadMany(_memory, _data, sizeof(int), values, []).IsOk, Is.True);
            Assert.That(values, Is.EqualTo(expected));
        }
    }

    // The data pointer, the count and both object pointers sit in the byte order of the game.
    [Test]
    public void Read_PointerArray_ReadsTheSamePointers()
    {
        Address[] expected = [new(0x8000_0010), new(0x8000_0020)];
        _memory.Add(_array, Ints((int)_data.Value, expected.Length));
        _memory.Add(_data, Ints(unchecked((int)0x8000_0010), unchecked((int)0x8000_0020)));

        Assert.That(new PointerObjectArray(_memory, _array).Read(2).Select(static pointer => pointer.Unwrap()), Is.EqualTo(expected));
    }

    // The id of a name and the number after it sit in the byte order of the game.
    [Test]
    public void Read_NameIdAndNumber_ReadsTheSameIdAndNumber()
    {
        _memory.Add(_data, Ints(7, -2));

        Assert.That(NameMembers.Read(_memory, _data).Unwrap(), Is.EqualTo((7, -2)));
    }

    // Write each int in the byte order of the game.
    private byte[] Ints(params int[] values)
    {
        byte[] bytes = new byte[values.Length * sizeof(int)];

        for (int i = 0; i < values.Length; i++)
        {
            var slot = bytes.AsSpan(i * sizeof(int), sizeof(int));

            if (order == ByteOrder.LittleEndian)
            {
                BinaryPrimitives.WriteInt32LittleEndian(slot, values[i]);
            }
            else
            {
                BinaryPrimitives.WriteInt32BigEndian(slot, values[i]);
            }
        }

        return bytes;
    }

    // Create an int property at offset 0 with a reader that only has the memory, because a read of numbers doesn't use the other readers.
    private UnrealProperty IntProperty()
    {
        var kindLayouts = KindLayouts.Read(new KindProfile("U", "Index", bitMaskBools: true, static (_, _) => null));
        ClassReader classReader = new(_memory, null!, null!, null!, null!, null!, kindLayouts);

        return new UnrealProperty(classReader, new Address(0x3000), "Value", "IntProperty", 0x0, sizeof(int));
    }
}
