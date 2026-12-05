using System.Buffers.Binary;
using System.Security.Cryptography;
using FaizaDistribution.Application;

namespace FaizaDistribution.Infrastructure.Services;

/// <summary>AES-256-GCM блоками по 1 МБ. Номер блока входит в nonce, признак последнего блока подписан: перестановка и обрезка файла обнаруживаются.</summary>
public static class BackupCrypto
{
    private const int Block = 1024 * 1024, Tag = 16;
    private static ReadOnlySpan<byte> Magic => "FZB1"u8;

    public static byte[]? Key(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { if (Convert.FromBase64String(value) is { Length: 32 } key) return key; } catch (FormatException) { }
        throw new InvalidOperationException("Backups:EncryptionKey must be 32 bytes in Base64.");
    }

    public static bool IsEncrypted(string file)
    {
        Span<byte> head = stackalloc byte[4];
        using var stream = File.OpenRead(file);
        return stream.ReadAtLeast(head, 4, false) == 4 && head.SequenceEqual(Magic);
    }

    public static void Encrypt(string source, string target, byte[] key)
    {
        using var input = File.OpenRead(source);
        using var output = File.Create(target);
        using var aes = new AesGcm(key, Tag);
        var nonce = new byte[12];
        RandomNumberGenerator.Fill(nonce.AsSpan(0, 8));
        output.Write(Magic);
        output.Write(nonce, 0, 8);
        byte[] plain = new byte[Block], cipher = new byte[Block], tag = new byte[Tag];
        for (uint index = 0; ; index++)
        {
            var count = input.ReadAtLeast(plain, Block, false);
            var last = input.Position == input.Length;
            BinaryPrimitives.WriteUInt32BigEndian(nonce.AsSpan(8), index);
            aes.Encrypt(nonce, plain.AsSpan(0, count), cipher.AsSpan(0, count), tag, [last ? (byte)1 : (byte)0]);
            output.Write(cipher, 0, count);
            output.Write(tag);
            if (last) break;
        }
    }

    public static void Decrypt(string source, string target, byte[]? key)
    {
        if (key is null) throw new BusinessException("Копия зашифрована. Задайте ключ Backups__EncryptionKey, с которым она создана.");
        using var input = File.OpenRead(source);
        using var output = File.Create(target);
        using var aes = new AesGcm(key, Tag);
        input.Position = 4;
        var nonce = new byte[12];
        input.ReadExactly(nonce, 0, 8);
        byte[] buffer = new byte[Block + Tag], plain = new byte[Block];
        try
        {
            for (uint index = 0; ; index++)
            {
                var count = input.ReadAtLeast(buffer, buffer.Length, false) - Tag;
                if (count < 0) throw new InvalidDataException("Файл копии обрезан.");
                var last = input.Position == input.Length;
                BinaryPrimitives.WriteUInt32BigEndian(nonce.AsSpan(8), index);
                aes.Decrypt(nonce, buffer.AsSpan(0, count), buffer.AsSpan(count, Tag), plain.AsSpan(0, count), [last ? (byte)1 : (byte)0]);
                output.Write(plain, 0, count);
                if (last) return;
            }
        }
        catch (CryptographicException) { throw new BusinessException("Копию не удалось расшифровать: неверный ключ или файл повреждён."); }
    }
}
