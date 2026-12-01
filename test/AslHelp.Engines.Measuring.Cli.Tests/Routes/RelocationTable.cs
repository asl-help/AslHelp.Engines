using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Tests.Routes;

// Writes a base relocation table with 1 block per page of 4 KiB, the way a linker writes it.
internal static class RelocationTable
{
    public const int Dir64 = 10;
    public const int HighLow = 3;

    public static byte[] Of(int type, params uint[] rvas)
    {
        List<byte> table = [];

        foreach (var page in rvas.GroupBy(static rva => rva & ~0xFFFu).OrderBy(static page => page.Key))
        {
            List<ushort> entries = [.. page.Select(rva => (ushort)((type << 12) | (int)(rva & 0xFFF)))];

            // Pad the block to 4 bytes with an entry that changes nothing.
            if (entries.Count % 2 != 0)
            {
                entries.Add(0);
            }

            byte[] header = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(header, page.Key);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), 8 + (entries.Count * 2));
            table.AddRange(header);

            foreach (ushort entry in entries)
            {
                table.Add((byte)(entry & 0xFF));
                table.Add((byte)(entry >> 8));
            }
        }

        return [.. table];
    }
}
