using System.Globalization;
using System.Net;
using System.Text;
using Core.Entities;
using Core.Entities.OrderAggregate;
using Infrastructure.Helpers;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services;

/// <summary>The texts of all emails. Add the result to the outbox to send it.</summary>
public class StoreEmails(IOptions<EmailSettings> options)
{
    private static readonly CultureInfo Dollars = CultureInfo.GetCultureInfo("en-US");
    private readonly EmailSettings _settings = options.Value;

    /// <param name="code">Base64Url encoded confirmation token</param>
    public OutboxEmail ConfirmEmail(AppUser user, string code) => Build(user.Email!,
        "Confirm your email address",
        $"<p>Hi {Encode(user.FirstName)},</p><p>Please confirm that this is your email address.</p>",
        "Confirm email", $"account/confirm-email?userId={Uri.EscapeDataString(user.Id)}&code={code}");

    /// <param name="code">Base64Url encoded reset token</param>
    public OutboxEmail ResetPassword(string email, string code) => Build(email,
        "Reset your password",
        "<p>We received a request to reset your password. If it wasn't you, you can ignore this email.</p>",
        "Choose a new password", $"account/reset-password?email={Uri.EscapeDataString(email)}&code={code}");

    public OutboxEmail OrderConfirmation(Order order)
    {
        var body = new StringBuilder("<p>Thank you for your order. We have received your payment.</p><table width=\"100%\">");

        foreach (var item in order.OrderItems)
        {
            body.Append(Row($"{item.Quantity} x {ItemName(item.ItemOrdered)}", item.Price * item.Quantity));
        }

        if (order.Discount > 0) body.Append(Row("Discount", -order.Discount));

        body.Append(Row("Delivery", order.DeliveryMethod.Price));

        var tax = $"{order.TaxName} {order.TaxPercent:0.##}%";
        if (!order.TaxIncluded && order.TaxAmount > 0) body.Append(Row(tax, order.TaxAmount));

        body.Append(Row("Total", order.GetTotal()));
        if (order.TaxIncluded && order.TaxAmount > 0) body.Append(Row($"Includes {tax}", order.TaxAmount));

        body.Append("</table>");

        return ForOrder(order, $"Order #{order.Id} confirmed", body.ToString());
    }

    public OutboxEmail OrderShipped(Order order) => ForOrder(order, $"Order #{order.Id} is on its way",
        $"<p>Your order has been shipped with {Encode(order.Carrier)}.</p>" +
        $"<p>Tracking number: <strong>{Encode(order.TrackingNumber)}</strong></p>");

    public OutboxEmail OrderRefunded(Order order, decimal amount) => ForOrder(order, $"Refund for order #{order.Id}",
        $"<p>We have refunded {Money(amount)}. It can take 5 to 10 days to appear on your statement.</p>");

    public OutboxEmail OrderCancelled(Order order, decimal refunded) => ForOrder(order, $"Order #{order.Id} cancelled",
        $"<p>Your order has been cancelled and we have refunded {Money(refunded)}. " +
        "It can take 5 to 10 days to appear on your statement.</p>");

    private OutboxEmail ForOrder(Order order, string subject, string body) =>
        Build(order.BuyerEmail, subject, body, "View your order", $"orders/{order.Id}");

    private OutboxEmail Build(string to, string subject, string body, string buttonText, string path)
    {
        var link = WebUtility.HtmlEncode($"{_settings.ClientUrl.TrimEnd('/')}/{path}");

        return new OutboxEmail
        {
            To = to,
            Subject = subject,
            HtmlBody = $"""
                <div style="font-family:Arial,sans-serif;max-width:560px;margin:auto;color:#222">
                <h2>{Encode(_settings.StoreName)}</h2>
                {body}
                <p><a href="{link}" style="display:inline-block;padding:12px 20px;background:#7d00fa;color:#fff;text-decoration:none;border-radius:6px">{buttonText}</a></p>
                </div>
                """
        };
    }

    private static string ItemName(ProductItemOrdered item) =>
        item.VariantName == null ? item.ProductName : $"{item.ProductName} ({item.VariantName})";

    private static string Row(string label, decimal amount) =>
        $"<tr><td>{Encode(label)}</td><td align=\"right\">{Money(amount)}</td></tr>";

    private static string Money(decimal amount) => amount.ToString("C", Dollars);

    // Names come from customers, so they must not be able to add HTML to our emails
    private static string Encode(string? text) => WebUtility.HtmlEncode(text ?? "");
}
