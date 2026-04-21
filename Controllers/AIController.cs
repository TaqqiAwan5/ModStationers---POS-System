using Microsoft.AspNetCore.Mvc;
using ModStationers.Data;
using ModStationers.Models;
using ModStationers.Filters;
using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace ModStationers.Controllers
{
    [TypeFilter(typeof(AuthenticationFilter))]
    public class AIController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly HttpClient _httpClient;
        private readonly ILogger<AIController> _logger;
        private const string GEMINI_API_BASE_URL = "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.0-flash:generateContent";

        public AIController(ApplicationDbContext context, IConfiguration configuration, ILogger<AIController> logger)
        {
            _context = context;
            _configuration = configuration;
            _httpClient = new HttpClient();
            _logger = logger;
        }

        public async Task<IActionResult> Index()
        {
            try
            {
                var salesData = await _context.Sales
                    .Include(s => s.InventoryItem)
                    .OrderByDescending(s => s.SaleDate)
                    .Take(100)
                    .ToListAsync();

                if (salesData == null || !salesData.Any())
                {
                    ViewBag.Error = "No sales data available for analysis";
                    ViewBag.SalesData = new List<Sale>();
                    return View();
                }

                ViewBag.SalesData = salesData;
                return View();
            }
            catch (Exception ex)
            {
                ViewBag.Error = $"Error loading sales data: {ex.Message}";
                ViewBag.SalesData = new List<Sale>();
                return View();
            }
        }

        [HttpPost]
        public async Task<IActionResult> GenerateInsights()
        {
            _logger.LogInformation("GenerateInsights method triggered");

            try
            {
                var salesData = await _context.Sales
                    .Include(s => s.InventoryItem)
                    .OrderByDescending(s => s.SaleDate)
                    .Take(100)
                    .ToListAsync();

                if (salesData == null || !salesData.Any())
                {
                    _logger.LogWarning("No sales data available for analysis");
                    ViewBag.Error = "No sales data available for analysis";
                    ViewBag.SalesData = new List<Sale>();
                    return View("Index");
                }

                _logger.LogInformation("Sales data retrieved successfully");

                var totalSales = salesData.Sum(s => s.Price * s.Quantity);
                var totalItems = salesData.Sum(s => s.Quantity);
                var uniqueItems = salesData.Select(s => s.InventoryItemId).Distinct().Count();

                var prompt = $@"Analyze this sales data and provide insights:
Total Sales: ${totalSales}
Total Items Sold: {totalItems}
Unique Products: {uniqueItems}
Recent Sales Trends:
{string.Join("\n", salesData.Select(s => $"- {s.SaleDate:yyyy-MM-dd}: {s.Quantity} x {s.InventoryItem.Name} at ${s.Price}"))}

Provide:
1. Key sales trends
2. Top performing products
3. Recommendations for inventory management
4. Profit optimization suggestions";

                _logger.LogInformation("Prompt generated for API call");

                var apiKey = _configuration["GeminiApiKey"];
                if (string.IsNullOrEmpty(apiKey))
                {
                    _logger.LogError("API key is missing");
                    ViewBag.Error = "API key is missing. Please configure it in the application settings.";
                    ViewBag.SalesData = salesData;
                    return View("Index");
                }

                var requestBody = new
                {
                    contents = new[]
                    {
                        new
                        {
                            role = "user",
                            parts = new[]
                            {
                                new { text = prompt }
                            }
                        }
                    }
                };

                var jsonContent = JsonSerializer.Serialize(requestBody);

                var response = await _httpClient.PostAsync(
                    $"{GEMINI_API_BASE_URL}?key={apiKey}",
                    new StringContent(jsonContent, Encoding.UTF8, "application/json")
                );

                if (!response.IsSuccessStatusCode)
                {
                    var errorResponse = await response.Content.ReadAsStringAsync();
                    _logger.LogError($"API Error: {response.StatusCode} - {errorResponse}");
                    ViewBag.Error = $"API Error: {response.StatusCode} - {errorResponse}";
                    ViewBag.SalesData = salesData;
                    return View("Index");
                }

                var jsonResponse = await response.Content.ReadAsStringAsync();
                _logger.LogInformation($"API Response: {jsonResponse}");

                try
                {
                    var analysisResponse = JsonDocument.Parse(jsonResponse);
                    
                    // Log the structure of the response to help with debugging
                    _logger.LogInformation($"JSON Response Structure: {JsonSerializer.Serialize(analysisResponse.RootElement)}");
                    
                    // More robust path navigation - handle different response structures
                    if (analysisResponse.RootElement.TryGetProperty("candidates", out var candidatesElement) &&
                        candidatesElement.GetArrayLength() > 0)
                    {
                        string text = null;
                        
                        // Try the expected path first
                        try {
                            text = candidatesElement[0]
                                .GetProperty("content")
                                .GetProperty("parts")[0]
                                .GetProperty("text")
                                .GetString();
                        }
                        catch (Exception ex) {
                            _logger.LogWarning($"Could not extract text using primary path: {ex.Message}");
                        }
                        
                        // If that didn't work, try alternate paths
                        if (string.IsNullOrEmpty(text))
                        {
                            try {
                                // Try a different property path
                                if (candidatesElement[0].TryGetProperty("content", out var contentElement))
                                {
                                    if (contentElement.ValueKind == JsonValueKind.Object && 
                                        contentElement.TryGetProperty("parts", out var partsElement) && 
                                        partsElement.ValueKind == JsonValueKind.Array && 
                                        partsElement.GetArrayLength() > 0)
                                    {
                                        var firstPart = partsElement[0];
                                        if (firstPart.TryGetProperty("text", out var textElement))
                                        {
                                            text = textElement.GetString();
                                        }
                                    }
                                }
                            }
                            catch (Exception ex) {
                                _logger.LogWarning($"Could not extract text using alternate path: {ex.Message}");
                            }
                        }
                        
                        if (!string.IsNullOrEmpty(text))
                        {
                            ViewBag.Analysis = text;
                            ViewBag.SalesData = salesData;
                            return View("Index");
                        }
                        else
                        {
                            // If we got this far, we found candidates but couldn't extract text
                            _logger.LogWarning("Found candidates but couldn't extract text");
                            ViewBag.Error = "API returned a response but text content could not be extracted";
                            ViewBag.Analysis = "Raw response: " + jsonResponse.Substring(0, Math.Min(500, jsonResponse.Length)) + "...";
                            ViewBag.SalesData = salesData;
                            return View("Index");
                        }
                    }
                    else
                    {
                        // If we can't find candidates, try direct text extraction
                        string directText = null;
                        try {
                            if (analysisResponse.RootElement.TryGetProperty("text", out var textElement)) {
                                directText = textElement.GetString();
                            }
                        }
                        catch (Exception ex) {
                            _logger.LogWarning($"Could not extract direct text: {ex.Message}");
                        }

                        if (!string.IsNullOrEmpty(directText)) {
                            ViewBag.Analysis = directText;
                            ViewBag.SalesData = salesData;
                            return View("Index");
                        }
                    }
                }
                catch (JsonException ex)
                {
                    _logger.LogError($"JSON Parsing Error: {ex.Message}");
                    if (!string.IsNullOrWhiteSpace(jsonResponse))
                    {
                        ViewBag.Analysis = jsonResponse;
                        ViewBag.SalesData = salesData;
                        return View("Index");
                    }
                }

                _logger.LogWarning("Received empty response from API");
                ViewBag.Error = "Received empty response from API";
                ViewBag.SalesData = salesData;
                return View("Index");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError($"API Connection Error: {ex.Message}");
                ViewBag.Error = $"API Connection Error: {ex.Message}";
                ViewBag.SalesData = new List<Sale>();
                return View("Index");
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error generating analysis: {ex.Message}");
                ViewBag.Error = $"Error generating analysis: {ex.Message}";
                ViewBag.SalesData = new List<Sale>();
                return View("Index");
            }
        }
    }
}
