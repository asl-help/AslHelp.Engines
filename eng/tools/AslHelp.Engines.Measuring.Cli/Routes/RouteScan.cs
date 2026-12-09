using AslHelp.Memory.Scanning;
using Iced.Intel;
using System;
using System.Linq;

namespace AslHelp.Engines.Measuring.Cli.Routes;

/// <summary>
///     Searches the image of 1 version for 1 candidate, the way a scan of the whole module at run time sees the image.
/// </summary>
internal static class RouteScan
{
    /// <summary>
    ///     Searches every part of <paramref name="image"/> that the loader maps, the code, the headers, the sections without code
    ///     and the zeros after the bytes of each part, because a scan of the whole module at run time reads them all.
    /// </summary>
    /// <param name="image">The code.</param>
    /// <param name="candidate">The candidate.</param>
    /// <returns>
    ///     Whether anything matched, with the 1 RVA that every match reaches or <see langword="null"/> if 2 disagree, 1 is not an
    ///     address operand or 1 reaches into the zeros.
    /// </returns>
    public static ScanResult Search(CodeImage image, RouteCandidate candidate)
    {
        // Parse with the memory library, so the text follows the rules of the reader that runs the route.
        var pattern = ScanPattern.Parse(candidate.Forward);
        uint? reached = null;

        foreach (var part in image.Sections.Concat(image.Data))
        {
            if (!SearchPart(image, part, pattern, candidate.Offset, ref reached))
            {
                return ScanResult.Conflicting;
            }
        }

        if (MatchesZeros(image, pattern))
        {
            return ScanResult.Conflicting;
        }

        return reached is { } only ? ScanResult.Reached(only) : ScanResult.None;
    }

