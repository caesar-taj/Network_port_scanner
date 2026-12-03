using Microsoft.AspNetCore.Identity;
using Network_Port_Scanner.Models;
namespace Network_Port_Scanner.Data
{
    public static class DbSeeder
    {
        public static void Seed(AppDbContext db)
        {
            // Run only if the tables are empty
            if (db.UserRoles.Any()) return;

            // 1. Roles
            var admin = new UserRole { RoleName = "Admin" };
            var manager = new UserRole { RoleName = "Manager" };
            var staff = new UserRole { RoleName = "Staff" };
            db.UserRoles.AddRange(admin, manager, staff);

            // 2. A company
            var company = new Company
            {
                Name = "Demo Company",
                Address = "Chattogram",
                Email = "info@demo.com",
                Phone = "01700000000"
            };
            db.Companies.Add(company);
            db.SaveChanges();

            // 3. Admin user (password is hashed, never stored as plain text)
            var user = new User
            {
                FullName = "System Admin",
                Email = "admin@demo.com",
                CompanyId = company.Id,
                UserRoleId = admin.Id
            };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, "Admin@123");

            db.Users.Add(user);
            db.SaveChanges();
        }
    }
}
