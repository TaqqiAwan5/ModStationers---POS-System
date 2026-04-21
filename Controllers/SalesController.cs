using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ModStationers.Models;
using ModStationers.Data;
using ModStationers.Filters;

namespace ModStationers.Controllers
{
    [TypeFilter(typeof(AuthenticationFilter))]
    public class SalesController : Controller
    {
        private readonly ApplicationDbContext _context;

        public SalesController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: Sales/Index
        public async Task<IActionResult> Index(int? itemId, DateTime? startDate, DateTime? endDate, string? orderStatus = "")
        {
            Console.WriteLine($"Sales Index called with itemId={itemId}, startDate={startDate}, endDate={endDate}, orderStatus={orderStatus}");
            
            // Reset the context to ensure we get fresh data
            _context.ChangeTracker.Clear();
            
            try
            {
                // Get all sales records first for diagnostic purposes
                var allSales = await _context.Sales.AsNoTracking().ToListAsync();
                Console.WriteLine($"Total sales records in database: {allSales.Count}");
                
                // Build the sales query with all necessary includes
                var salesQuery = _context.Sales
                    .Include(s => s.InventoryItem)
                    .AsNoTracking();
                
                // Apply filters
                if (itemId.HasValue && itemId.Value > 0)
                {
                    salesQuery = salesQuery.Where(s => s.InventoryItemId == itemId.Value);
                }
                
                if (startDate.HasValue)
                {
                    salesQuery = salesQuery.Where(s => s.SaleDate >= startDate.Value);
                }
                
                if (endDate.HasValue)
                {
                    var nextDay = endDate.Value.AddDays(1);
                    salesQuery = salesQuery.Where(s => s.SaleDate < nextDay);
                }

                // Execute the query and load the sales data
                var sales = await salesQuery.ToListAsync();
                Console.WriteLine($"Found {sales.Count} sales records after filtering");
                
                // Get the orders data
                var ordersQuery = _context.Orders
                    .Include(o => o.OrderItems)
                    .ThenInclude(oi => oi.InventoryItem)
                    .AsNoTracking();
                
                // Apply filters to orders
                if (!string.IsNullOrEmpty(orderStatus))
                {
                    ordersQuery = ordersQuery.Where(o => o.Status == orderStatus);
                }
                
                if (startDate.HasValue)
                {
                    ordersQuery = ordersQuery.Where(o => o.OrderDate >= startDate.Value);
                }
                
                if (endDate.HasValue)
                {
                    var nextDay = endDate.Value.AddDays(1);
                    ordersQuery = ordersQuery.Where(o => o.OrderDate < nextDay);
                }
                
                if (itemId.HasValue && itemId.Value > 0)
                {
                    ordersQuery = ordersQuery.Where(o => o.OrderItems.Any(oi => oi.InventoryItemId == itemId.Value));
                }
                
                var orders = await ordersQuery.ToListAsync();
                
                // Calculate analytics data
                decimal totalSalesAmount = sales.Sum(s => s.Price * s.Quantity);
                
                var analytics = new SalesAnalytics
                {
                    TotalSalesAmount = totalSalesAmount,
                    TotalOrdersAmount = orders.Sum(o => o.TotalAmount),
                    TotalOrdersCount = orders.Count,
                    PendingOrdersCount = orders.Count(o => o.Status == "Pending"),
                    CompletedOrdersCount = orders.Count(o => o.Status == "Completed")
                };
                
                // Process top selling items if we have sales data
                if (sales.Any())
                {
                    analytics.TopSellingItems = sales
                        .GroupBy(s => s.InventoryItemId)
                        .Select(g => new TopSellingItem 
                        { 
                            ItemName = g.First().InventoryItem?.Name ?? $"Item #{g.Key}",
                            TotalQuantity = g.Sum(s => s.Quantity),
                            TotalAmount = g.Sum(s => s.Price * s.Quantity)
                        })
                        .OrderByDescending(i => i.TotalQuantity)
                        .Take(5)
                        .ToList();
                }
                
                // Send data to view
                ViewBag.InventoryItems = await _context.InventoryItems.ToListAsync();
                ViewBag.TotalSales = totalSalesAmount;
                ViewBag.Analytics = analytics;
                ViewBag.Orders = orders;
                ViewBag.SelectedStatus = orderStatus;
                ViewBag.SelectedItemId = itemId;
                ViewBag.StartDate = startDate?.ToString("yyyy-MM-dd");
                ViewBag.EndDate = endDate?.ToString("yyyy-MM-dd");
                
                return View(sales);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in Sales/Index: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = "An error occurred while loading the sales data.";
                return View(new List<Sale>());
            }
        }

