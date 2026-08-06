using System.Text.Json;
using ProductManagerAws.Web.Infrastructure.DynamoDb;
using ProductManagerAws.Web.Models;
using ProductManagerAws.Web.Models.Entities;
using ProductManagerAws.Web.Models.Enums;
using ProductManagerAws.Web.Models.Pagination;
using ProductManagerAws.Web.Models.Requests;

namespace ProductManagerAws.Web.Services;

/// <summary>
/// Service responsible for registering stock movements with atomic stock updates
/// and querying movement history.
/// </summary>
public class StockMovementService : IStockMovementService
{
    private readonly IProductRepository _productRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IAuditService _auditService;
    private readonly IUserRepository _userRepository;
    private readonly ILogger<StockMovementService> _logger;

    private const int MinQuantity = 1;
    private const int MaxQuantity = 99_999;
    private const int DefaultPageSize = 20;

    public StockMovementService(
        IProductRepository productRepository,
        IStockMovementRepository stockMovementRepository,
        IAuditService auditService,
        IUserRepository userRepository,
        ILogger<StockMovementService> logger)
    {
        _productRepository = productRepository ?? throw new ArgumentNullException(nameof(productRepository));
        _stockMovementRepository = stockMovementRepository ?? throw new ArgumentNullException(nameof(stockMovementRepository));
        _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
        _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<Result<StockMovement>> RegisterMovementAsync(RegisterMovementRequest request, string userId)
    {
        // Validate quantity range
        if (request.Quantity < MinQuantity || request.Quantity > MaxQuantity)
        {
            return Result<StockMovement>.Failure(
                $"Quantidade deve estar entre {MinQuantity} e {MaxQuantity:N0}.");
        }

        // Validate product exists
        var product = await _productRepository.GetByIdAsync(request.ProductId);
        if (product == null)
        {
            return Result<StockMovement>.Failure("Produto não encontrado.");
        }

        // Determine the delta (positive for entry, negative for exit)
        var isExit = IsExitMovement(request.Type, request.Reason);
        var quantityDelta = isExit ? -request.Quantity : request.Quantity;

        // Perform atomic stock update with condition expression
        var previousQuantity = await _productRepository.UpdateStockAtomicAsync(
            request.ProductId, quantityDelta, isExit);

        if (previousQuantity == null)
        {
            return Result<StockMovement>.Failure("Estoque insuficiente.");
        }

        var newQuantity = previousQuantity.Value + quantityDelta;

        // Create movement record
        var now = DateTime.UtcNow;
        var movementId = Guid.NewGuid().ToString();
        var createdAt = now.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        var sortKey = $"{createdAt}#{movementId}";

        var movement = new StockMovement
        {
            ProductId = request.ProductId,
            CreatedAtMovementId = sortKey,
            MovementType = request.Type.ToString(),
            Reason = request.Reason.ToString(),
            Quantity = request.Quantity,
            PreviousQuantity = previousQuantity.Value,
            NewQuantity = newQuantity,
            UserId = userId,
            CreatedAt = createdAt
        };

        await _stockMovementRepository.PutAsync(movement);

        _logger.LogInformation(
            "Stock movement registered: ProductId={ProductId}, Type={MovementType}, Reason={Reason}, " +
            "Quantity={Quantity}, PreviousQuantity={PreviousQuantity}, NewQuantity={NewQuantity}, UserId={UserId}",
            movement.ProductId, movement.MovementType, movement.Reason,
            movement.Quantity, movement.PreviousQuantity, movement.NewQuantity, userId);

        // Record audit entry
        await RecordAuditAsync(movement, product, userId);

        return Result<StockMovement>.Success(movement);
    }

    /// <inheritdoc />
    public async Task<PagedResult<StockMovement>> GetHistoryAsync(string productId, int page, int pageSize)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = DefaultPageSize;
        if (pageSize > DefaultPageSize) pageSize = DefaultPageSize;

        // Get all movements for the product (ordered by date descending from repository)
        var allMovements = await _stockMovementRepository.GetByProductIdAsync(productId);

        var totalItems = allMovements.Count;
        var totalPages = totalItems == 0 ? 1 : (int)Math.Ceiling((double)totalItems / pageSize);

        var items = allMovements
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new PagedResult<StockMovement>
        {
            Items = items,
            TotalItems = totalItems,
            CurrentPage = page,
            TotalPages = totalPages,
            PageSize = pageSize
        };
    }

    /// <summary>
    /// Determines whether the movement is an exit (decreases stock).
    /// Exit type always decreases stock.
    /// Entry type always increases stock.
    /// Adjustment type direction depends on Reason:
    /// - Sale, Loss: decreases stock (exit)
    /// - Purchase, Return, InventoryCorrection: increases stock (entry)
    /// </summary>
    private static bool IsExitMovement(MovementType type, MovementReason reason)
    {
        return type switch
        {
            MovementType.Exit => true,
            MovementType.Entry => false,
            MovementType.Adjustment => reason is MovementReason.Sale or MovementReason.Loss,
            _ => false
        };
    }

    /// <summary>
    /// Records an audit entry for the stock movement.
    /// </summary>
    private async Task RecordAuditAsync(StockMovement movement, Product product, string userId)
    {
        try
        {
            var user = await _userRepository.GetByIdAsync(userId);
            var userEmail = user?.Email ?? "unknown";

            var oldValues = JsonSerializer.Serialize(new
            {
                product.StockQuantity,
                PreviousQuantity = movement.PreviousQuantity
            });

            var newValues = JsonSerializer.Serialize(new
            {
                StockQuantity = movement.NewQuantity,
                movement.MovementType,
                movement.Reason,
                movement.Quantity,
                movement.NewQuantity
            });

            await _auditService.RecordAsync(new AuditEntry(
                EntityType: "StockMovement",
                EntityId: movement.ProductId,
                Action: $"StockMovement:{movement.MovementType}",
                UserId: userId,
                UserEmail: userEmail,
                OldValues: oldValues,
                NewValues: newValues));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to record audit for stock movement on product {ProductId}. Movement was persisted.",
                movement.ProductId);
        }
    }
}
