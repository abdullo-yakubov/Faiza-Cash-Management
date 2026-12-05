namespace FaizaDistribution.Application;

public sealed record PostingItem(DateOnly Date, long? PostingSeq, string Type, decimal Amount);
