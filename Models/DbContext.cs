using Microsoft.EntityFrameworkCore;
using ModStationers.Models;

namespace ModStationers.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        // DbSet properties
        public DbSet<User> Users { get; set; } = null!;
        public DbSet<InventoryItem> InventoryItems { get; set; } = null!;
        public DbSet<Order> Orders { get; set; } = null!;
        public DbSet<OrderItem> OrderItems { get; set; } = null!;
        public DbSet<Sale> Sales { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configure precision and scale for the Price property
            modelBuilder.Entity<InventoryItem>()
                .Property(i => i.Price)
                .HasColumnType("decimal(18,2)") // Adjust precision and scale as needed
                .IsRequired();

            // Configure relationships

            // 1. Order and OrderItem (One-to-Many)
            modelBuilder.Entity<Order>()
                .HasMany(o => o.OrderItems) // An order can have many order items
                .WithOne(oi => oi.Order)   // Each order item belongs to one order
                .HasForeignKey(oi => oi.OrderId) // Foreign key in OrderItem
                .OnDelete(DeleteBehavior.Cascade); // Cascade delete: Delete order items when an order is deleted

            // 2. OrderItem and InventoryItem (Many-to-One)
            modelBuilder.Entity<OrderItem>()
                .HasOne(oi => oi.InventoryItem) // Each order item references one inventory item
                .WithMany()                     // An inventory item can be referenced by many order items
                .HasForeignKey(oi => oi.InventoryItemId) // Foreign key in OrderItem
                .OnDelete(DeleteBehavior.Restrict); // Prevent cascading delete to avoid accidental stock deletion
        }
    }
}