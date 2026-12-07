using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Xml;

namespace NullGlyph;

internal static class AssetFiles
{
    private static ReadOnlySpan<byte> PngHeader => [137, 80, 78, 71, 13, 10, 26, 10];
    private const int PngHeaderLength = 33;

    public static string SvgWithCredits(string svg, string credit)
    {
        if (!svg.StartsWith("<svg ", StringComparison.Ordinal))
            throw new InvalidDataException("The selected asset could not be converted to SVG.");
        var comment = new StringBuilder(credit.Length);
        foreach (var rune in credit.EnumerateRunes())
            comment.Append(rune.IsBmp && !XmlConvert.IsXmlChar((char)rune.Value) ? "\uFFFD" : rune.ToString());
        // The final newline also keeps a trailing hyphen away from the closing delimiter.
        comment.Replace("--", "—");
        return $"<!--\n{comment}\n-->\n{svg}";
    }

    public static byte[] PngWithCredits(byte[] png, string credit)
    {
        if (png.Length < PngHeaderLength || !png.AsSpan(0, 8).SequenceEqual(PngHeader) ||
            !png.AsSpan(12, 4).SequenceEqual("IHDR"u8))
            throw new InvalidDataException("The selected asset could not be converted to PNG.");

        // Keyword terminator, compression flag and method, empty language tag and translated keyword.
        const string textHeader = "NullGlyph Credits\0\0\0\0\0";
        var value = Encoding.UTF8.GetBytes(textHeader + credit.Replace("\0", "\uFFFD").ReplaceLineEndings("\n"));
        var result = new byte[png.Length + value.Length + 12];
        png.AsSpan(0, PngHeaderLength).CopyTo(result);
        var chunk = result.AsSpan(PngHeaderLength, value.Length + 12);
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)value.Length);
        "iTXt"u8.CopyTo(chunk[4..]);
        value.CopyTo(chunk[8..]);
        BinaryPrimitives.WriteUInt32BigEndian(chunk[(8 + value.Length)..], ChunkCrc(chunk.Slice(4, value.Length + 4)));
        png.AsSpan(PngHeaderLength).CopyTo(result.AsSpan(PngHeaderLength + chunk.Length));
        return result;
    }

    public static string WriteUnique(string folder, string name, string extension, byte[] bytes)
    {
        var temporary = Path.Combine(folder, $".nullglyph-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(bytes);
            for (int attempt = 0; attempt <= 999; attempt++)
            {
                string filename = attempt == 0 ? name + extension : $"{name}-{attempt}{extension}";
                string destination = Path.Combine(folder, filename);
                try
                {
                    File.Move(temporary, destination);
                    return destination;
                }
                catch (IOException) when (File.Exists(destination) || Directory.Exists(destination))
                {
                }
            }
            throw new IOException("Choose a different filename. All available suffixes are in use.");
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static uint ChunkCrc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
        }
        return ~crc;
    }
}
