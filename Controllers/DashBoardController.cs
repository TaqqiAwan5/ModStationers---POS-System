using Microsoft.AspNetCore.Mvc;
using ModStationers.Filters;

namespace ModStationers.Controllers
{
    [TypeFilter(typeof(AuthenticationFilter))]
    public class DashBoardController : Controller
    {
        // GET: DashBoard/Index
        public IActionResult Index()
        {
            // Return the view for the dashboard
            return View();
        }
    }
}