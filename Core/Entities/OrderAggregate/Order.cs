using Core.Interfaces;

namespace Core.Entities.OrderAggregate;

public class Order : BaseEntity, IDtoConvertible
{
    public DateTime OrderDate { get; set; } = DateTime.UtcNow;
    public required string BuyerEmail { get; set; }
    public ShippingAddress ShippingAddress { get; set; } = null!;
    public DeliveryMethod DeliveryMethod { get; set; } = null!;

    /// <summary>Can be empty until the order is paid.</summary>
    public PaymentSummary? PaymentSummary { get; set; }
    public List<OrderItem> OrderItems { get; set; } = [];
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public string? TaxName { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal TaxAmount { get; set; }

    /// <summary>True: the tax is part of the prices. False: it was added on top.</summary>
    public bool TaxIncluded { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public required string PaymentIntentId { get; set; }
    public decimal RefundedAmount { get; set; }
    public string? Carrier { get; set; }
    public string? TrackingNumber { get; set; }
    public DateTime? ShippedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }

    public decimal GetTotal()
    {
        return Subtotal - Discount + DeliveryMethod.Price + (TaxIncluded ? 0 : TaxAmount);
    }
}
