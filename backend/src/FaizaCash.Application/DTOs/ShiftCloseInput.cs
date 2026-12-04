namespace FaizaCash.Application;

public sealed record ShiftCloseInput(decimal ClosingBalance, string? Note = null);
