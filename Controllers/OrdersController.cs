using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ModStationers.Data;
using ModStationers.Filters;
using ModStationers.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace ModStationers.Controllers
{
    [TypeFilter(typeof(AuthenticationFilter))]
    public class OrdersController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<OrdersController> _logger;

        public OrdersController(ApplicationDbContext context, ILogger<OrdersController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // GET: Orders
        public async Task<IActionResult> Index()
        {
            try
            {
                // Return a list of orders with their order items and related inventory items
                var orders = await _context.Orders
                    .Include(o => o.OrderItems)
                        .ThenInclude(oi => oi.InventoryItem)
                    .OrderByDescending(o => o.OrderDate)
                    .ToListAsync();
                
                return View(orders);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching orders");
                TempData["ErrorMessage"] = "Failed to load orders. Please try again.";
                return View(new List<Order>());
            }
        }

        // POST: Orders/UpdateStatus
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(int id, string newStatus)
        {
            try
            {
                var order = await _context.Orders.FindAsync(id);
                
                if (order == null)
                {
                    TempData["ErrorMessage"] = "Order not found.";
                    return RedirectToAction(nameof(Index));
                }

                // Validate the new status
                if (newStatus != "Pending" && newStatus != "Completed")
                {
                    TempData["ErrorMessage"] = "Invalid status value.";
                    return RedirectToAction(nameof(Index));
                }

                // Update the status
                order.Status = newStatus;
                _context.Update(order);
                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Order #{id} status updated to {newStatus}.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error updating order status for order ID {id}");
                TempData["ErrorMessage"] = "Failed to update order status. Please try again.";
                return RedirectToAction(nameof(Index));
            }
        }

        // GET: Orders/Create
        public IActionResult Create()
        {
            try
            {
                // Fetch all inventory items with their stock
                var inventoryItems = _context.InventoryItems.ToList();
                ViewBag.InventoryItems = inventoryItems;

                // Initialize the OrderItems collection for model binding
                var order = new Order
                {
                    OrderItems = inventoryItems.Select(i => new OrderItem
                    {
                        InventoryItemId = i.Id,
                        Price = i.Price,
                        Quantity = 0 // Initialize with zero quantity
                    }).ToList()
                };

                return View(order);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error preparing Create Order view");
                TempData["ErrorMessage"] = "Failed to load order creation page. Please try again.";
                return RedirectToAction("Index", "Dashboard");
            }
        }

        // POST: Orders/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Order order)
        {
            try
            {
                // Debug logging
                _logger.LogInformation($"Received order with CustomerName: '{order.CustomerName}', Length: {(order.CustomerName?.Length ?? 0)}");
                
                // Reload inventory items for model binding
                var inventoryItems = await _context.InventoryItems.ToListAsync();
                ViewBag.InventoryItems = inventoryItems;

                // Check if model binding is working correctly
                if (order == null)
                {
                    _logger.LogWarning("Order object is null");
                    ModelState.AddModelError("", "Form data not received correctly.");
                    return View(new Order());
                }
                
                // Debug the customer name before validation
                string customerName = order.CustomerName?.Trim() ?? string.Empty;
                _logger.LogInformation($"Customer name after trimming: '{customerName}', Length: {customerName.Length}");

                // Validate customer name (using a direct check to avoid model state issues)
                bool hasCustomerName = !string.IsNullOrWhiteSpace(customerName);
                if (!hasCustomerName)
                {
                    ModelState.AddModelError("CustomerName", "Customer Name is required.");
                    _logger.LogWarning("Customer name validation failed");
                }
                else
                {
                    // Ensure we store the trimmed value
                    order.CustomerName = customerName;
                    _logger.LogInformation($"Customer name validated: '{order.CustomerName}'");
                }

                // Filter out items with zero quantity and validate remaining items
                var validOrderItems = new List<OrderItem>();
                bool hasValidItems = false;

                if (order.OrderItems != null)
                {
                    foreach (var item in order.OrderItems)
                    {
                        // Skip items with invalid or zero quantity
                        if (item.Quantity <= 0)
                            continue;

                        hasValidItems = true;
                        validOrderItems.Add(new OrderItem 
                        { 
                            InventoryItemId = item.InventoryItemId,
                            Quantity = item.Quantity,
                            Price = item.Price
                        });
                    }
                }

                // Check if there are any valid items
                if (!hasValidItems)
                {
                    ModelState.AddModelError("", "Please select at least one item with a quantity greater than 0.");
                }

                if (!ModelState.IsValid)
                {
                    return View(order);
                }

                // Replace with validated items
                order.OrderItems = validOrderItems;

                // Process the order
                decimal totalAmount = 0;

                // Use a transaction to ensure atomicity
                using var transaction = await _context.Database.BeginTransactionAsync();

                try
                {
                    // Process each valid order item
                    foreach (var orderItem in validOrderItems)
                    {
                        var inventoryItem = await _context.InventoryItems.FindAsync(orderItem.InventoryItemId);

                        if (inventoryItem == null)
                        {
                            ModelState.AddModelError("", $"Item with ID {orderItem.InventoryItemId} not found.");
                            continue;
                        }

                        if (orderItem.Quantity > inventoryItem.Quantity)
                        {
                            ModelState.AddModelError("", $"Requested quantity ({orderItem.Quantity}) exceeds available stock ({inventoryItem.Quantity}) for {inventoryItem.Name}");
                            continue;
                        }

                        // Use the price from the inventory item to ensure accuracy
                        orderItem.Price = inventoryItem.Price;
                        totalAmount += orderItem.Quantity * orderItem.Price;

                        // Reduce stock in the inventory
                        inventoryItem.Quantity -= orderItem.Quantity;
                        _context.Update(inventoryItem);
                    }

                    if (ModelState.ErrorCount > 0)
                    {
                        await transaction.RollbackAsync();
                        return View(order);
                    }

                    // Set order properties
                    order.TotalAmount = totalAmount;
                    order.OrderDate = DateTime.UtcNow;
                    order.Status = "Pending";

                    // Save the order
                    _context.Orders.Add(order);
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    _logger.LogInformation($"Order created successfully with {validOrderItems.Count} items, total amount: {totalAmount:C}");
                    TempData["SuccessMessage"] = $"Order placed successfully! Total amount: Rs{totalAmount:N2}";
                    return RedirectToAction(nameof(Create));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error while processing order");
                    await transaction.RollbackAsync();
                    ModelState.AddModelError("", "An error occurred while processing your order. Please try again.");
                    return View(order);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception in Create Order POST");
                TempData["ErrorMessage"] = "An unexpected error occurred. Please try again.";
                return RedirectToAction(nameof(Create));
            }
        }
    }
}