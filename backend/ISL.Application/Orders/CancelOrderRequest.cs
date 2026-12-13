using ISL.Domain.Entities;

namespace ISL.Application.Orders;

public record CancelOrderRequest(CancelReason? Reason, string? Comment);