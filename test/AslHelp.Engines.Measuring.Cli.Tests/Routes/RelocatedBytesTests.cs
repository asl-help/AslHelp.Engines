using AslHelp.Engines.Measuring.Cli.Routes;
using NUnit.Framework;

namespace AslHelp.Engines.Measuring.Cli.Tests.Routes;

public sealed class RelocatedBytesTests
{
    private const uint ImageSize = 0x1_0000;

    private static readonly uint[] _bytes2And3 = [0x1012, 0x1013, 0x2002, 0x2003];
    private static readonly uint[] _bytes2To5 = [0x1012, 0x1013, 0x1014, 0x1015];

    // A 32-bit address keeps its 2 low bytes at every base of 64 KiB, so only bytes 2 and 3 change, also across pages.
    [Test]
    public void Read_HighLowEntries_TakesBytes2And3()
    {
        var relocated = RelocatedBytes.Read(RelocationTable.Of(RelocationTable.HighLow, 0x1010, 0x2000), ImageSize);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(relocated.Rvas, Is.EqualTo(_bytes2And3));
            Assert.That(relocated.Contains(0x1011), Is.False);
            Assert.That(relocated.Contains(0x1012), Is.True);
        }
    }

    // A 64-bit address stays below the end of the user space, so bytes 6 and 7 stay as in the file and bytes 2 to 5 change.
    [Test]
    public void Read_Dir64Entry_TakesBytes2To5()
    {
        var relocated = RelocatedBytes.Read(RelocationTable.Of(RelocationTable.Dir64, 0x1010), ImageSize);

        Assert.That(relocated.Rvas, Is.EqualTo(_bytes2To5));
    }

    // An entry past the image doesn't change a byte of it, and a table of padding entries changes nothing.
    [Test]
    public void Read_EntryPastTheImageAndPadding_TakesNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RelocatedBytes.Read(RelocationTable.Of(RelocationTable.HighLow, ImageSize), ImageSize).Rvas, Is.Empty);
            Assert.That(RelocatedBytes.Read(RelocationTable.Of(0, 0x1000), ImageSize).Rvas, Is.Empty);
        }
    }

    // A block whose size runs past the table ends the read, so a damaged table doesn't read past its end.
    [Test]
    public void Read_BlockLongerThanTheTable_StopsThere()
    {
        byte[] table = RelocationTable.Of(RelocationTable.HighLow, 0x1010);
        table[4] = 0xFF;

        Assert.That(RelocatedBytes.Read(table, ImageSize).Rvas, Is.Empty);
    }
}
