namespace BIFBrowsePlusCommandBuilder;

public enum PeArch { Unknown, X86, X64, Arm64, AnyCpu }

/// <summary>PE ヘッダーから実行ファイルのアーキテクチャを判定する。</summary>
public static class PeInfo
{
    public static PeArch Detect(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            using var br = new BinaryReader(fs);

            if (fs.Length < 0x40 || br.ReadUInt16() != 0x5A4D) return PeArch.Unknown; // "MZ"
            fs.Position = 0x3C;
            int pe = br.ReadInt32();
            if (pe <= 0 || pe + 24 > fs.Length) return PeArch.Unknown;

            fs.Position = pe;
            if (br.ReadUInt32() != 0x00004550) return PeArch.Unknown; // "PE\0\0"

            ushort machine = br.ReadUInt16();
            ushort numSections = br.ReadUInt16();
            fs.Position = pe + 20;
            ushort optSize = br.ReadUInt16();

            long opt = pe + 24;
            fs.Position = opt;
            ushort magic = br.ReadUInt16();

            PeArch arch = machine switch
            {
                0x014C => PeArch.X86,
                0x8664 => PeArch.X64,
                0xAA64 => PeArch.Arm64,
                _ => PeArch.Unknown
            };

            // .NET の AnyCPU(PE32 + ILONLY かつ 32BITREQUIRED なし)は 64bit OS 上で 64bit 動作
            if (arch == PeArch.X86 && magic == 0x10B && IsManagedAnyCpu(fs, br, opt, optSize, numSections))
                return PeArch.AnyCpu;

            return arch;
        }
        catch
        {
            return PeArch.Unknown;
        }
    }

    private static bool IsManagedAnyCpu(FileStream fs, BinaryReader br, long opt, ushort optSize, ushort numSections)
    {
        // PE32 のデータディレクトリは opt+96、CLR ヘッダーは index 14
        fs.Position = opt + 96 + 14 * 8;
        uint clrRva = br.ReadUInt32();
        uint clrSize = br.ReadUInt32();
        if (clrRva == 0 || clrSize == 0) return false;

        long clrOffset = RvaToOffset(fs, br, opt + optSize, numSections, clrRva);
        if (clrOffset < 0) return false;

        fs.Position = clrOffset + 16; // COR20 の Flags
        uint flags = br.ReadUInt32();
        const uint ILONLY = 0x1, REQUIRED32 = 0x2;
        return (flags & ILONLY) != 0 && (flags & REQUIRED32) == 0;
    }

    private static long RvaToOffset(FileStream fs, BinaryReader br, long sectionTable, ushort count, uint rva)
    {
        for (int i = 0; i < count; i++)
        {
            fs.Position = sectionTable + i * 40 + 8;
            uint virtualSize = br.ReadUInt32();
            uint virtualAddr = br.ReadUInt32();
            uint rawSize = br.ReadUInt32();
            uint rawPtr = br.ReadUInt32();
            if (rva >= virtualAddr && rva < virtualAddr + Math.Max(virtualSize, rawSize))
                return rawPtr + (rva - virtualAddr);
        }
        return -1;
    }

    public static string Describe(PeArch a) => a switch
    {
        PeArch.X86 => Str.ArchX86,
        PeArch.X64 => Str.ArchX64,
        PeArch.Arm64 => Str.ArchArm64,
        PeArch.AnyCpu => Str.ArchAnyCpu,
        _ => Str.ArchUnknown
    };
}
