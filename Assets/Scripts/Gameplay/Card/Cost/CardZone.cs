namespace Gameplay.Card.Zones
{
    // None = 实例尚未入任何区域（新建 CardModel 初始值、瞬态卡移除后）
    public enum CardZone
    {
        None,
        Deck,
        Hand,
        Discard,
        Played,
    }

    // 打出不再有 reason——打出走 Played 区，结构上区分弃置与打出
    public enum DiscardReason
    {
        Consumed,
        Overflow,
    }
}
