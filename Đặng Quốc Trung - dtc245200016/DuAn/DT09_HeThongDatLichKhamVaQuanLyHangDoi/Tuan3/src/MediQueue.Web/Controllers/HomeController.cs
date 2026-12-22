using System.Diagnostics;
using MediQueue.Contracts.Discovery;
using MediQueue.Web.Clients;
using MediQueue.Web.Models.ViewModels;
using MediQueue.Web.Models.ViewModels.Discovery;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Web.Controllers;

public sealed class HomeController(IDoctorDiscoveryApiClient discovery) : Controller
{
    [HttpGet]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ApiClientResult<DoctorDiscoveryPage> result = await discovery.SearchAsync(null, new(PageSize: 10), ct);
        return View(new PublicHomeViewModel(result.Value, !result.Succeeded));
    }

    [HttpGet]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier
        });
    }
}
