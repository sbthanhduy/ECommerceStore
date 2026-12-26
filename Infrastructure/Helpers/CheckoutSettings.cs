namespace Infrastructure.Helpers;

public class CheckoutSettings
{
    /// <summary>How long a customer has to pay before the items go back in stock.</summary>
    public int ReservationMinutes { get; set; } = 15;
}
