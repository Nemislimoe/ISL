namespace ISL.Application.Sales;

public record SalesStatsDto(
    decimal Revenue,
    int SoldCount,
    decimal AverageCheck,
    int AwaitingShipment);