using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using IskurOtomasyon.Models;

namespace IskurOtomasyon.Controllers;

public class HomeController : Controller
{
    // Uygulamanın başlangıç sayfası giriş ekranıdır
    public IActionResult Index() => RedirectToAction("Login", "Account");

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
