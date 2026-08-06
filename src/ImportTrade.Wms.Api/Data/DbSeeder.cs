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
                new User { Login = "packer", FullName = "Упаковщик Чэнь", Role = UserRole.Packer, PasswordHash = hash },
                new User { Login = "manager", FullName = "Руководитель склада", Role = UserRole.WarehouseManager, PasswordHash = hash });
            await db.SaveChangesAsync(ct);
        }

        if (!withDemoData || await db.Orders.AnyAsync(ct)) return;

        // Данные повторяют формат реальной выгрузки клиента, см. docs/erp-order-contract.md:
        // наименования на китайском, габариты и вес коробки заявлены заранее.
        var order = new Order
        {
            ErpOrderId = "ALINA-2026-06-19-YIWU",
            ClientName = "ALINA",
            ShipmentDate = new DateOnly(2026, 6, 19),
            OriginCity = "义乌",
            Lines =
            [
                new OrderLine
                {
                    ErpLineId = "L001", FactoryArticle = "JY-4013", ShippingMark = "ALINA-6-80",
                    ProductName = "遥控警车悍达尼克4*4（充电）",
                    ProductNameRu = "Радиоуправляемая полицейская машина 4×4, аккумуляторная",
                    PhotoUrl = "https://erp.example.com/photos/jy-4013.jpg",
                    CartonCount = 5, UnitsPerCarton = 36,
                    CartonLengthCm = 83, CartonWidthCm = 34, CartonHeightCm = 85,
                    CartonGrossWeightKg = 20,
                    Material = "塑料",
                    TnVedCode = "9503007500", RequiresChestnyZnak = false, RequiresExtraPackaging = false
                },
                new OrderLine
                {
                    ErpLineId = "L002", FactoryArticle = "AL-2201", ShippingMark = "ALINA-6-81",
                    ProductName = "女式冬季羽绒服",
                    ProductNameRu = "Куртка зимняя женская",
                    PhotoUrl = "https://erp.example.com/photos/al-2201.jpg",
                    CartonCount = 10, UnitsPerCarton = 20,
                    CartonLengthCm = 60, CartonWidthCm = 40, CartonHeightCm = 50,
                    CartonGrossWeightKg = 18,
                    Material = "涤纶",
                    TnVedCode = "6201301000", RequiresChestnyZnak = true, RequiresExtraPackaging = false
                },
                new OrderLine
                {
                    ErpLineId = "L003", FactoryArticle = "AL-3310",
                    ProductName = "陶瓷花瓶",
                    ProductNameRu = "Ваза керамическая",
                    PhotoUrl = "https://erp.example.com/photos/al-3310.jpg",
                    CartonCount = 5, UnitsPerCarton = 12,
                    CartonLengthCm = 40, CartonWidthCm = 40, CartonHeightCm = 55,
                    CartonGrossWeightKg = 15,
                    Material = "陶瓷", SpecialNote = "M",
                    TnVedCode = "6912008500", RequiresChestnyZnak = false, RequiresExtraPackaging = true
                }
            ]
        };

        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);

        // Заявка на 20 мест приезжает несколькими машинами. Под первую заведён акт на 15 мест.
        db.Deliveries.Add(new Delivery
        {
            OrderId = order.Id,
            SequenceNumber = 1,
            ActNumber = $"{order.ErpOrderId}/1",
            PlannedBoxCount = 15,
            Status = DeliveryStatus.AwaitingArrival,
            VehicleNumber = "京A12345"
        });

        await db.SaveChangesAsync(ct);
    }
}
