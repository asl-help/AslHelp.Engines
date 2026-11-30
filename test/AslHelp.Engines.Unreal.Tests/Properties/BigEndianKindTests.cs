using AslHelp.Engines.Unreal.Names;
using AslHelp.Engines.Unreal.Properties;
using AslHelp.Engines.Unreal.Structs;
using AslHelp.Memory;
using NUnit.Framework;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace AslHelp.Engines.Unreal.Tests.Properties;

public sealed class BigEndianKindTests
{
    private const int BitMaskOffset = 0x10;
    private const int ValueOffset = 0x20;

    private static readonly Address _data = new(0x2000);
    private static readonly Address _object = new(0x1000);
    private static readonly Address _property = new(0x3000);

    private FakeMemory _memory = null!;

    [SetUp]
    public void SetUp()
    {
        _memory = new FakeMemory { Layout = new MemoryLayout(sizeof(uint), ByteOrder.BigEndian) };
        _memory.Add(_object, new byte[0x100]);
        _memory.Add(_data, new byte[0x100]);
        _memory.Add(_property, new byte[0x100]);
    }

    // The 4-byte mask and bits read high byte first, so bit 2 of the value is set and bit 0 isn't.
    [TestCase(0x4u, true)]
    [TestCase(0x1u, false)]
    public void Read_BigEndianBitMask_TestsTheMaskOnTheValue(uint bitMask, bool expected)
    {
        WriteBigEndian(_property + BitMaskOffset, bitMask);
        WriteBigEndian(_object + ValueOffset, 0b110);

        Assert.That(Property("BoolProperty").Bind().Unwrap().ReadBoxed(_memory, _object, null).Unwrap(), Is.EqualTo(expected));
    }

    private UnrealProperty Property(string className, int offset = ValueOffset)
    {
        Dictionary<string, int> offsets = new(StringComparer.Ordinal)
        {
            ["UBoolProperty.BitMask"] = BitMaskOffset,
            ["FName.Index"] = 0x0,
            ["FName.Number"] = 0x4,
            ["FScriptArray.Data"] = 0x0,
            ["FScriptArray.ArrayNum"] = 0x4,
        };

        KindProfile profile = new(
            "U",
            "Index",
            bitMaskBools: true,
            (type, member) => offsets.TryGetValue($"{type}.{member}", out int offset) ? offset : null);
        var kindLayouts = KindLayouts.Read(profile);

        // Pass only the memory, the name table and the layouts, because a value read of these kinds doesn't use the other readers.
        ClassReader classReader = new(_memory, new NumberedNames(), null!, null!, null!, null!, kindLayouts);

        return new UnrealProperty(classReader, _property, "Value", className, offset, 0x8);
    }

    private void WriteBigEndian(Address address, uint value)
    {
        byte[] bytes = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        WriteBytes(address, bytes);
    }

    private void WriteBytes(Address address, byte[] bytes)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            _memory.Write(address + i, bytes[i]);
        }
    }
}

file sealed class NumberedNames : INameTable
{
    public Result<string> Read(int id)
    {
        return $"name-{id}";
    }
}
