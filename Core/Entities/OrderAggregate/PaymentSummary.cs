using System.ComponentModel.DataAnnotations;

namespace Core.Entities.OrderAggregate;

public class PaymentSummary
{
    // Text, because a number would turn "0042" into 42
    [RegularExpression(@"^\d{4}$")]
    public required string Last4 { get; set; }
    public required string Brand { get; set; }
    public int ExpMonth { get; set; }
    public int ExpYear { get; set; }
}
