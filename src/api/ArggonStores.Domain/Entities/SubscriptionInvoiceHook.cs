using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;













public sealed class SubscriptionInvoiceHook : ITenantScoped
{
    public const int LastErrorCodeMaxLength = 64;


    public static DateTime TruncateToMicroseconds(DateTime value)
    {
        var utc = DateTime.SpecifyKind(value, DateTimeKind.Utc);
        return new DateTime(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerMicrosecond), DateTimeKind.Utc);
    }

    private SubscriptionInvoiceHook()
    {
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid StoreSubscriptionId { get; private set; }
    public string AuthorizedPaymentId { get; private set; } = string.Empty;

    public decimal AmountArs { get; private set; }
    public SubscriptionInvoiceHookStatus Status { get; private set; }
    public Guid? FiscalDocumentId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public DateTime UpdatedAt { get; private set; }
    public string? LastErrorCode { get; private set; }








    public DateTime? ReceptorRequeuedAt { get; private set; }









    public DateOnly? InvoiceDateOverride { get; private set; }

    public static SubscriptionInvoiceHook CreatePending(
        Guid storeId,
        Guid storeSubscriptionId,
        string authorizedPaymentId,
        decimal amountArs,
        DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(authorizedPaymentId))
            throw new DomainValidationException("AuthorizedPaymentId is required.");
        if (amountArs < 0)
            throw new DomainValidationException("AmountArs cannot be negative.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return new SubscriptionInvoiceHook
        {
            Id = Guid.NewGuid(),
            StoreId = storeId,
            StoreSubscriptionId = storeSubscriptionId,
            AuthorizedPaymentId = authorizedPaymentId.Trim(),
            AmountArs = amountArs,
            Status = SubscriptionInvoiceHookStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }






    public void MarkClaimed(DateTime utcNow, TimeSpan leaseDuration)
    {
        if (Status != SubscriptionInvoiceHookStatus.Pending)
            throw new DomainValidationException("Only Pending hooks can be claimed.");
        if (leaseDuration <= TimeSpan.Zero)
            throw new DomainValidationException("Claim lease must be positive.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        UpdatedAt = TruncateToMicroseconds(now + leaseDuration);
    }






    public void MarkIssued(Guid fiscalDocumentId, DateTime utcNow)
    {
        if (Status is not (SubscriptionInvoiceHookStatus.Pending or SubscriptionInvoiceHookStatus.Failed))
            throw new DomainValidationException($"Only Pending or Failed hooks can be marked Issued (was {Status}).");
        if (fiscalDocumentId == Guid.Empty)
            throw new DomainValidationException("FiscalDocumentId is required.");

        Status = SubscriptionInvoiceHookStatus.Issued;
        FiscalDocumentId = fiscalDocumentId;
        LastErrorCode = null;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }





    public void RenewLease(DateTime utcNow, TimeSpan leaseDuration)
    {
        if (Status != SubscriptionInvoiceHookStatus.Pending)
            throw new DomainValidationException("Only Pending hooks can renew a claim lease.");
        if (leaseDuration <= TimeSpan.Zero)
            throw new DomainValidationException("Claim lease must be positive.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var candidate = TruncateToMicroseconds(now + leaseDuration);

        if (candidate > UpdatedAt)
            UpdatedAt = candidate;
    }


    public void MarkFailed(string errorCode, DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.Pending)
            throw new DomainValidationException($"Only Pending hooks can be marked Failed (was {Status}).");
        if (string.IsNullOrWhiteSpace(errorCode))
            throw new DomainValidationException("LastErrorCode is required.");
        var code = errorCode.Trim();
        if (code.Length > LastErrorCodeMaxLength)
            throw new DomainValidationException(
                $"LastErrorCode must be at most {LastErrorCodeMaxLength} characters.");

        Status = SubscriptionInvoiceHookStatus.Failed;
        LastErrorCode = code;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }





    public void MarkNeedsReceptor(string errorCode, DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.Pending)
            throw new DomainValidationException($"Only Pending hooks can enter NeedsReceptor (was {Status}).");
        if (string.IsNullOrWhiteSpace(errorCode))
            throw new DomainValidationException("LastErrorCode is required.");
        var code = errorCode.Trim();
        if (code.Length > LastErrorCodeMaxLength)
            throw new DomainValidationException(
                $"LastErrorCode must be at most {LastErrorCodeMaxLength} characters.");

        Status = SubscriptionInvoiceHookStatus.NeedsReceptor;
        LastErrorCode = code;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }






    public void PromoteFromNeedsReceptor(DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.NeedsReceptor)
            throw new DomainValidationException($"Only NeedsReceptor hooks can be promoted to Pending (was {Status}).");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        Status = SubscriptionInvoiceHookStatus.Pending;
        LastErrorCode = null;
        ReceptorRequeuedAt = now;
        UpdatedAt = now;
    }




    public void FlagManualReview(string manualReviewCode, DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.NeedsReceptor)
            throw new DomainValidationException($"Only NeedsReceptor hooks can be flagged for manual review (was {Status}).");
        if (string.IsNullOrWhiteSpace(manualReviewCode))
            throw new DomainValidationException("LastErrorCode is required.");
        var code = manualReviewCode.Trim();
        if (code.Length > LastErrorCodeMaxLength)
            throw new DomainValidationException(
                $"LastErrorCode must be at most {LastErrorCodeMaxLength} characters.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        LastErrorCode = code;
        ReceptorRequeuedAt = now;
        UpdatedAt = now;
    }








    public void RequeueWithInvoiceDate(DateOnly invoiceDate, DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.NeedsReceptor)
            throw new DomainValidationException(
                $"Only NeedsReceptor hooks can be re-dated to Pending (was {Status}).");
        if (invoiceDate == default)
            throw new DomainValidationException("InvoiceDate is required.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        Status = SubscriptionInvoiceHookStatus.Pending;
        LastErrorCode = null;
        InvoiceDateOverride = invoiceDate;
        ReceptorRequeuedAt = now;
        UpdatedAt = now;
    }









    public void CloseAsNotInvoiceable(DateTime utcNow)
    {
        if (Status != SubscriptionInvoiceHookStatus.NeedsReceptor)
            throw new DomainValidationException(
                $"Only NeedsReceptor hooks can be closed as NotInvoiceable (was {Status}).");

        Status = SubscriptionInvoiceHookStatus.NotInvoiceable;
        UpdatedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    }



















}
