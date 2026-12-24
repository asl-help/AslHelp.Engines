using AslHelp.Engines.Unreal.Names;
using AslHelp.Engines.Unreal.Objects;
using AslHelp.Engines.Unreal.Properties;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using NUnit.Framework;
using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;

namespace AslHelp.Engines.Unreal.Tests;

// The memory layout owns the byte order, so a game in either byte order reads the same values through the reads that decode raw bytes.
[TestFixture(ByteOrder.LittleEndian)]
[TestFixture(ByteOrder.BigEndian)]
public sealed class ByteOrderTests(
    ByteOrder order)
{
    private const int BitMaskOffset = 0x40;

    private static readonly Address _array = new(0x1000);
    private static readonly Address _data = new(0x2000);

    private FakeMemory _memory = null!;

    [SetUp]
    public void SetUp()
    {
        _memory = new FakeMemory { Layout = new MemoryLayout<uint>(order) };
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

    // The data pointer and the count of an FString sit in the byte order of the game and each character too.
    [Test]
    public void Read_String_ReadsTheSameText()
    {
        var container = new Address(0x4100);
        var chars = new Address(0x5000);
        _memory.Add(container, Ints((int)chars.Value, 4));
        _memory.Add(chars, (order == ByteOrder.LittleEndian ? Encoding.Unicode : Encoding.BigEndianUnicode).GetBytes("Hi!\0"));
        var access = (ValueAccess<string>)Property("Text", "StrProperty", 2 * sizeof(int)).Bind().Unwrap();

        Assert.That(access.Read(_memory, container, null).Unwrap(), Is.EqualTo("Hi!"));
    }

    // The allocation bits of a sparse array sit in the byte order of the game, so the same slots read as used.
    [Test]
    public void ReadSlots_SparseArray_ReadsTheSameUsedSlots()
    {
        var container = new Address(0x4200);
        _memory.Add(container, Ints(0x6000, 40, 0, 0, 0b101, 0b1000_0000, 0, 0, 0, 40));
        SparseArray sparseArray = new("Set", new SparseArrayLayout(0, 4, 12, 16, 36), 0, 1024);
        _ = sparseArray.ReadSlots(_memory, container).Unwrap();

        Assert.That(
            (sparseArray.IsUsed(0), sparseArray.IsUsed(1), sparseArray.IsUsed(2), sparseArray.IsUsed(38), sparseArray.IsUsed(39)),
            Is.EqualTo((true, false, true, false, true)));
    }

    // The 2 cursors of a name pool sit in the byte order of the game. A byte cursor of 0x10000 read in the wrong order is 0x100,
    // which ends the used bytes in front of the entry at 0x200.
    [Test]
    public void Read_PoolEntryInFrontOfTheByteCursor_ReadsTheName()
    {
        var pool = new Address(0x4300);
        var block = new Address(0x7000);
        byte[] bytes = new byte[0x300];
        _memory.Add(pool, Ints(0, 0, 0x1_0000, (int)block.Value));
        bytes[order == ByteOrder.LittleEndian ? 0x200 : 0x201] = 3 << 6;
        Encoding.ASCII.GetBytes("Abc").CopyTo(bytes, 0x202);
        _memory.Add(block, bytes);

        Assert.That(new ChunkedNameTable(_memory, pool).Read(0x100).Unwrap(), Is.EqualTo("Abc"));
    }

    // The 4-byte mask of an Unreal Engine 3 bool reads as raw bytes, so its byte with the bit sits at the same place as the bit in the value.
    [TestCase(0x0004_0000, true)]
    [TestCase(0x0000_0004, false)]
    public void Read_Unreal3BoolMask_TestsTheByteWithTheBit(int bits, bool expected)
    {
        var container = new Address(0x4400);
        var property = Property("bFlag", "BoolProperty", sizeof(int));
        _memory.Add(property.Address + BitMaskOffset, Ints(0x0004_0000));
        _memory.Add(container, Ints(bits));
        var access = (ValueAccess<bool>)property.Bind().Unwrap();

        Assert.That(access.Read(_memory, container, false).Unwrap(), Is.EqualTo(expected));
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

    // Create an int property at offset 0.
    private UnrealProperty IntProperty()
    {
        return Property("Value", "IntProperty", sizeof(int));
    }

    // Create a property at offset 0 with a reader that only has the memory, because a read of a value doesn't use the other readers.
    // The kinds read the offsets of an FScriptArray and the bit mask of a bool at 0x40 in the property.
    private UnrealProperty Property(string name, string className, int elementSize)
    {
        var kindLayouts = KindLayouts.Read(new KindProfile("U", "Index", bitMaskBools: true, static (type, member) => (type, member) switch
        {
            ("FScriptArray", "Data") => 0,
            ("FScriptArray", "ArrayNum") => sizeof(int),
            ("UBoolProperty", "BitMask") => BitMaskOffset,
            _ => null,
        }));
        ClassReader classReader = new(_memory, null!, null!, null!, null!, null!, kindLayouts, default);

        return new UnrealProperty(classReader, new Address(0x3000), name, className, 0x0, elementSize);
    }
}
