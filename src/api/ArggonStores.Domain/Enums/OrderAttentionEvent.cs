namespace ArggonStores.Domain.Enums;

/// <summary>What happened to an order's attention flag (#783). Stored as smallint.</summary>
public enum OrderAttentionEvent : short
{
    /// <summary>A reason was set on the order, or replaced a less severe or resolved one.</summary>
    Raised = 1,

    /// <summary>A Manager marked the active reason as resolved.</summary>
    Resolved = 2,
}
