using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.Tenancy;

namespace ArggonStores.Domain.Entities;







public sealed class SubscriptionConstanciaDelivery : ITenantScoped
{
    public const int ChannelMaxLength = 32;
    public const int OutcomeMaxLength = 32;
    public const int MessageTypeMaxLength = 32;

    public const string ChannelEmail = SubscriptionConstancia.ChannelEmail;


    public const string ChannelMiSuscripcion = SubscriptionConstancia.ChannelMiSuscripcion;

    public const string OutcomeDelivered = "Delivered";
    public const string OutcomeUnknown = "Unknown";
    public const string OutcomeFailed = "Failed";


    public const string MessageTypeAcuse = "Acuse";


    public const string MessageTypeConstancia = "Constancia";

    private SubscriptionConstanciaDelivery()
    {
    }

    public Guid Id { get; private set; }
    public Guid ConstanciaId { get; private set; }
    public Guid StoreId { get; private set; }
    public string Channel { get; private set; } = string.Empty;
    public string Outcome { get; private set; } = string.Empty;
    public string MessageType { get; private set; } = string.Empty;
    public DateTime OccurredAt { get; private set; }
    public Guid? EmailSendRecordId { get; private set; }

    public static SubscriptionConstanciaDelivery Create(
        Guid constanciaId,
        Guid storeId,
        string channel,
        string outcome,
        DateTime occurredAtUtc,
        string messageType,
        Guid? emailSendRecordId = null)
    {
        if (constanciaId == Guid.Empty || storeId == Guid.Empty)
            throw new DomainValidationException("ConstanciaId and StoreId are required.");
        if (string.IsNullOrWhiteSpace(channel) || channel.Trim().Length > ChannelMaxLength)
            throw new DomainValidationException($"Channel is required and must be ≤{ChannelMaxLength}.");
        if (outcome is not (OutcomeDelivered or OutcomeUnknown or OutcomeFailed))
            throw new DomainValidationException("Outcome must be Delivered, Unknown, or Failed.");
        if (messageType is not (MessageTypeAcuse or MessageTypeConstancia))
            throw new DomainValidationException("MessageType must be Acuse or Constancia.");

        return new SubscriptionConstanciaDelivery
        {
            Id = Guid.NewGuid(),
            ConstanciaId = constanciaId,
            StoreId = storeId,
            Channel = channel.Trim(),
            Outcome = outcome,
            MessageType = messageType,
            OccurredAt = DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc),
            EmailSendRecordId = emailSendRecordId,
        };
    }
}
