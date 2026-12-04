// =============================================================================
// MedLink LIS 4.0 — QR-код у PNG (той самий кодер QrEncoder, що й QR верифікації бланка).
// Для листів: поштові клієнти не показують SVG, тому зображення — растр PNG (відтінки сірого, 8 біт).
// =============================================================================
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace MedLink.LIS.Core.Barcodes;

public static class QrPng
{
    /// <summary>PNG з QR-кодом. moduleSize — px на модуль, quietZone — модулів тихої зони.</summary>
    public static byte[] Render(string text, int moduleSize = 6, int quietZone = 4)
    {
        var matrix = QrEncoder.Encode(text);
        var size = matrix.GetLength(0);
        moduleSize = Math.Max(1, moduleSize);
        var px = (size + quietZone * 2) * moduleSize;

        // рядки зображення: байт фільтра (0) + px байтів яскравості
        var raw = new byte[(px + 1) * px];
        for (var y = 0; y < px; y++)
        {
            var row = y * (px + 1);
            raw[row] = 0;
            var my = y / moduleSize - quietZone;
            for (var x = 0; x < px; x++)
            {
                var mx = x / moduleSize - quietZone;
                var dark = my >= 0 && my < size && mx >= 0 && mx < size && matrix[my, mx];
                raw[row + 1 + x] = dark ? (byte)0 : (byte)255;
            }
        }

        using var ms = new MemoryStream();
        ms.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0), px);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), px);
        ihdr[8] = 8;  // глибина кольору
        ihdr[9] = 0;  // відтінки сірого
        WriteChunk(ms, "IHDR", ihdr);
        using (var z = new MemoryStream())
        {
            using (var zl = new ZLibStream(z, CompressionLevel.Optimal, leaveOpen: true)) zl.Write(raw);
            WriteChunk(ms, "IDAT", z.ToArray());
        }
        WriteChunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
        s.Write(len);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);
        var crc = Crc32(typeBytes, data);
        Span<byte> c = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(c, crc);
        s.Write(c);
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    private static uint Crc32(byte[] a, byte[] b)
    {
        var c = 0xFFFFFFFFu;
        foreach (var x in a) c = CrcTable[(c ^ x) & 0xFF] ^ (c >> 8);
        foreach (var x in b) c = CrcTable[(c ^ x) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
