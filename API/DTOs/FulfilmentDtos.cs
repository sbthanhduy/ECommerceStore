using System.ComponentModel.DataAnnotations;

namespace API.DTOs;

public record ShipOrderDto([Required, StringLength(50)] string Carrier,
    [Required, StringLength(100)] string TrackingNumber);

/// <param name="Amount">Leave out to refund everything that is left.</param>
public record RefundOrderDto(decimal? Amount = null, bool Restock = false);
