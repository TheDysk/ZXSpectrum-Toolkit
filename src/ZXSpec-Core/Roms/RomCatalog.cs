namespace ZXSpec.Core.Roms;
using ZXSpec.Core.Models;

/// <summary>Known ROM image. Only hashes are stored: the suite never contains ROM data.</summary>
public sealed record KnownRom(string Name, int Size, uint Crc32, string Sha256, SpectrumModel[] Models, string[] BankSha256, bool Official);

/// <summary>Hash table generated from the developer's own ROM dumps.</summary>
public static class RomCatalog
{
    public static IReadOnlyList<KnownRom> All { get; } = new KnownRom[]
    {
        new("48K / 16K BASIC (1982)", 16384, 0xDDEE531F, "d55daa439b673b0e3f5897f99ac37ecb45f974d1862b4dadb85dec34af99cb42",
            new[] { SpectrumModel.Spectrum16K, SpectrumModel.Spectrum48K },
            new[] { "d55daa439b673b0e3f5897f99ac37ecb45f974d1862b4dadb85dec34af99cb42" }, true),
        new("128K (1986)", 32768, 0x2CBE8995, "c1ff621d7910105d4ee45c31e9fd8fd0d79a545c78b66c69a562ee1ffbae8d72",
            new[] { SpectrumModel.Spectrum128K },
            new[] { "3ba308f23b9471d13d9ba30c23030059a9ce5d4b317b85b86274b132651d1425","8d93c3342321e9d1e51d60afcd7d15f6a7afd978c231b43435a7c0757c60b9a3" }, true),
        new("+2 (1986)", 32768, 0xE7A517DC, "dae0690d8b433ea22b76b62520341f784071dbde0d02f50af0e3fd20fc6bca4a",
            new[] { SpectrumModel.Plus2 },
            new[] { "51dc881d1d3e8242972390224e7cfd8650987d9a620e086aca9dfdf6988fcbf1","ae6d95f1e6d16c3d1c947b77e6087952f3204b7930c6cadae3769289a1f5a1b9" }, true),
        new("+3 / +2A v4.0 (1987)", 65536, 0x96E3C17A, "ee8218fa43ecb672ed45370114294228213a82318c6d1b007ec86bee3293d1f2",
            new[] { SpectrumModel.Plus2A, SpectrumModel.Plus3, SpectrumModel.Plus2B },
            new[] { "841d54545c743a7202fb9b068534ed906a08cc657a19955ae20a8de5af8ab185","6d6ccab28f255b01c8cd89ceab9e7b60247f4610471118092f290f6c7768b7e3","c5590212a269117657ce611acbac582e41e9db87dc78db480da2615e413b2da6","8ec5cb9fd7ec24a041800314bb5a2c99be02f7e50745194eb649ed6d9085bd1f" }, true),
        new("+3 / +2A / +2B v4.1 (1988)", 65536, 0xBE0D9EC4, "5e7d9b3355ca76f4a99cbcc0bc1c90118ecda6a1549c2cb0f02e98af17694f3e",
            new[] { SpectrumModel.Plus2B, SpectrumModel.Plus2A, SpectrumModel.Plus3 },
            new[] { "5a15b395a60f6cae87c80d560265d7f5ce3bf99f5ee8c57598d32918c106696d","32e44e9c622a8e50f1c46e88a1008df7c7583244c3d3736c9d5e406b98c8ff04","aa92f4e0c8ef1f324b9d565009d1f1b37079057ebc97c39a6def33209e29499e","4ded16ccbcaf8043ed9acec49556dd04e79910d2e32e4bda6e5f4dbbd8c25a09" }, true),
        new("+3e (IDE-enhanced +3)", 65536, 0x40CE6126, "8a4d0d01402beafa0f939c9eaf1044ff34f82d5cf3b43dd15464b2a139025da7",
            new[] { SpectrumModel.Plus3, SpectrumModel.Plus2A, SpectrumModel.Plus2B },
            new[] { "be7969949f3df6344a01017426ecd2337e67f20659a80e2a26d73448253e677a","2c738da90cd34a5df2e67f1ace2d2036b67711cfa6bf517ff7a5e20567b88266","897acb86e367e54f0c25407865f2d51090cef43d88d2d1e095443aed77ba4225","8ec5cb9fd7ec24a041800314bb5a2c99be02f7e50745194eb649ed6d9085bd1f" }, false),
        new("Pentagon 128 (clone)", 32768, 0xAA1CE4BD, "7b88abff5964f0cf38481ac51bf035be2c01b8827569876b3d15eb3ac340fef3",
            new[] { SpectrumModel.Spectrum128K },
            new[] { "633343620691a592c706d18c927fd539b7069a5d0fb7011bcd3bfc94be418681","8d93c3342321e9d1e51d60afcd7d15f6a7afd978c231b43435a7c0757c60b9a3" }, false),
    };
    public static KnownRom? FindBySha256(string sha) => All.FirstOrDefault(r => r.Sha256.Equals(sha, StringComparison.OrdinalIgnoreCase));
    /// <summary>Finds a single 16K bank inside any known ROM.</summary>
    public static (KnownRom Rom, int Bank)? FindBank(string sha)
    {
        foreach (var r in All) { int i = Array.FindIndex(r.BankSha256, h => h.Equals(sha, StringComparison.OrdinalIgnoreCase)); if (i >= 0) return (r, i); }
        return null;
    }
}
