using ImportTrade.Wms.Api.Domain.Entities;
using ImportTrade.Wms.Api.Dtos;

namespace ImportTrade.Wms.Api.Services;

public static class Mapping
{
    public static OrderLineDto ToDto(OrderLine l) => new(
        l.Id, l.FactoryArticle, l.ShippingMark,
        l.ProductName, l.ProductNameRu, l.PhotoUrl,
        l.CartonCount, l.UnitsPerCarton, l.PlannedTotalUnits,
        l.CartonLengthCm, l.CartonWidthCm, l.CartonHeightCm,
        l.CartonVolumeM3, l.PlannedTotalVolumeM3,
        l.CartonGrossWeightKg, l.PlannedGrossWeightKg,
        l.Material, l.SpecialNote,
        l.TnVedCode, l.RequiresChestnyZnak, l.RequiresExtraPackaging);

    public static BoxListItemDto ToListItem(Box b) => new(
        b.Id, b.MarkingCode, b.Status.ToString(), b.Kind.ToString(),
        b.LengthCm, b.WidthCm, b.HeightCm, b.VolumeM3, b.StorageLocation, b.ParentBoxId,
        b.OrderLineId, b.OrderLine?.FactoryArticle);

    public static InspectionItemDto ToDto(InspectionItem i) => new(
        i.Id, i.OrderLineId, i.OrderLine?.ProductName ?? "", i.OrderLine?.PhotoUrl,
        i.PlannedQuantity, i.ActualQuantity, i.IsApproved,
        i.ChestnyZnakRequired, i.ChestnyZnakApplied, i.Comment,
        i.HasDiscrepancy, i.Photos.Select(p => p.Id).ToList());

    public static InspectionDto ToDto(Inspection ins) => new(
        ins.Id, ins.BoxId, ins.Box?.MarkingCode, ins.Status.ToString(),
        ins.ExtraPackagingRequired, ins.ExtraPackagingAcknowledged,
        ins.StartedAt, ins.CompletedAt,
        ins.Items.Select(ToDto).ToList());

    public static DiscrepancyDto ToDto(DiscrepancyReport d) => new(
        d.Id, d.DeliveryId, d.BoxId, d.Type.ToString(), d.Status.ToString(),
        d.PlannedValue, d.ActualValue, d.Description,
        d.ReportedByUserId, d.ReportedAt, d.Photos.Select(p => p.Id).ToList());

    public static ShipmentDto ToDto(Shipment s) => new(
        s.Id, s.ShipmentNumber, s.Status.ToString(), s.VehicleNumber,
        s.DriverName, s.SealNumber, s.SealedAt, s.DepartedAt,
        s.Boxes.Select(sb => ToListItem(sb.Box)).ToList(),
        s.Photos.Select(p => p.Id).ToList());
}
