using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Domain.Entities;

public class Store
{
    public Store()
    {
    }

    public Store(
        Guid id,
        string name,
        string address,
        string? phone,
        string? email,
        string? hours,
        string? logoUrl,
        double? latitude,
        double? longitude,
        string subdomain,
        DateTime createdAt)
    {
        Id = id;
        Name = name;
        Address = address;
        Phone = phone;
        Email = email;
        Hours = hours;
        LogoUrl = logoUrl;
        Latitude = latitude;
        Longitude = longitude;
        Subdomain = subdomain;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        IsActive = true;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Hours { get; private set; }
    public string? LogoUrl { get; private set; }
    public string? FooterMessage { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string Subdomain { get; private set; } = string.Empty;

    public string? Cuit { get; private set; }
    public string? LegalName { get; private set; }
    public IvaCondition? IvaCondition { get; private set; }
    public string? GrossIncomeNumber { get; private set; }
    public DateOnly? ActivityStartDate { get; private set; }
    public bool IsActive { get; private set; }

    public IReadOnlyList<string> MissingSellerIdentityFields()
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(Name) && string.IsNullOrWhiteSpace(LegalName))
            missing.Add("Razón social o nombre del proveedor");
        if (string.IsNullOrWhiteSpace(Cuit))
            missing.Add("CUIT");
        if (string.IsNullOrWhiteSpace(Address))
            missing.Add("Domicilio");
        if (string.IsNullOrWhiteSpace(Email))
            missing.Add("Correo de contacto");
        return missing;
    }

    public bool LegalHold { get; private set; }

    public LegalHoldReasonCode? LegalHoldReasonCode { get; private set; }
    public Guid? LegalHoldSetBy { get; private set; }
    public DateTime? LegalHoldSetAt { get; private set; }

