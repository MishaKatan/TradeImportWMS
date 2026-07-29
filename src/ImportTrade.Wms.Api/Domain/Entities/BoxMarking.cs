namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// История кодов маркировки коробки. Перевыпуск QR не создаёт новую коробку:
/// физически это тот же короб, у него меняется этикетка, а габариты и история сохраняются.
/// </summary>
public class BoxMarking
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BoxId { get; set; }
    public Box Box { get; set; } = null!;

    public string MarkingCode { get; set; } = null!;

    public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid AssignedByUserId { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? RevokedByUserId { get; set; }

    /// <summary>Причина перевыпуска. Обязательна при отзыве кода.</summary>
    public string? RevokeReason { get; set; }

    public bool IsActive => RevokedAt is null;
}
