using System;

namespace ModStationers.Models
{
    public class Sale
    {
        public int Id { get; set; }

        public int InventoryItemId { get; set; }
        public InventoryItem InventoryItem { get; set; } = null!;

        public int Quantity { get; set; }

        public decimal Price { get; set; }

        public DateTime SaleDate { get; set; } = DateTime.UtcNow;
    }
}