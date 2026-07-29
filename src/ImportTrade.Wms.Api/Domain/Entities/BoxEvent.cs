using ImportTrade.Wms.Api.Domain.Enums;

namespace ImportTrade.Wms.Api.Domain.Entities;

/// <summary>
/// Журнал событий коробки. Append-only: записи не редактируются и не удаляются.
/// На этот журнал опираются акты и претензии, поэтому он ведётся с самого начала.
/// </summary>
public class BoxEvent
{
    public long Id { get; set; }

    public Guid BoxId { get; set; }
    public Box Box { get; set; } = null!;

    public BoxEventType Type { get; set; }

    /// <summary>Детали события в JSON. Схема свободная, читается только человеком и отчётами.</summary>
    public string? PayloadJson { get; set; }

    public Guid UserId { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}
