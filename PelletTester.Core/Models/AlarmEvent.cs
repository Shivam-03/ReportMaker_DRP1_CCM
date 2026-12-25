namespace PelletTester.Core.Models;

/// <summary>One occurrence of an alarm: raised on a 0->1 edge, cleared on a 1->0 edge.</summary>
public sealed class AlarmEvent
{
    public AlarmEvent(AlarmDefinition definition, DateTime raisedAt)
    {
        Definition = definition;
        RaisedAt = raisedAt;
    }

    public AlarmDefinition Definition { get; }
    public DateTime RaisedAt { get; }
    public DateTime? ClearedAt { get; set; }

    /// <summary>When the operator acknowledged the alarm (stops the flashing; null = not acknowledged).</summary>
    public DateTime? AcknowledgedAt { get; set; }

    public bool IsAcknowledged => AcknowledgedAt is not null;

    public bool IsActive => ClearedAt is null;
}
