using System.Security.Cryptography;
using Injector.Core;

namespace Injector.Tests;

/// <summary>Synthetic stand-ins for the user's template and ROMs (the app ships the same ones for its self check).</summary>
public static class Fixtures
{
    public static byte[] Smdh(string name = "Template") => Synthetic.Smdh(name);
    public static byte[] GbaTemplate(bool encrypted = false, ulong tid = 0x0004000000ABCD00) => Synthetic.GbaTemplate(encrypted, tid);
    public static byte[] GbaRom(int size, string game = "TESTROM", string code = "ABCD", params string[] libs) => Synthetic.GbaRom(size, game, code, libs);
    public static byte[] N64Rom(int size = 0x2000, uint magic = 0x80371240) => Synthetic.N64Rom(size, magic);
    public static byte[] Sha(byte[] d) => SHA256.HashData(d);
}
