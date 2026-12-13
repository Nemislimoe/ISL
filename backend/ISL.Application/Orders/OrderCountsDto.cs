namespace ISL.Application.Orders;

public record OrderCountsDto(int All, int Active, int Completed, int Cancelled);