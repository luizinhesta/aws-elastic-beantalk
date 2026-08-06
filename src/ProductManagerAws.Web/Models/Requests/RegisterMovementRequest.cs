using ProductManagerAws.Web.Models.Enums;

namespace ProductManagerAws.Web.Models.Requests;

public record RegisterMovementRequest(
    string ProductId,
    MovementType Type,
    MovementReason Reason,
    int Quantity);
