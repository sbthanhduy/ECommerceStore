using API.DTOs;
using API.Extensions;
using Core.Entities.OrderAggregate;
using Core.Interfaces;
using Core.Specifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[Authorize(Roles = "Admin")]
public class AdminController(IUnitOfWork unit, IOrderFulfilmentService fulfilment) : BaseApiController
{
    [HttpGet("orders")]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> GetOrders([FromQuery]OrderSpecParams specParams)
    {
        var spec = new OrderSpecification(specParams);

        return await CreatePagedResult(unit.Repository<Order>(), spec, specParams.PageIndex, 
            specParams.PageSize, o => o.ToDto());
    }

    [HttpGet("orders/{id:int}")]
    public async Task<ActionResult<OrderDto>> GetOrderById(int id)
    {
        var spec = new OrderSpecification(id);
        
        var order = await unit.Repository<Order>().GetEntityWithSpec(spec);

        if (order == null) return BadRequest("No order with that id");

        return order.ToDto();
    }

    [HttpPost("orders/{id:int}/ship")]
    public async Task<ActionResult<OrderDto>> ShipOrder(int id, ShipOrderDto dto)
    {
        return ToResult(await fulfilment.ShipAsync(id, dto.Carrier, dto.TrackingNumber));
    }

    [HttpPost("orders/{id:int}/deliver")]
    public async Task<ActionResult<OrderDto>> MarkOrderDelivered(int id)
    {
        return ToResult(await fulfilment.MarkDeliveredAsync(id));
    }

    [HttpPost("orders/refund/{id:int}")]
    public async Task<ActionResult<OrderDto>> RefundOrder(int id, RefundOrderDto dto)
    {
        return ToResult(await fulfilment.RefundAsync(id, dto.Amount, dto.Restock));
    }

    private ActionResult<OrderDto> ToResult(Order? order)
    {
        return order == null ? BadRequest("No order with that id") : order.ToDto();
    }
}
