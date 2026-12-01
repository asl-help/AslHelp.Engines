using AslHelp.Engines.Measuring.Cli.Routes;
using NUnit.Framework;

namespace AslHelp.Engines.Measuring.Cli.Tests.Routes;

public sealed class RouteScanRelocationTests
{
    private const uint Decoy = 0x3D64;
    private const uint Global = 0x2000;

    // The RVA of the operand of the push in TwoSites, after the 11 bytes of the route and its return.
    private const uint PushOperand = CodeBuilder.CodeRva + 11 + 1;

    // The x86 route of GUObjectArray of 4.18.3 x86 Development, mov ecx, offset GUObjectArray, push eax, mov [esp+1Ch], eax.
    private static readonly RouteCandidate _route = new("B9 ???????? 50 89 44 24 1C", 1, 3, 10);

    // In the file, push 0x00403D64 reads 64 3D 40 00, but at base 0x00B90000 its byte 2 is B9 and the bytes after it are the rest of
    // the route, like at RVA 0x31F320E of 4.18.3. The file has 1 match, so only the relocated bytes show the 2nd.
    [Test]
    public void MatchesRelocatedBytes_PushOfARelocatedAddressBeforeTheRestOfTheRoute_IsTrue()
    {
        var image = WithRelocations(TwoSites().Build(), RelocationTable.Of(RelocationTable.HighLow, PushOperand));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(RouteScan.Search(image, _route), Is.EqualTo(ScanResult.Reached(Global)));
            Assert.That(RouteScan.MatchesRelocatedBytes(image, _route), Is.True);
        }
    }

    // An image without relocations loads at its preferred base, so the same code only has the match in the file.
    [Test]
    public void MatchesRelocatedBytes_ImageWithoutRelocations_IsFalse()
    {
        Assert.That(RouteScan.MatchesRelocatedBytes(TwoSites().Build(), _route), Is.False);
    }

    // A relocated address whose bytes don't line up with the rest of the route leaves it alone.
    [Test]
    public void MatchesRelocatedBytes_RelocatedAddressAwayFromTheRoute_IsFalse()
    {
        var builder = new CodeBuilder(false).MovEcxAddress(Global).Raw(0x50, 0x89, 0x44, 0x24, 0x1C).Ret().Push(Decoy).Ret();
        var image = WithRelocations(builder.Build(), RelocationTable.Of(RelocationTable.HighLow, PushOperand));

        Assert.That(RouteScan.MatchesRelocatedBytes(image, _route), Is.False);
    }

    // A 64-bit address in data, 0x140001000, changes bytes 2 to 5, so a route whose first 3 bytes overlap bytes 2 to 4 and whose
    // last bytes follow the pointer matches at some base. A route that needs byte 6 doesn't, because byte 6 stays 0.
    [Test]
    public void MatchesRelocatedBytes_X64PointerInData_ChangesBytes2To5Only()
    {
        CodeSection data = new(0x3000, new byte[] { 0x00, 0x10, 0x00, 0x40, 0x01, 0x00, 0x00, 0x00, 0x90, 0x0F, 0x28, 0xD6 });
        var image = WithRelocations(new CodeBuilder(true, 0x0001_4000_0000).Ret().Build(data), RelocationTable.Of(RelocationTable.Dir64, 0x3000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(RouteScan.MatchesRelocatedBytes(image, new RouteCandidate("48 8B 05 ???????? 0F 28 D6", 3, 2, 10)), Is.True);
            Assert.That(RouteScan.MatchesRelocatedBytes(image, new RouteCandidate("77 ???? 0F 28 D6", 1, 2, 6)), Is.False);
        }
    }

    private static CodeBuilder TwoSites()
    {
        return new CodeBuilder(false)
            .MovEcxAddress(Global)
            .Raw(0x50, 0x89, 0x44, 0x24, 0x1C)
            .Ret()
            .Push(Decoy)
            .Raw(0x8D, 0x41, 0x01, 0x50, 0x89, 0x44, 0x24, 0x1C)
            .Ret();
    }

    private static CodeImage WithRelocations(CodeImage image, byte[] table)
    {
        return new CodeImage(image.Is64Bit, image.ImageBase, image.ImageSize, image.Sections, image.Data)
        {
            Relocated = RelocatedBytes.Read(table, image.ImageSize),
        };
    }
}
