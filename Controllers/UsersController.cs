using Microsoft.AspNetCore.Mvc;
using ModStationers.Data;
using ModStationers.Models;
using System.Linq;
using System;

namespace ModStationers.Controllers
{
    [Route("users")]
    public class UsersController : Controller
    {
        private readonly ApplicationDbContext _context;

        public UsersController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: /users/login (Show login page)
        [HttpGet("login")]
        public IActionResult Create()
        {
            // If user is already logged in, redirect to dashboard
            if (HttpContext.Session.GetString("UserId") != null)
            {
                return RedirectToAction("Index", "DashBoard");
            }
            return View();  // Ensure it loads 'Create.cshtml'
        }

        // POST: /users/login (Handle login form submission)
        [HttpPost("login")]
        public IActionResult Login([FromForm] string email, [FromForm] string password)
        {
            Console.WriteLine("\n=== LOGIN ATTEMPT STARTED ===");
            Console.WriteLine($"Timestamp: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}");
            Console.WriteLine($"Email: {email}");
            Console.WriteLine($"Password provided: {(string.IsNullOrEmpty(password) ? "[empty]" : "[has value]")}");

            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                Console.WriteLine("❌ Validation failed - empty email or password");
                ModelState.AddModelError("", "Both email and password are required.");
                return View(); // Returns to the login view with errors
            }

            var user = _context.Users.FirstOrDefault(u => u.Email == email);

            if (user == null)
            {
                Console.WriteLine("❌ User not found in database");
                ModelState.AddModelError("", "Invalid login attempt.");
                return View(); // Returns to the login view
            }

            try
            {
                if (!BCrypt.Net.BCrypt.Verify(password, user.Password))
                {
                    Console.WriteLine("❌ Password verification failed");
                    ModelState.AddModelError("", "Invalid login attempt.");
                    return View(); // Returns to the login view
                }

                Console.WriteLine("✅ Login successful!");
                
                // Store user information in session
                HttpContext.Session.SetString("UserId", user.Id.ToString());
                HttpContext.Session.SetString("UserName", $"{user.FirstName} {user.LastName}");
                HttpContext.Session.SetString("UserEmail", user.Email);
                
                return RedirectToAction("Index","DashBoard");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠ Password verification error: {ex.Message}");
                ModelState.AddModelError("", "An error occurred during login. Please try again.");
                return View(); // Returns to the login view
            }
        }
    
        // GET: /users/logout (Handle user logout)
        [HttpGet("logout")]
        public IActionResult Logout()
        {
            // Clear any session variables or authentication cookies
            HttpContext.Session.Clear();
            
            // Log the logout
            Console.WriteLine("User logged out successfully");
            
            // Redirect to login page
            TempData["SuccessMessage"] = "You have been logged out successfully.";
            return RedirectToAction("Create", "Users");
        }

        // GET: /users/signup (Show signup page)
        [HttpGet("signup")]
        public IActionResult Signup()
        {
            return View("Signup");  // Ensure it loads 'Signup.cshtml'
        }

        // POST: /users/signup (Handle signup form submission)
        [HttpPost("signup")]
        public IActionResult Signup([FromForm] User user)
        {
            if (!ModelState.IsValid)
            {
                return View(user);
            }

            // Check if email already exists
            if (_context.Users.Any(u => u.Email == user.Email))
            {
                ModelState.AddModelError("Email", "Email already exists.");
                return View(user);
            }

            // Create new user with hashed password
            var newUser = new User
            {
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email,
                Phone = user.Phone,
                Password = BCrypt.Net.BCrypt.HashPassword(user.Password), // Hash the password
                Role = user.Role,
                CreatedAt = DateTime.Now
            };

            _context.Users.Add(newUser);
            _context.SaveChanges();
            
            // Automatically log in the user after successful registration
            HttpContext.Session.SetString("UserId", newUser.Id.ToString());
            HttpContext.Session.SetString("UserName", $"{newUser.FirstName} {newUser.LastName}");
            HttpContext.Session.SetString("UserEmail", newUser.Email);

            TempData["SuccessMessage"] = "Registration successful! Welcome to ModStationers.";
            return RedirectToAction("Index", "DashBoard");
        }
    }
}