    public Guid? LegalHoldClearedBy { get; private set; }
    public DateTime? LegalHoldClearedAt { get; private set; }
    public string? LegalHoldClearReason { get; private set; }

    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }


    public string? ReceptorConditionKey { get; private set; }

    public int? ReceptorCondicionIvaId { get; private set; }

    public int? ReceptorDocTipo { get; private set; }

    public string? ReceptorDocNro { get; private set; }

    public string? ReceptorName { get; private set; }

    public int ReceptorProfileVersion { get; private set; }

    public DateTime? ReceptorUpdatedAt { get; private set; }

    public void Update(
        string? name,
        string? address,
        string? phone,
        string? email,
        string? hours,
        string? logoUrl,
        double? latitude,
        double? longitude,
        string? subdomain,
        string? footerMessage = null)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            Name = name;
        }

        if (!string.IsNullOrWhiteSpace(address))
        {
            Address = address;
        }

        if (phone is not null)
        {
            Phone = phone;
        }

        if (email is not null)
        {
            Email = email;
        }

        if (hours is not null)
        {
            Hours = hours;
        }

        if (logoUrl is not null)
        {
            LogoUrl = logoUrl;
        }

        if (latitude.HasValue)
        {
            Latitude = latitude;
        }

        if (longitude.HasValue)
        {
            Longitude = longitude;
        }

        if (!string.IsNullOrWhiteSpace(subdomain))
        {
            Subdomain = subdomain;
        }

        if (footerMessage is not null)
        {
            if (footerMessage.Length > 500)
            {
                throw new DomainValidationException("Store footer message must be at most 500 characters long.");
            }

            FooterMessage = footerMessage;
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateFiscalData(
        string? cuit,
        string? legalName,
        IvaCondition? ivaCondition,
        string? grossIncomeNumber,
        DateOnly? activityStartDate,
        bool clearIvaCondition = false,
        bool clearActivityStartDate = false)
    {
        if (cuit is not null)
        {
            if (cuit.Trim().Length == 0)
            {
                Cuit = null;
            }
            else if (!ValueObjects.Cuit.IsValid(cuit))
            {
                throw new DomainValidationException("CUIT must have 11 digits and a valid check digit.");
            }
            else
            {
                Cuit = ValueObjects.Cuit.Normalize(cuit);
            }
        }

        if (legalName is not null)
        {
            if (legalName.Length > 200)
                throw new DomainValidationException("Legal name must be at most 200 characters long.");
            LegalName = legalName.Trim().Length == 0 ? null : legalName.Trim();
        }

        if (grossIncomeNumber is not null)
        {
            if (grossIncomeNumber.Length > 50)
                throw new DomainValidationException("Gross income number must be at most 50 characters long.");
            GrossIncomeNumber = grossIncomeNumber.Trim().Length == 0 ? null : grossIncomeNumber.Trim();
        }

        if (clearIvaCondition) IvaCondition = null;
        else if (ivaCondition.HasValue) IvaCondition = ivaCondition;

        if (clearActivityStartDate) ActivityStartDate = null;
        else if (activityStartDate.HasValue) ActivityStartDate = activityStartDate;

        UpdatedAt = DateTime.UtcNow;
    }

    public void SetReceptorProfile(
        string conditionKey,
        int condicionIvaId,
        int docTipo,
        string docNro,
        string name,
        DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(conditionKey) || conditionKey.Trim().Length > 30)
            throw new DomainValidationException("Receptor condition is required (max 30 characters).");
        if (condicionIvaId <= 0)
            throw new DomainValidationException("Receptor CondicionIVAReceptorId must be positive.");
        if (docTipo <= 0)
            throw new DomainValidationException("Receptor DocTipo must be positive.");
        if (string.IsNullOrWhiteSpace(docNro) || docNro.Length > 11 || !docNro.All(char.IsAsciiDigit))
            throw new DomainValidationException("Receptor document number must be 1-11 digits.");
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200)
            throw new DomainValidationException("Receptor name must be 1-200 characters.");

        var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        ReceptorConditionKey = conditionKey.Trim();
        ReceptorCondicionIvaId = condicionIvaId;
        ReceptorDocTipo = docTipo;
        ReceptorDocNro = docNro;
        ReceptorName = name.Trim();
        ReceptorProfileVersion++;
        ReceptorUpdatedAt = now;
        UpdatedAt = now;
    }

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }

    public StoreLegalHoldEvent SetLegalHold(LegalHoldReasonCode reasonCode, Guid setBy, DateTime utcNow)
    {
        if (setBy == Guid.Empty)
            throw new DomainValidationException("LegalHoldSetBy is required.");
        LegalHold = true;
        LegalHoldReasonCode = reasonCode;
        LegalHoldSetBy = setBy;
        LegalHoldSetAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        LegalHoldClearedBy = null;
        LegalHoldClearedAt = null;
        LegalHoldClearReason = null;
        UpdatedAt = LegalHoldSetAt.Value;
        return StoreLegalHoldEvent.ForSet(Id, reasonCode, setBy, LegalHoldSetAt.Value);
    }

    public StoreLegalHoldEvent ClearLegalHold(Guid clearedBy, string reason, DateTime utcNow)
    {
        if (clearedBy == Guid.Empty)
            throw new DomainValidationException("LegalHoldClearedBy is required.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainValidationException("LegalHoldClearReason is required.");
        if (reason.Length > 128)
            throw new DomainValidationException("LegalHoldClearReason must be at most 128 characters.");
        if (!LegalHold)
            throw new DomainValidationException("Store is not under legal hold.");

        var priorReason = LegalHoldReasonCode;
        var at = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        LegalHold = false;
        LegalHoldClearedBy = clearedBy;
        LegalHoldClearedAt = at;
        LegalHoldClearReason = reason.Trim();
        UpdatedAt = at;
        return StoreLegalHoldEvent.ForCleared(Id, clearedBy, LegalHoldClearReason, priorReason, at);
    }
}
