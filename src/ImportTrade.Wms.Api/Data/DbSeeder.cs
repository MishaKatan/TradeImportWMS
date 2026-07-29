using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ImportTrade.Wms.Api.Data;

/// <summary>
/// Начальные данные для ручной проверки через Swagger.
/// Пароль у всех демонстрационных учёток — Passw0rd!
/// </summary>
public static class DbSeeder
{
    public static async Task SeedAsync(WmsDbContext db, bool withDemoData, CancellationToken ct = default)
    {
        if (!await db.Users.AnyAsync(ct))
        {
            var hash = BCrypt.Net.BCrypt.HashPassword("Passw0rd!");
            db.Users.AddRange(
                new User { Login = "admin", FullName = "Администратор", Role = UserRole.Admin, PasswordHash = hash },
                new User { Login = "keeper", FullName = "Кладовщик Ли", Role = UserRole.Storekeeper, PasswordHash = hash },
                new User { Login = "inspector", FullName = "Досмотрщик Ван", Role = UserRole.Inspector, PasswordHash = hash },
                new User { Login = "manager", FullName = "Руководитель склада", Role = UserRole.WarehouseManager, PasswordHash = hash });
            await db.SaveChangesAsync(ct);
        }

        if (!withDemoData || await db.Orders.AnyAsync(ct)) return;

        var order = new Order
        {
            ErpOrderId = "ORD-1042",
            ClientName = "ООО Ромашка",
            Lines =
            [
                new OrderLine
                {
                    ErpLineId = "L1", ProductName = "Куртка зимняя, артикул A-100",
                    PhotoUrl = "https://erp.example.com/photos/a100.jpg",
                    PlannedBoxCount = 10, UnitsPerBox = 20,
                    TnVedCode = "6201301000", RequiresChestnyZnak = true, RequiresExtraPackaging = false
                },
                new OrderLine
                {
                    ErpLineId = "L2", ProductName = "Ваза керамическая, артикул B-200",
                    PhotoUrl = "https://erp.example.com/photos/b200.jpg",
                    PlannedBoxCount = 5, UnitsPerBox = 12,
                    TnVedCode = "6912008500", RequiresChestnyZnak = false, RequiresExtraPackaging = true
                }
            ]
        };

        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);

        db.Deliveries.Add(new Delivery
        {
            OrderId = order.Id,
            SequenceNumber = 1,
            ActNumber = "ORD-1042/1",
            PlannedBoxCount = 15,
            Status = DeliveryStatus.AwaitingArrival,
            VehicleNumber = "京A12345"
        });

        await db.SaveChangesAsync(ct);
    }
}
