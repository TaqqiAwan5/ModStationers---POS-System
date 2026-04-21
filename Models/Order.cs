using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ModStationers.Models
{
    public class Order
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Customer Name is required.")]
        public string CustomerName { get; set; } = string.Empty;

        public DateTime OrderDate { get; set; } = DateTime.UtcNow;

        public decimal TotalAmount { get; set; }

        public string Status { get; set; } = "Pending";

        public List<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
    }

    public class OrderItem
    {
        public int Id { get; set; }

        public int? OrderId { get; set; }
        
        public Order? Order { get; set; }

        public int InventoryItemId { get; set; }
        
        public InventoryItem? InventoryItem { get; set; }

        public int Quantity { get; set; }

        public decimal Price { get; set; }
    }
}