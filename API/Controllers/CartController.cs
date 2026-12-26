using Core.Entities;
using Core.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

public class CartController(ICartService cartService, IUnitOfWork unit) : BaseApiController
{
    [HttpGet]
    public async Task<ActionResult<ShoppingCart>> GetCartById(string id)
    {
        var cart = await cartService.GetCartAsync(id);

        if (cart == null) return Ok(new ShoppingCart{Id = id});

        await RefreshPrices(cart);

        return Ok(cart);
    }

    // A sale may have started or ended since the items were added. Checkout calculates the prices again.
    private async Task RefreshPrices(ShoppingCart cart)
    {
        var products = await unit.Repository<Product>()
            .GetOfIdsAsync(cart.Items.Select(x => x.ProductId).Distinct().ToList());
        var now = DateTime.UtcNow;

        foreach (var item in cart.Items)
        {
            var product = products.FirstOrDefault(x => x.Id == item.ProductId);
            var variant = product?.Variants.Find(x => x.Id == item.VariantId);

            if (product != null && (variant != null || product.Variants.Count == 0))
                item.Price = product.PriceAt(now, variant);
        }
    }

    [HttpPost]
    public async Task<ActionResult<ShoppingCart>> UpdateCart(ShoppingCart cart)
    {
        // Payment details are set by the server only, never taken from the browser
        var existingCart = await cartService.GetCartAsync(cart.Id);
        cart.PaymentIntentId = existingCart?.PaymentIntentId;
        cart.ClientSecret = existingCart?.ClientSecret;

        var updatedCart = await cartService.SetCartAsync(cart);

        if (updatedCart == null) return BadRequest("Problem with cart");

        return updatedCart;
    }

    [HttpDelete]
    public async Task<ActionResult> DeleteCart(string id)
    {
        // The cart may already be gone: the Stripe webhook also clears it once paid
        await cartService.DeleteCartAsync(id);

        return Ok();
    }
}
