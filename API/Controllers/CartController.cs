using Core.Entities;
using Core.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

public class CartController(ICartService cartService) : BaseApiController
{
    [HttpGet]
    public async Task<ActionResult<ShoppingCart>> GetCartById(string id)
    {
        var cart = await cartService.GetCartAsync(id);

        return Ok(cart ?? new ShoppingCart{Id = id});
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
