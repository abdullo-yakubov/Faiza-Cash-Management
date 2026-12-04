namespace FaizaCash.Infrastructure.Settings;

/// <summary>Backup settings, section <c>Backups</c>.</summary>
public sealed class BackupSettings
{
    public const string SectionName = "Backups";
    public const int DefaultRetentionDays = 30;

    /// <summary>Backup folder; defaults to <c>.runtime/backups</c> under the content root.</summary>
    public string? Directory { get; set; }

    /// <summary>Folder with pg_dump and pg_restore; empty means they are on PATH.</summary>
    public string? PostgresBin { get; set; }

    /// <summary>32 bytes in Base64. Secret: without it backups are stored unencrypted.</summary>
    public string? EncryptionKey { get; set; }

    /// <summary>Automatic backup interval in hours; 0 turns scheduling off.</summary>
    public double IntervalHours { get; set; }

    /// <summary>Days to keep backups; not set means <see cref="DefaultRetentionDays"/>.</summary>
    public int? RetentionDays { get; set; }
}
