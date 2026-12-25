namespace Injector.Core.Formats;

/// <summary>Helpers for the 20-bit unique ID that makes a title ID, and for the places an NCCH stores it.</summary>
public static class TitleIds
{
    /// <summary>Largest unique ID (20 bits).</summary>
    public const uint MaxUnique = 0xFFFFF;

    /// <summary>Combines the high word of <paramref name="template"/> with <paramref name="unique"/> in bits 8..27.</summary>
    /// <exception cref="InjectorException">The unique ID does not fit in 20 bits.</exception>
    public static ulong Make(ulong template, uint unique)
    {
        if (unique > MaxUnique) throw new InjectorException($"The title ID must be at most 0x{MaxUnique:X5}.");
        return (template & 0xFFFFFFFF_00000000UL) | ((ulong)unique << 8);
    }

    /// <summary>The unique ID of a title ID.</summary>
    public static uint Unique(ulong titleId) => (uint)(titleId >> 8) & MaxUnique;

    /// <summary>Writes the title ID into the three places the extended header keeps it (jump ID, program ID, descriptor).</summary>
    public static void PatchExHeader(byte[] exheader, ulong titleId)
    {
        foreach (var at in new[] { 0x1C8, 0x200, 0x600 }) Bin.Put64(exheader, at, titleId);
    }

    /// <summary>Save data size announced by the extended header (system info, 0x1C0).</summary>
    public static uint SaveDataSize(byte[] exheader) => (uint)Bin.U64(exheader, 0x1C0);
}
