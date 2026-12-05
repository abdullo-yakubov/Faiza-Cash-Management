using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using FaizaDistribution.Application;
using Xunit;

namespace FaizaDistribution.UnitTests;

public class AvatarImageTests
{
    [Fact]
    public void Png_is_accepted_and_text_and_exif_chunks_are_removed()
    {
        var png = Png(64, 48, Chunk("tEXt", "Author\0Secret GPS"u8.ToArray()), Chunk("eXIf", [1, 2, 3, 4]));
        var result = AvatarImage.Inspect(png);
        Assert.True(result.Valid, result.Error);
        Assert.Equal("image/png", result.ContentType);
        Assert.Equal((64, 48), (result.Width, result.Height));
        var text = Encoding.Latin1.GetString(result.Data!);
        Assert.DoesNotContain("tEXt", text);
        Assert.DoesNotContain("eXIf", text);
        Assert.DoesNotContain("Secret", text);
        Assert.Contains("IDAT", text);
        Assert.EndsWith("IEND", text[..^4]);
    }

    [Fact]
    public void Animated_png_is_rejected() =>
        Assert.False(AvatarImage.Inspect(Png(64, 64, Chunk("acTL", new byte[8]))).Valid);

    [Theory]
    [InlineData(16, 64)]
    [InlineData(64, 2048)]
    public void Png_with_unsupported_dimensions_is_rejected(int width, int height)
    {
        var result = AvatarImage.Inspect(Png(width, height));
        Assert.False(result.Valid);
        Assert.Contains("пикселей", result.Error);
    }

    [Fact]
    public void Lossless_webp_is_accepted_and_exif_and_xmp_are_removed()
    {
        var webp = WebP(Chunk4("VP8X", Vp8x(flags: 0x08 | 0x04 | 0x10, 256, 256)), Chunk4("VP8L", Vp8l(256, 256)),
            Chunk4("EXIF", "GPS 38.5N 68.7E"u8.ToArray()), Chunk4("XMP ", "<x:xmpmeta/>"u8.ToArray()));
        var result = AvatarImage.Inspect(webp);
        Assert.True(result.Valid, result.Error);
        Assert.Equal("image/webp", result.ContentType);
        Assert.Equal((256, 256), (result.Width, result.Height));
        var text = Encoding.Latin1.GetString(result.Data!);
        Assert.DoesNotContain("EXIF", text);
        Assert.DoesNotContain("GPS", text);
        Assert.DoesNotContain("xmpmeta", text);
        Assert.Equal(0x10, result.Data![20]); // в VP8X остался только флаг прозрачности
        Assert.Equal(result.Data.Length - 8, (int)BinaryPrimitives.ReadUInt32LittleEndian(result.Data.AsSpan(4)));
    }

    [Fact]
    public void Lossy_webp_dimensions_are_read_from_the_frame_header()
    {
        var frame = new byte[10];
        frame[3] = 0x9D; frame[4] = 0x01; frame[5] = 0x2A;
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(6), 200);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(8), 120);
        var result = AvatarImage.Inspect(WebP(Chunk4("VP8 ", frame)));
        Assert.True(result.Valid, result.Error);
        Assert.Equal((200, 120), (result.Width, result.Height));
    }

    [Fact]
    public void Animated_webp_is_rejected() =>
        Assert.False(AvatarImage.Inspect(WebP(Chunk4("VP8X", Vp8x(0x02, 64, 64)), Chunk4("ANIM", new byte[6]), Chunk4("VP8L", Vp8l(64, 64)))).Valid);

    [Theory]
    [InlineData("GIF89a")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [InlineData("\xFF\xD8\xFF\xE0 JFIF")]
    public void Other_formats_and_disguised_content_are_rejected(string content)
    {
        var result = AvatarImage.Inspect(Encoding.Latin1.GetBytes(content));
        Assert.False(result.Valid);
        Assert.Equal("Допустимы только изображения PNG или WebP.", result.Error);
    }

    [Fact]
    public void Truncated_and_oversized_files_are_rejected()
    {
        var png = Png(64, 64);
        Assert.Equal("Файл изображения повреждён.", AvatarImage.Inspect(png[..20]).Error);
        Assert.False(AvatarImage.Inspect(new byte[AvatarImage.MaxBytes + 1]).Valid);
        Assert.False(AvatarImage.Inspect([]).Valid);
    }

    private static byte[] Png(int width, int height, params byte[][] extra)
    {
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; header[9] = 2;
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true)) z.Write(new byte[(Math.Min(width, 64) * 3 + 1) * 2]);
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        output.Write(Chunk("IHDR", header));
        foreach (var chunk in extra) output.Write(chunk);
        output.Write(Chunk("IDAT", raw.ToArray()));
        output.Write(Chunk("IEND", []));
        return output.ToArray();
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), Crc32(chunk.AsSpan(4, 4 + data.Length)));
        return chunk;
    }

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes) { crc ^= b; for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1; }
        return ~crc;
    }

    private static byte[] WebP(params byte[][] chunks)
    {
        var body = chunks.SelectMany(x => x).ToArray();
        var file = new byte[12 + body.Length];
        "RIFF"u8.CopyTo(file); "WEBP"u8.CopyTo(file.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)(file.Length - 8));
        body.CopyTo(file, 12);
        return file;
    }

    private static byte[] Chunk4(string type, byte[] data)
    {
        var chunk = new byte[8 + data.Length + (data.Length & 1)];
        Encoding.ASCII.GetBytes(type).CopyTo(chunk, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)data.Length);
        data.CopyTo(chunk, 8);
        return chunk;
    }

    private static byte[] Vp8x(byte flags, int width, int height)
    {
        var data = new byte[10];
        data[0] = flags;
        void Write24(int offset, int value) { data[offset] = (byte)value; data[offset + 1] = (byte)(value >> 8); data[offset + 2] = (byte)(value >> 16); }
        Write24(4, width - 1); Write24(7, height - 1);
        return data;
    }

    private static byte[] Vp8l(int width, int height)
    {
        var data = new byte[12];
        data[0] = 0x2F;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(1), (uint)((width - 1) | (height - 1) << 14));
        return data;
    }
}
