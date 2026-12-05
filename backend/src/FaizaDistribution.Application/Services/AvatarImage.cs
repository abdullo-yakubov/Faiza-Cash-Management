using System.Buffers.Binary;
using System.Text;

namespace FaizaDistribution.Application;

/// <summary>
/// Проверка фото профиля без сторонних библиотек: тип определяется по сигнатуре (а не по заголовку или имени файла),
/// размеры читаются из заголовка, метаданные (EXIF, XMP, текстовые блоки, ICC) вырезаются, анимация запрещена.
/// Поддерживаются только PNG и WebP: клиент перекодирует любое фото в WebP 256×256 перед загрузкой.
/// </summary>
public static class AvatarImage
{
    public const int MaxBytes = 300 * 1024;
    public const int MinSide = 32;
    public const int MaxSide = 1024;

    public sealed record Result(bool Valid, string? Error, string ContentType = "", byte[]? Data = null, int Width = 0, int Height = 0);

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    // Блоки PNG, нужные для отображения. Всё прочее (tEXt, iTXt, zTXt, eXIf, tIME, APNG) отбрасывается.
    private static readonly HashSet<string> PngKeep = ["IHDR", "PLTE", "IDAT", "IEND", "tRNS", "gAMA", "cHRM", "sRGB", "sBIT", "bKGD", "pHYs"];

    public static Result Inspect(byte[]? data)
    {
        if (data is null || data.Length == 0) return Fail("Файл изображения пуст.");
        if (data.Length > MaxBytes) return Fail("Фото должно быть не больше 300 КБ.");
        try
        {
            if (data.AsSpan().StartsWith(PngSignature)) return Png(data);
            if (data.Length >= 12 && Ascii(data, 0, 4) == "RIFF" && Ascii(data, 8, 4) == "WEBP") return WebP(data);
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException) { return Fail("Файл изображения повреждён."); }
        return Fail("Допустимы только изображения PNG или WebP.");
    }

    private static Result Png(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(PngSignature);
        int offset = PngSignature.Length, width = 0, height = 0;
        bool header = false, end = false, image = false;
        while (offset + 12 <= data.Length && !end)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset));
            if (length < 0 || offset + 12L + length > data.Length) throw new InvalidDataException();
            var type = Ascii(data, offset + 4, 4);
            if (!header && type != "IHDR") throw new InvalidDataException();
            if (type == "IHDR")
            {
                if (length != 13) throw new InvalidDataException();
                width = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset + 8));
                height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset + 12));
                header = true;
            }
            if (type is "acTL" or "fcTL" or "fdAT") return Fail("Анимированные изображения не поддерживаются.");
            if (type == "IDAT") image = true;
            if (type == "IEND") end = true;
            if (PngKeep.Contains(type)) output.Write(data, offset, length + 12);
            offset += length + 12;
        }
        if (!header || !image || !end) throw new InvalidDataException();
        return Sized("image/png", output.ToArray(), width, height);
    }

    private static Result WebP(byte[] data)
    {
        var riffEnd = 8L + BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4));
        if (riffEnd > data.Length) throw new InvalidDataException();
        var chunks = new List<(string Type, int Offset, int Length)>();
        for (var offset = 12; offset + 8 <= riffEnd;)
        {
            var type = Ascii(data, offset, 4);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + 4));
            if (offset + 8L + length > riffEnd) throw new InvalidDataException();
            chunks.Add((type, offset, (int)length));
            offset += 8 + (int)length + (int)(length & 1);
        }
        if (chunks.Any(c => c.Type is "ANIM" or "ANMF")) return Fail("Анимированные изображения не поддерживаются.");
        int width, height;
        var bitstream = chunks.FirstOrDefault(c => c.Type is "VP8 " or "VP8L");
        if (bitstream.Type is null) throw new InvalidDataException();
        var vp8x = chunks.FirstOrDefault(c => c.Type == "VP8X");
        if (vp8x.Type is not null)
        {
            if (vp8x.Length < 10) throw new InvalidDataException();
            width = 1 + (data[vp8x.Offset + 12] | data[vp8x.Offset + 13] << 8 | data[vp8x.Offset + 14] << 16);
            height = 1 + (data[vp8x.Offset + 15] | data[vp8x.Offset + 16] << 8 | data[vp8x.Offset + 17] << 16);
        }
        else if (bitstream.Type == "VP8 ")
        {
            var p = bitstream.Offset + 8;
            if (bitstream.Length < 10 || data[p + 3] != 0x9D || data[p + 4] != 0x01 || data[p + 5] != 0x2A) throw new InvalidDataException();
            width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p + 6)) & 0x3FFF;
            height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p + 8)) & 0x3FFF;
        }
        else
        {
            var p = bitstream.Offset + 8;
            if (bitstream.Length < 5 || data[p] != 0x2F) throw new InvalidDataException();
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p + 1));
            width = 1 + (int)(bits & 0x3FFF);
            height = 1 + (int)((bits >> 14) & 0x3FFF);
        }

        using var output = new MemoryStream(data.Length);
        output.Write("RIFF\0\0\0\0WEBP"u8);
        foreach (var chunk in chunks.Where(c => c.Type is "VP8X" or "ALPH" or "VP8 " or "VP8L"))
        {
            var start = (int)output.Position;
            output.Write(data, chunk.Offset, 8 + chunk.Length);
            if ((chunk.Length & 1) == 1) output.WriteByte(0);
            // В VP8X сбрасываются флаги ICC (0x20), EXIF (0x08), XMP (0x04) и анимации (0x02): эти блоки удалены.
            if (chunk.Type == "VP8X") { output.Position = start + 8; output.WriteByte((byte)(data[chunk.Offset + 8] & 0x10)); output.Position = output.Length; }
        }
        var result = output.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), (uint)(result.Length - 8));
        return Sized("image/webp", result, width, height);
    }

    private static Result Sized(string type, byte[] data, int width, int height) =>
        width < MinSide || height < MinSide || width > MaxSide || height > MaxSide
            ? Fail("Размер фото должен быть от 32 до 1024 пикселей по каждой стороне.")
            : new Result(true, null, type, data, width, height);

    private static Result Fail(string error) => new(false, error);
    private static string Ascii(byte[] data, int offset, int count) => Encoding.ASCII.GetString(data, offset, count);
}