    /// <summary>
    ///     Checks for a place where a fixed byte of the candidate overlaps a byte that the loader changes when it moves the image,
    ///     with every other fixed byte matching or changing too.
    /// </summary>
    /// <remarks>
    ///     Counts each byte of <see cref="CodeImage.Relocated"/> as any value, because the base that decides it is only known at run time.
    ///     At some base such a place becomes a match that reaches another address, or the match of the global goes away.
    /// </remarks>
    /// <param name="image">The code.</param>
    /// <param name="candidate">The candidate.</param>
    /// <returns>
    ///     <see langword="true"/> if such a place exists.
    /// </returns>
    public static bool MatchesRelocatedBytes(CodeImage image, RouteCandidate candidate)
    {
        var relocated = image.Relocated;

        if (relocated.IsEmpty)
        {
            return false;
        }

        var pattern = ScanPattern.Parse(candidate.Forward);
        byte[] masks = pattern.Masks.ToArray();
        byte[] values = pattern.Values.ToArray();
        int[] fixedAt = [.. Enumerable.Range(0, masks.Length).Where(index => masks[index] != 0)];
        ImageBytes bytes = new(image);

        foreach (uint rva in relocated.Rvas)
        {
            foreach (int index in fixedAt)
            {
                long start = rva - index;

                if (start >= 0 && start + masks.Length <= image.ImageSize && bytes.MatchesAt(relocated, start, fixedAt, masks, values))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    ///     Checks for a match that starts before <paramref name="boundary"/> and ends after it.
    /// </summary>
    /// <param name="image">The code.</param>
    /// <param name="pattern">The pattern of the candidate.</param>
    /// <param name="boundary">The RVA of the start or the end of a part.</param>
    /// <param name="window">A buffer for 2 matches less 2 bytes, which this call overwrites.</param>
    /// <returns>
    ///     <see langword="true"/> if such a match exists.
    /// </returns>
    private static bool MatchesAcross(CodeImage image, ScanPattern pattern, long boundary, byte[] window)
    {
        // Take the bytes up to 1 match less 1 byte on each side, so every match in them crosses the boundary.
        long from = long.Max(0, boundary - pattern.Length + 1);
        long to = long.Min(image.ImageSize, boundary + pattern.Length - 1);
        int length = (int)(to - from);

        if (length < pattern.Length)
        {
            return false;
        }

        // Fill the window with zeros first, because the image reads as zeros outside its parts.
        var bytes = window.AsMemory(0, length);
        bytes.Span.Clear();

        foreach (var part in image.Sections.Concat(image.Data))
        {
            long partFrom = long.Max(from, part.Rva);
            long partTo = long.Min(to, part.Rva + part.Bytes.Length);

            if (partFrom < partTo)
            {
                part.Bytes.Span[(int)(partFrom - part.Rva)..(int)(partTo - part.Rva)].CopyTo(bytes.Span[(int)(partFrom - from)..]);
            }
        }

        return AobScan.Buffer(bytes, [ScanStep.Forward(pattern)]).Any();
    }

    /// <summary>
    ///     Checks for a match that crosses the start or the end of a part or reads only the zeros that the loader fills in past
    ///     the bytes of a part or before the 1st part.
    /// </summary>
    /// <param name="image">The code.</param>
    /// <param name="pattern">The pattern of the candidate.</param>
    /// <returns>
    ///     <see langword="true"/> if such a match exists, which reaches no address.
    /// </returns>
    private static bool MatchesZeros(CodeImage image, ScanPattern pattern)
    {
        bool zerosMatch = !pattern.Values.ContainsAnyExcept((byte)0);
        long firstRva = image.ImageSize;
        byte[] window = new byte[int.Max(0, (2 * pattern.Length) - 2)];

        foreach (var part in image.Sections.Concat(image.Data))
        {
            // Skip a part without bytes, such as uninitialized data, because its whole size is zero fill that the parts with bytes border.
            if (part.Bytes.IsEmpty)
            {
                continue;
            }

            long start = part.Rva;
            long end = start + part.Bytes.Length;
            firstRva = long.Min(firstRva, start);

            // Check each match that crosses the start or the end of the part, because it reads zeros or the bytes of a neighbor.
            if (MatchesAcross(image, pattern, start, window) || MatchesAcross(image, pattern, end, window))
            {
                return true;
            }

            if (zerosMatch && NextPartAt(image, end) - end >= pattern.Length)
            {
                return true;
            }
        }

        return zerosMatch && firstRva >= pattern.Length;
    }

    private static long NextPartAt(CodeImage image, long end)
    {
        long next = image.ImageSize;

        foreach (var part in image.Sections.Concat(image.Data))
        {
            if (!part.Bytes.IsEmpty && part.Rva >= end && part.Rva < next)
            {
                next = part.Rva;
            }
        }

        return next;
    }

    /// <summary>
    ///     Decodes from <paramref name="match"/> to the instruction at <paramref name="offset"/> and reads the RVA of its address operand.
    /// </summary>
    /// <param name="image">The code.</param>
    /// <param name="decoder">The decoder of the part.</param>
    /// <param name="reader">The reader of <paramref name="decoder"/>.</param>
    /// <param name="partAddress">The address of the part.</param>
    /// <param name="match">The position of the match in the part.</param>
    /// <param name="offset">The offset of the address operand in the match.</param>
    /// <returns>
    ///     The RVA or <see langword="null"/> if no address operand starts at the offset or its address is outside the image.
    /// </returns>
    private static uint? ReadRva(CodeImage image, Decoder decoder, MemoryCodeReader reader, ulong partAddress, int match, int offset)
    {
        int operandAt = match + offset;
        int start = match;

        reader.Position = match;
        decoder.IP = partAddress + (uint)match;

        while (true)
        {
            decoder.Decode(out var instruction);

            if (instruction.IsInvalid)
            {
                return null;
            }

            if (operandAt >= start + instruction.Length)
            {
                start += instruction.Length;

                continue;
            }

            var offsets = decoder.GetConstantOffsets(instruction);
            ulong? address = null;

            if (start + offsets.DisplacementOffset == operandAt && offsets.DisplacementSize != 0)
            {
                address = InstructionSites.DisplacementAddress(instruction, offsets, image.Is64Bit);
            }
            else if (start + offsets.ImmediateOffset == operandAt && offsets.ImmediateSize != 0)
            {
                address = InstructionSites.ImmediateAddress(instruction, offsets, image.Is64Bit);
            }

            // Refuse an address outside the image, because a small value at the offset is a match in real code and doesn't have an RVA.
            if (address is not { } value || value < image.ImageBase || value - image.ImageBase >= image.ImageSize)
            {
                return null;
            }

            return (uint)(value - image.ImageBase);
        }
    }

    /// <summary>
    ///     Searches the bytes of <paramref name="part"/> and checks that every match reaches <paramref name="reached"/>.
    /// </summary>
    /// <param name="image">The code.</param>
    /// <param name="part">The part.</param>
    /// <param name="pattern">The pattern of the candidate.</param>
    /// <param name="offset">The offset of the address operand in the pattern.</param>
    /// <param name="reached">The RVA that the matches so far reach or <see langword="null"/> before the 1st match.</param>
    /// <returns>
    ///     <see langword="false"/> if a match reaches another RVA or is not an address operand.
    /// </returns>
    private static bool SearchPart(CodeImage image, CodeSection part, ScanPattern pattern, int offset, ref uint? reached)
    {
        ulong partAddress = image.ImageBase + part.Rva;
        MemoryCodeReader? reader = null;
        Decoder? decoder = null;

        try
        {
            foreach (int match in AobScan.Buffer(part.Bytes, [ScanStep.Forward(pattern)]))
            {
                // Create the decoder at the 1st match, because most parts don't have one.
                reader ??= new MemoryCodeReader(part.Bytes);
                decoder ??= Decoder.Create(image.Is64Bit ? 64 : 32, reader, partAddress);

                if (ReadRva(image, decoder, reader, partAddress, match, offset) is not { } rva || (reached is not null && rva != reached))
                {
                    return false;
                }

                reached = rva;
            }

            return true;
        }
        finally
        {
            reader?.Dispose();
        }
    }
}

// Reads the bytes of an image by RVA, with zeros outside its parts, and keeps the last part, because the reads go up through the image.
file sealed class ImageBytes(CodeImage image)
{
    private readonly CodeSection[] _parts =
    [
        .. image.Sections.Concat(image.Data).Where(static part => !part.Bytes.IsEmpty).OrderBy(static part => part.Rva),
    ];

    private CodeSection? _last;

    // Take a fixed byte that differs as a match when the loader changes it.
    public bool MatchesAt(RelocatedBytes relocated, long start, int[] fixedAt, byte[] masks, byte[] values)
    {
        foreach (int index in fixedAt)
        {
            long rva = start + index;

            if ((At(rva) & masks[index]) != values[index] && !relocated.Contains(rva))
            {
                return false;
            }
        }

        return true;
    }

    private byte At(long rva)
    {
        var part = _last;

        if (part is null || rva < part.Rva || rva >= part.Rva + part.Bytes.Length)
        {
            part = Array.Find(_parts, other => rva >= other.Rva && rva < other.Rva + other.Bytes.Length);

            if (part is null)
            {
                return 0;
            }

            _last = part;
        }

        return part.Bytes.Span[(int)(rva - part.Rva)];
    }
}
