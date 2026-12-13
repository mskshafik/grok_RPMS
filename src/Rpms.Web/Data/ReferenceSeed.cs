using Microsoft.AspNetCore.Identity;

namespace Rpms.Web.Data;

/// <summary>
/// Login accounts, deadlines, and unit prices. Existing users are left unchanged.
/// The operational network is loaded separately by DroobImporter.
/// </summary>
public static class ReferenceSeed
{
    public static void Ensure(AppDbContext db)
    {
        var hasher = new PasswordHasher<AppUser>();
        var now = Clock.Now;

        void User(string name, string full, string password, AppRole role)
        {
            if (db.Users.Any(u => u.UserName == name)) return;
            var user = new AppUser { UserName = name, FullName = full, Role = role, IsActive = true, CreatedAt = now };
            user.PasswordHash = hasher.HashPassword(user, password);
            db.Users.Add(user);
        }

        User("admin", "مدير النظام", "Admin@123", AppRole.Admin);
        User("manager", "م. خالد العتيبي", "Manager@123", AppRole.Manager);
        User("engineer", "م. سارة الدوسري", "Engineer@123", AppRole.Engineer);
        User("inspector", "فهد القحطاني", "Inspector@123", AppRole.Inspector);
        User("viewer", "نورة الشهري", "Viewer@123", AppRole.Viewer);
        db.SaveChanges();

        void Setting(string key, string value)
        {
            if (db.Settings.Any(s => s.Key == key)) return;
            db.Settings.Add(new SettingEntry { Key = key, Value = value });
        }

        Setting("sla.critical", "1");
        Setting("sla.high", "3");
        Setting("sla.medium", "7");
        Setting("sla.low", "14");
        Setting("survey.staleMonths", "24");
        Setting("forecast.rate.A", "2.5");
        Setting("forecast.rate.B", "3.2");
        Setting("forecast.rate.C", "4.2");
        Setting("forecast.rate.D", "5.2");
        Setting("api.key", "rpms-demo-key-2026");
        Setting("org.name", "إدارة الطرق والمحاور");
        Setting("org.subtitle", "نظام إدارة وصيانة الطرق والمحاور");
        db.SaveChanges();

        if (db.UnitPrices.Any()) return;
        db.UnitPrices.AddRange(
            new UnitPrice { Treatment = TreatKind.CrackSeal, Name = "إغلاق تشققات", PricePerM2 = 12, IsActive = true },
            new UnitPrice { Treatment = TreatKind.ThinOverlay, Name = "طبقة سطحية رقيقة", PricePerM2 = 28, IsActive = true },
            new UnitPrice { Treatment = TreatKind.MillOverlay, Name = "كشط وإعادة سفلتة", PricePerM2 = 65, IsActive = true },
            new UnitPrice { Treatment = TreatKind.Reconstruction, Name = "إعادة إنشاء", PricePerM2 = 190, IsActive = true },
            new UnitPrice { Treatment = TreatKind.Patching, Name = "ترقيع حفر", PricePerM2 = 40, IsActive = true },
            new UnitPrice { Treatment = TreatKind.Preventive, Name = "صيانة وقائية", PricePerM2 = 15, IsActive = true },
            new UnitPrice { Treatment = TreatKind.Monitor, Name = "مراقبة", PricePerM2 = 0, IsActive = true });
        db.SaveChanges();
    }
}
