using Core.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

public class TaxController(ITaxService taxService) : BaseApiController
{
    [HttpGet]
    public ActionResult GetTax()
    {
        return Ok(new { taxService.DefaultCountry, Countries = taxService.GetCountries() });
    }
}
