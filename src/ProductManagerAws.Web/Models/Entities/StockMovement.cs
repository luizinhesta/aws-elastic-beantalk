namespace ProductManagerAws.Web.Models.Entities;

public class StockMovement
{
    public string ProductId { get; set; } = string.Empty;
    public string CreatedAtMovementId { get; set; } = string.Empty;
    public string MovementType { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public int PreviousQuantity { get; set; }
    public int NewQuantity { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}
