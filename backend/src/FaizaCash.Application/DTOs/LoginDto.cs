namespace FaizaCash.Application;

public sealed record LoginDto(string? Login, string? Password, string? Code = null);
