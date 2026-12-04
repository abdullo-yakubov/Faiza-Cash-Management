namespace FaizaDistribution.Application;

/// <summary>Подтверждение получения: кто принял товар и примечание.</summary>
public sealed record DeliveryConfirmationInput(string? ReceivedByName, string? Note);