        // GET: Sales/UpdateOrderStatus
        public async Task<IActionResult> UpdateOrderStatus(int id, string newStatus)
        {
            Console.WriteLine($"UpdateOrderStatus called with id={id}, newStatus={newStatus}");
            
            try
            {
                if (newStatus != "Pending" && newStatus != "Completed")
                {
                    TempData["ErrorMessage"] = "Invalid status value.";
                    return RedirectToAction(nameof(Index));
                }
                
                // First, get the order without including relations to do the status update
                var order = await _context.Orders.FindAsync(id);
                if (order == null)
                {
                    TempData["ErrorMessage"] = "Order not found.";
                    return RedirectToAction(nameof(Index));
                }
                
                bool isCompletingOrder = order.Status == "Pending" && newStatus == "Completed";
                Console.WriteLine($"Order #{id}: Current status={order.Status}, New status={newStatus}, isCompleting={isCompletingOrder}");

                // Update the order status directly
                order.Status = newStatus;
                await _context.SaveChangesAsync();
                Console.WriteLine($"Order status updated to {newStatus}");
                
                // If we're completing the order, create sales records
                if (isCompletingOrder)
                {
                    // Load order items after status update
                    var orderItems = await _context.OrderItems
                        .Include(oi => oi.InventoryItem)
                        .Where(oi => oi.OrderId == id)
                        .ToListAsync();
                    
                    Console.WriteLine($"Found {orderItems.Count} items for order #{id}");
                    
                    int salesCreated = 0;
                    // Create sales records for each item
                    foreach (var item in orderItems)
                    {
                        if (item.Quantity <= 0)
                        {
                            Console.WriteLine($"Skipping item with zero/negative quantity: {item.InventoryItemId}, Qty={item.Quantity}");
                            continue;
                        }
                        
                        // Create a new sales record with explicit values
                        var sale = new Sale
                        {
                            InventoryItemId = item.InventoryItemId,
                            Quantity = item.Quantity,
                            Price = item.Price,
                            // Match the format in the Sales model (which uses UtcNow)
                            SaleDate = DateTime.UtcNow
                        };
                        
                        // Add to context
                        _context.Sales.Add(sale);
                        salesCreated++;
                        
                        Console.WriteLine($"Created sale record: Item {sale.InventoryItemId}, Qty {sale.Quantity}, Price {sale.Price}");
                    }
                    
                    // Save all sales records in one batch
                    var saveResult = await _context.SaveChangesAsync();
                    Console.WriteLine($"Saved {saveResult} changes to database. {salesCreated} sales records created.");
                    
                    // Verify sales were created
                    var createdSales = await _context.Sales
                        .Where(s => s.SaleDate >= DateTime.UtcNow.AddMinutes(-5))
                        .ToListAsync();
                    
                    Console.WriteLine($"Verification: Found {createdSales.Count} sales records created in the last 5 minutes");
                    
                    TempData["SuccessMessage"] = $"Order #{id} marked as completed and {salesCreated} sales records created.";
                }
                else
                {
                    TempData["SuccessMessage"] = $"Order #{id} status updated to {newStatus}.";
                }
                
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in UpdateOrderStatus: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                
                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                
                TempData["ErrorMessage"] = $"Error updating order status: {ex.Message}";
                return RedirectToAction(nameof(Index));
            }
        }

