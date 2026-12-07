namespace BIFBrowsePlus.Tray;

internal static class PeSignature
{
    /// <summary>PE のセキュリティディレクトリに埋め込み署名(WIN_CERTIFICATE)があるか。
    /// 署名の有効性は検証しない。カタログ署名は検出できない。</summary>
    public static bool HasEmbeddedSignature(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                                          FileShare.ReadWrite | FileShare.Delete);
            using var br = new BinaryReader(fs);
            if (fs.Length < 0x40 || br.ReadUInt16() != 0x5A4D) return false;      // "MZ"

            fs.Position = 0x3C;
            int pe = br.ReadInt32();
            if (pe <= 0 || pe > fs.Length - 0x100) return false;

            fs.Position = pe;
            if (br.ReadUInt32() != 0x00004550) return false;                      // "PE\0\0"

            long opt = pe + 24;                                                   // Optional Header
            fs.Position = opt;
            ushort magic = br.ReadUInt16();
            int dirBase = magic == 0x10B ? 96 : magic == 0x20B ? 112 : -1;        // PE32 / PE32+
            if (dirBase < 0) return false;

            fs.Position = opt + dirBase - 4;                                      // NumberOfRvaAndSizes
            if (br.ReadUInt32() <= 4) return false;

            fs.Position = opt + dirBase + 4 * 8;                                  // Security Directory
            uint off = br.ReadUInt32(), size = br.ReadUInt32();                   // off はファイルオフセット
            if (off == 0 || size < 8 || off + (long)size > fs.Length) return false;

            fs.Position = off;                                                    // WIN_CERTIFICATE
            uint len = br.ReadUInt32();
            br.ReadUInt16();                                                      // wRevision
            ushort type = br.ReadUInt16();
            return len >= 8 && type == 0x0002;                                    // PKCS_SIGNED_DATA
        }
        catch
        {
            return false;
        }
    }
}
