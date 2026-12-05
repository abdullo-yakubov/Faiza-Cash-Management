using Microsoft.AspNetCore.DataProtection;
using System.Globalization;
using System.Security.Cryptography;

namespace FaizaDistribution.Infrastructure;

public enum RecoveryLinkState { Valid, Invalid, Expired }

/// <summary>
/// Одноразовая ссылка смены пароля. Токен подписан и зашифрован Data Protection и содержит отпечаток
/// текущего хеша пароля: после смены пароля ссылка перестаёт действовать. В базе токен не хранится.
/// </summary>
public sealed class RecoveryLinks(IDataProtectionProvider keys, TimeProvider? clock = null)
{
    public static readonly TimeSpan EmailLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan AdminLifetime = TimeSpan.FromHours(24);
    private readonly IDataProtector protector = keys.CreateProtector("FaizaCash.EmailPasswordRecovery.v2");
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    public string Issue(Guid id, string passwordHash) => Issue(id, passwordHash, EmailLifetime);

    public string Issue(Guid id, string passwordHash, TimeSpan lifetime)
    {
        var expires = time.GetUtcNow().Add(lifetime).ToUnixTimeSeconds();
        return protector.Protect($"{id}|{Tokens.Hash(passwordHash)}|{expires.ToString(CultureInfo.InvariantCulture)}");
    }

    public (Guid UserId, string PasswordStamp)? Read(string? token) =>
        Inspect(token) is { State: RecoveryLinkState.Valid } link ? (link.UserId, link.PasswordStamp) : null;

    public (RecoveryLinkState State, Guid UserId, string PasswordStamp) Inspect(string? token)
    {
        if (token is not { Length: > 0 and <= 2048 }) return (RecoveryLinkState.Invalid, Guid.Empty, "");
        try
        {
            var fields = protector.Unprotect(token).Split('|');
            if (fields.Length != 3 || !Guid.TryParse(fields[0], out var id) || !long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var expires))
                return (RecoveryLinkState.Invalid, Guid.Empty, "");
            return time.GetUtcNow().ToUnixTimeSeconds() >= expires ? (RecoveryLinkState.Expired, id, fields[1]) : (RecoveryLinkState.Valid, id, fields[1]);
        }
        catch (CryptographicException) { return (RecoveryLinkState.Invalid, Guid.Empty, ""); }
    }
}
