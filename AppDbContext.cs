using Microsoft.EntityFrameworkCore;
using Network_Port_Scanner.Models;
namespace Network_Port_Scanner.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<Company> Companies { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<ScanJob> ScanJobs { get; set; }
        public DbSet<ScanResult> ScanResults { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Email must be unique, since it is the login name
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();
            // Show "Open", "Done" etc. as text in pgAdmin instead of 0, 1, 2
            modelBuilder.Entity<ScanJob>().Property(j => j.Status).HasConversion<string>();
            modelBuilder.Entity<ScanResult>().Property(r => r.State).HasConversion<string>();

            // A user who has scan history cannot be deleted by accident
            modelBuilder.Entity<ScanJob>()
                .HasOne(j => j.User)
                .WithMany()
                .HasForeignKey(j => j.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ScanJob>().HasIndex(j => j.StartedAt);
        }
    }
}
