using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using FaizaCash.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;

namespace FaizaCash.Infrastructure;

/// <summary>Одноразовые коды по RFC 6238: SHA-1, 30 секунд, 6 цифр.</summary>
public static class Totp
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Code(byte[] secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var hash = HMACSHA1.HashData(secret, counter);
        var offset = hash[^1] & 0x0f;
        var number = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset, 4)) & 0x7fffffff;
        return (number % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>Возвращает использованный шаг. Код с шагом не новее lastStep повторно не принимается.</summary>
    public static long? Match(byte[] secret, string code, long lastStep, DateTimeOffset now)
    {
        if (code.Length != 6 || !code.All(char.IsAsciiDigit)) return null;
        var current = now.ToUnixTimeSeconds() / 30;
        for (var step = current - 1; step <= current + 1; step++)
            if (step > lastStep && CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(Code(secret, step)), System.Text.Encoding.ASCII.GetBytes(code)))
                return step;
        return null;
    }

    public static string Base32(byte[] data)
    {
        var result = new System.Text.StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                result.Append(Alphabet[(buffer >> bits) & 31]);
            }
            buffer &= (1 << bits) - 1;
        }
        if (bits > 0) result.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return result.ToString();
    }
}

public sealed class TwoFactor(IDataProtectionProvider keys)
{
    private readonly IDataProtector protector = keys.CreateProtector("FaizaCash.TwoFactorSecret.v1");

    /// <summary>Создаёт новый секрет. До подтверждения кодом двухфакторный вход остаётся выключенным.</summary>
    public (string Secret, string Uri) Begin(User user)
    {
        var secret = RandomNumberGenerator.GetBytes(20);
        user.TotpSecret = protector.Protect(Convert.ToBase64String(secret));
        user.TotpEnabled = false;
        user.TotpLastStep = 0;
        var text = Totp.Base32(secret);
        return (text, $"otpauth://totp/{Uri.EscapeDataString("Faiza Cash:" + user.Login)}?secret={text}&issuer={Uri.EscapeDataString("Faiza Cash")}");
    }

    /// <summary>Проверяет код приложения или одноразовый резервный код и помечает его использованным.</summary>
    public bool Consume(User user, string? input)
    {
        var code = (input ?? "").Replace(" ", "").Replace("-", "").Trim().ToUpperInvariant();
        if (code.Length is 0 or > 32) return false;
        if (code.Length == 6)
        {
            if (!code.All(char.IsAsciiDigit) || Secret(user) is not { } secret || Totp.Match(secret, code, user.TotpLastStep, DateTimeOffset.UtcNow) is not { } step) return false;
            user.TotpLastStep = step;
            return true;
        }
        var hash = Tokens.Hash(code);
        if (!user.TotpEnabled || !user.RecoveryCodes.Contains(hash)) return false;
        user.RecoveryCodes = user.RecoveryCodes.Where(x => x != hash).ToArray();
        return true;
    }

    /// <summary>Резервные коды показываются один раз, в базе хранятся только их хеши.</summary>
    public static string[] Enable(User user)
    {
        var codes = Enumerable.Range(0, 8).Select(_ => Totp.Base32(RandomNumberGenerator.GetBytes(10))).ToArray();
        user.RecoveryCodes = codes.Select(Tokens.Hash).ToArray();
        user.TotpEnabled = true;
        return codes.Select(x => string.Join('-', x.Chunk(4).Select(part => new string(part)))).ToArray();
    }

    public static void Disable(User user)
    {
        user.TotpEnabled = false;
        user.TotpSecret = null;
        user.TotpLastStep = 0;
        user.RecoveryCodes = [];
    }

    /// <summary>В рабочей среде (Security:RequireTwoFactor=true) второй фактор обязателен для всех пяти ролей.
    /// Security:TwoFactorRoles позволяет сузить список, например для учебного стенда.</summary>
    public static bool SetupRequired(IConfiguration configuration, bool enabled, IEnumerable<string> roles)
    {
        if (enabled || !configuration.GetValue<bool>("Security:RequireTwoFactor")) return false;
        var required = (configuration["Security:TwoFactorRoles"] ?? "admin,accountant,cashier,manager,auditor")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return roles.Any(required.Contains);
    }

    private byte[]? Secret(User user)
    {
        if (user.TotpSecret is null) return null;
        try { return Convert.FromBase64String(protector.Unprotect(user.TotpSecret)); }
        catch (CryptographicException) { return null; }
    }
}
