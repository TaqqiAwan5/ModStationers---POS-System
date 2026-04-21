using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ModStationers.Filters
{
    public class AuthenticationFilter : IActionFilter
    {
        public void OnActionExecuting(ActionExecutingContext context)
        {
            // Check if user is logged in by checking session
            var isAuthenticated = context.HttpContext.Session.GetString("UserId") != null;
            
            if (!isAuthenticated)
            {
                // Redirect to login page if not authenticated
                context.Result = new RedirectToActionResult("Create", "Users", null);
            }
        }

        public void OnActionExecuted(ActionExecutedContext context)
        {
            // Code to run after the action executes
            // Not needed for authentication check
        }
    }
}