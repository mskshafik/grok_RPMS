using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class ForecastsController : Controller
{
    private readonly ForecastService _forecast;
    public ForecastsController(ForecastService forecast) => _forecast = forecast;

    public async Task<IActionResult> Index(string scenario = "none")
    {
        ViewData["Title"] = "توقعات حالة الشبكة";
        ViewData["Nav"] = "forecast";
        return View(await _forecast.Build(scenario));
    }
}
