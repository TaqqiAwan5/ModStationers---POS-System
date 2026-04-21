using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;
using ModStationers.Models;
using ModStationers.Data;
using Microsoft.Extensions.Logging;
using ModStationers.Filters;

namespace ModStationers.Controllers
{
    [TypeFilter(typeof(AuthenticationFilter))]
    public class InventoryController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<InventoryController> _logger;

        // Inject ApplicationDbContext and ILogger
        public InventoryController(ApplicationDbContext context, ILogger<InventoryController> logger)
        {
            _context = context; // Initialize _context
            _logger = logger;
        }

        // GET: Inventory
        public async Task<IActionResult> Index()
        {
            _logger.LogInformation("Fetching inventory items.");
            var inventoryItems = await _context.InventoryItems.ToListAsync();
            return View(inventoryItems);
        }

        // POST: Inventory/Create (Merged into Index)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index([Bind("Name,Quantity,Price")] InventoryItem inventoryItem)
        {
            if (ModelState.IsValid)
            {
                inventoryItem.CreatedAt = DateTime.UtcNow;
                inventoryItem.UpdatedAt = DateTime.UtcNow;
                _context.Add(inventoryItem);
                await _context.SaveChangesAsync();
                _logger.LogInformation("New inventory item added: {Name}", inventoryItem.Name);
                return RedirectToAction(nameof(Index));
            }
            _logger.LogWarning("Invalid model state for adding new inventory item.");
            var inventoryItems = await _context.InventoryItems.ToListAsync();
            return View(inventoryItems);
        }

        // GET: Inventory/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null || _context.InventoryItems == null)
            {
                _logger.LogWarning("Edit action called with null id or null context.");
                return NotFound();
            }

            var inventoryItem = await _context.InventoryItems.FindAsync(id);
            if (inventoryItem == null)
            {
                _logger.LogWarning("Inventory item not found for id: {Id}", id);
                return NotFound();
            }
            _logger.LogInformation("Edit view returned for inventory item id: {Id}", id);
            return View(inventoryItem);
        }

        // POST: Inventory/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Name,Quantity,Price")] InventoryItem inventoryItem)
        {
            if (id != inventoryItem.Id)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    inventoryItem.UpdatedAt = DateTime.UtcNow;
                    _context.Update(inventoryItem);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!InventoryItemExists(inventoryItem.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return Ok(); // Return OK status for AJAX
            }
            return BadRequest(ModelState); // Return bad request if model state is invalid
        }

        // GET: Inventory/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null || _context.InventoryItems == null)
            {
                _logger.LogWarning("Delete action called with null id or null context.");
                return NotFound();
            }

            var inventoryItem = await _context.InventoryItems.FirstOrDefaultAsync(m => m.Id == id);
            if (inventoryItem == null)
            {
                _logger.LogWarning("Inventory item not found for id: {Id}", id);
                return NotFound();
            }
            _logger.LogInformation("Delete view returned for inventory item id: {Id}", id);
            return View(inventoryItem);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            _logger.LogInformation("DeleteConfirmed action called for item ID: {Id}", id); // Debugging log

            if (_context.InventoryItems == null)
            {
                return Problem("Entity set 'ApplicationDbContext.InventoryItems' is null.");
            }

            var inventoryItem = await _context.InventoryItems.FindAsync(id);
            if (inventoryItem != null)
            {
                _context.InventoryItems.Remove(inventoryItem);
            }

            await _context.SaveChangesAsync();
            return Ok(); // Return OK status for AJAX
        }

        private bool InventoryItemExists(int id)
        {
            return _context.InventoryItems.Any(e => e.Id == id);
        }
    }
}