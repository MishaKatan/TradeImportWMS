using ImportTrade.Wms.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ImportTrade.Wms.Api.Data;

public class WmsDbContext(DbContextOptions<WmsDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<Box> Boxes => Set<Box>();
    public DbSet<BoxMarking> BoxMarkings => Set<BoxMarking>();
    public DbSet<BoxEvent> BoxEvents => Set<BoxEvent>();
    public DbSet<Inspection> Inspections => Set<Inspection>();
    public DbSet<InspectionItem> InspectionItems => Set<InspectionItem>();
    public DbSet<DiscrepancyReport> DiscrepancyReports => Set<DiscrepancyReport>();
    public DbSet<Photo> Photos => Set<Photo>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ShipmentBox> ShipmentBoxes => Set<ShipmentBox>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasIndex(x => x.Login).IsUnique();
            e.Property(x => x.Login).HasMaxLength(64);
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.PasswordHash).HasMaxLength(200);
        });

        b.Entity<Order>(e =>
        {
            e.ToTable("orders");
            e.HasIndex(x => x.ErpOrderId).IsUnique();
            e.Property(x => x.ErpOrderId).HasMaxLength(100);
            e.Property(x => x.ClientName).HasMaxLength(300);
            e.Property(x => x.OriginCity).HasMaxLength(200);
            e.Ignore(x => x.PlannedBoxCount);
            e.Ignore(x => x.PlannedGrossWeightKg);
            e.HasMany(x => x.Lines).WithOne(x => x.Order).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Deliveries).WithOne(x => x.Order).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OrderLine>(e =>
        {
            e.ToTable("order_lines");
            e.Property(x => x.ErpLineId).HasMaxLength(100);
            e.Property(x => x.FactoryArticle).HasMaxLength(100).IsRequired();
            e.Property(x => x.ShippingMark).HasMaxLength(200);
            e.Property(x => x.ProductName).HasMaxLength(500);
            e.Property(x => x.ProductNameRu).HasMaxLength(500);
            e.Property(x => x.PhotoUrl).HasMaxLength(1000);
            e.Property(x => x.Material).HasMaxLength(200);
            e.Property(x => x.SpecialNote).HasMaxLength(1000);
            e.Property(x => x.TnVedCode).HasMaxLength(20);

            // Габариты и вес — как заявил клиент, до фактического обмера.
            e.Property(x => x.CartonLengthCm).HasPrecision(10, 2);
            e.Property(x => x.CartonWidthCm).HasPrecision(10, 2);
            e.Property(x => x.CartonHeightCm).HasPrecision(10, 2);
            e.Property(x => x.CartonGrossWeightKg).HasPrecision(12, 3);

            // Производные величины из выгрузки (外箱体积, 总体积, 总毛重) не храним: см. OrderLine.
            e.Ignore(x => x.PlannedTotalUnits);
            e.Ignore(x => x.CartonVolumeM3);
            e.Ignore(x => x.PlannedTotalVolumeM3);
            e.Ignore(x => x.PlannedGrossWeightKg);

            e.HasIndex(x => new { x.OrderId, x.ErpLineId });
            e.HasIndex(x => new { x.OrderId, x.FactoryArticle });
        });

        b.Entity<Delivery>(e =>
        {
            e.ToTable("deliveries");
            e.Property(x => x.ActNumber).HasMaxLength(64);
            e.HasIndex(x => x.ActNumber).IsUnique();
            e.HasIndex(x => new { x.OrderId, x.SequenceNumber }).IsUnique();
            e.HasIndex(x => x.Status);
            e.Property(x => x.VehicleNumber).HasMaxLength(50);
            e.Property(x => x.DriverName).HasMaxLength(200);
            e.Property(x => x.TotalWeightKg).HasPrecision(12, 3);
            e.Ignore(x => x.AverageBoxWeightKg);
            // Оптимистичная блокировка поверх системной колонки PostgreSQL.
            UseXminAsConcurrencyToken(e);
        });

        b.Entity<Box>(e =>
        {
            e.ToTable("boxes");
            e.Property(x => x.MarkingCode).HasMaxLength(200);
            e.HasIndex(x => x.MarkingCode).IsUnique().HasFilter("marking_code IS NOT NULL");
            e.HasIndex(x => x.DeliveryId);
            e.HasIndex(x => x.Status);
            e.Property(x => x.StorageLocation).HasMaxLength(100);
            e.Property(x => x.LengthCm).HasPrecision(10, 2);
            e.Property(x => x.WidthCm).HasPrecision(10, 2);
            e.Property(x => x.HeightCm).HasPrecision(10, 2);
            e.Property(x => x.ActualWeightKg).HasPrecision(12, 3);
            e.Ignore(x => x.VolumeM3);
            e.Ignore(x => x.IsMeasured);

            e.HasOne(x => x.Delivery).WithMany(x => x.Boxes).HasForeignKey(x => x.DeliveryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OrderLine).WithMany().HasForeignKey(x => x.OrderLineId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ParentBox).WithMany(x => x.ChildBoxes).HasForeignKey(x => x.ParentBoxId).OnDelete(DeleteBehavior.Restrict);

            UseXminAsConcurrencyToken(e);
        });

        b.Entity<BoxMarking>(e =>
        {
            e.ToTable("box_markings");
            e.Property(x => x.MarkingCode).HasMaxLength(200);
            e.Property(x => x.RevokeReason).HasMaxLength(1000);
            e.HasIndex(x => x.MarkingCode);
            e.HasOne(x => x.Box).WithMany(x => x.Markings).HasForeignKey(x => x.BoxId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(x => x.IsActive);
        });

        b.Entity<BoxEvent>(e =>
        {
            e.ToTable("box_events");
            e.Property(x => x.PayloadJson).HasColumnType("jsonb");
            e.HasIndex(x => new { x.BoxId, x.OccurredAt });
            e.HasOne(x => x.Box).WithMany(x => x.Events).HasForeignKey(x => x.BoxId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Inspection>(e =>
        {
            e.ToTable("inspections");
            e.HasIndex(x => x.BoxId);
            e.HasOne(x => x.Box).WithMany(x => x.Inspections).HasForeignKey(x => x.BoxId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Items).WithOne(x => x.Inspection).HasForeignKey(x => x.InspectionId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<InspectionItem>(e =>
        {
            e.ToTable("inspection_items");
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.Ignore(x => x.HasDiscrepancy);
            e.HasOne(x => x.OrderLine).WithMany().HasForeignKey(x => x.OrderLineId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DiscrepancyReport>(e =>
        {
            e.ToTable("discrepancy_reports");
            e.Property(x => x.Description).HasMaxLength(4000).IsRequired();
            e.Property(x => x.ResolutionComment).HasMaxLength(4000);
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Delivery).WithMany(x => x.Discrepancies).HasForeignKey(x => x.DeliveryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Box).WithMany().HasForeignKey(x => x.BoxId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.InspectionItem).WithMany().HasForeignKey(x => x.InspectionItemId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Photo>(e =>
        {
            e.ToTable("photos");
            e.Property(x => x.RelativePath).HasMaxLength(500);
            e.Property(x => x.OriginalFileName).HasMaxLength(300);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.HasOne(x => x.Box).WithMany(x => x.Photos).HasForeignKey(x => x.BoxId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.InspectionItem).WithMany(x => x.Photos).HasForeignKey(x => x.InspectionItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.DiscrepancyReport).WithMany(x => x.Photos).HasForeignKey(x => x.DiscrepancyReportId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Shipment).WithMany(x => x.Photos).HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Shipment>(e =>
        {
            e.ToTable("shipments");
            e.Property(x => x.ShipmentNumber).HasMaxLength(64);
            e.HasIndex(x => x.ShipmentNumber).IsUnique();
            e.Property(x => x.VehicleNumber).HasMaxLength(50);
            e.Property(x => x.DriverName).HasMaxLength(200);
            e.Property(x => x.SealNumber).HasMaxLength(100);
            UseXminAsConcurrencyToken(e);
        });

        b.Entity<ShipmentBox>(e =>
        {
            e.ToTable("shipment_boxes");
            e.HasKey(x => new { x.ShipmentId, x.BoxId });
            e.HasOne(x => x.Shipment).WithMany(x => x.Boxes).HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Box).WithMany().HasForeignKey(x => x.BoxId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OutboxMessage>(e =>
        {
            e.ToTable("outbox_messages");
            e.Property(x => x.PayloadJson).HasColumnType("jsonb");
            e.Property(x => x.LastError).HasMaxLength(4000);
            e.HasIndex(x => new { x.ProcessedAt, x.NextAttemptAt });
        });

        b.Entity<InboxMessage>(e =>
        {
            e.ToTable("inbox_messages");
            e.Property(x => x.PayloadJson).HasColumnType("jsonb");
            e.Property(x => x.Source).HasMaxLength(50);
            e.Property(x => x.ExternalId).HasMaxLength(200);
            e.Property(x => x.Type).HasMaxLength(100);
            // Не уникальный: журналируется каждая доставка вебхука, включая повторные.
            e.HasIndex(x => new { x.Source, x.ExternalId });
        });

        // Единый стиль имён колонок: snake_case, как принято в PostgreSQL.
        foreach (var entity in b.Model.GetEntityTypes())
            foreach (var prop in entity.GetProperties())
                prop.SetColumnName(ToSnakeCase(prop.GetColumnName()));
    }

    // Npgsql-провайдер убрал UseXminAsConcurrencyToken() начиная с 9.0.
    // Настраиваем системную колонку xmin вручную — поведение то же самое.
    private static void UseXminAsConcurrencyToken<T>(EntityTypeBuilder<T> e) where T : class =>
        e.Property<uint>("xmin")
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

    private static string ToSnakeCase(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
                    sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