        // POST: Sales/PostUpdateOrderStatus - renamed to avoid method signature conflict
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PostUpdateOrderStatus(int id, string newStatus)
        {
            // Add detailed logging to diagnose the issue
            Console.WriteLine($"POST UpdateOrderStatus called with id={id}, newStatus={newStatus}");
            
            try
            {
                // Get the order by ID with its items included
                var order = await _context.Orders
                    .Include(o => o.OrderItems)
                    .ThenInclude(oi => oi.InventoryItem)
                    .FirstOrDefaultAsync(o => o.Id == id);
                
                if (order == null)
                {
                    TempData["ErrorMessage"] = "Order not found.";
                    return RedirectToAction(nameof(Index));
                }

                // Validate the new status value
                if (newStatus != "Pending" && newStatus != "Completed")
                {
                    TempData["ErrorMessage"] = "Invalid status value.";
                    return RedirectToAction(nameof(Index));
                }

                // Log the current status and order items
                Console.WriteLine($"Current order status: {order.Status}, New status: {newStatus}");
                Console.WriteLine($"Order items count: {order.OrderItems?.Count ?? 0}");
                
                // Check if we're completing the order
                bool isCompletingOrder = order.Status == "Pending" && newStatus == "Completed";
                
                // Update order status
                order.Status = newStatus;
                await _context.SaveChangesAsync();
                
                Console.WriteLine($"SQL update executed. Order status updated to {newStatus}");
                
                // If we're completing the order, create sales records
                if (isCompletingOrder && order.OrderItems != null && order.OrderItems.Any())
                {
                    try
                    {
                        int salesCreated = 0;
                        // Create sales records for each item
                        foreach (var item in order.OrderItems)
                        {
                            if (item.Quantity <= 0)
                            {
                                Console.WriteLine($"Skipping item with zero/negative quantity: {item.InventoryItemId}, Qty={item.Quantity}");
                                continue;
                            }
                            
                            // Create a new sales record with explicit values
                            var sale = new Sale
                            {
                                InventoryItemId = item.InventoryItemId,
                                Quantity = item.Quantity,
                                Price = item.Price,
                                SaleDate = DateTime.UtcNow
                            };
                            
                            // Add to context
                            _context.Sales.Add(sale);
                            salesCreated++;
                            
                            Console.WriteLine($"Created sale record: Item {sale.InventoryItemId}, Qty {sale.Quantity}, Price {sale.Price}");
                        }
                        
                        // Save all sales records in one batch
                        if (salesCreated > 0)
                        {
                            var saveResult = await _context.SaveChangesAsync();
                            Console.WriteLine($"Saved {saveResult} changes to database. {salesCreated} sales records created.");
                            
                            TempData["SuccessMessage"] = $"Order #{id} marked as completed and {salesCreated} sales records created.";
                        }
                        else
                        {
                            TempData["WarningMessage"] = $"Order #{id} marked as completed but no valid items found to create sales records.";
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error creating sales records: {ex.Message}");
                        TempData["WarningMessage"] = $"Order status updated but failed to create sales records: {ex.Message}";
                    }
                }
                else
                {
                    TempData["SuccessMessage"] = $"Order #{id} status updated to {newStatus} successfully.";
                }
                
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                // Log the full exception details
                Console.WriteLine($"Error in UpdateOrderStatus: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                
                if (ex.InnerException != null)
                {
                    Console.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                
                TempData["ErrorMessage"] = $"An error occurred while updating the order status: {ex.Message}";
                return RedirectToAction(nameof(Index));
            }
        }
    }

    // View model for analytics
    public class SalesAnalytics
    {
        public decimal TotalSalesAmount { get; set; }
        public decimal TotalOrdersAmount { get; set; }
        public int TotalOrdersCount { get; set; }
        public int PendingOrdersCount { get; set; }
        public int CompletedOrdersCount { get; set; }
        public List<TopSellingItem> TopSellingItems { get; set; } = new List<TopSellingItem>();
    }

    public class TopSellingItem
    {
        public string ItemName { get; set; } = string.Empty;
        public int TotalQuantity { get; set; }
        public decimal TotalAmount { get; set; }
    }
}