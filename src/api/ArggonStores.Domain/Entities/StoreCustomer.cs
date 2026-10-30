using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Domain.Entities;

/// <summary>
/// A customer a store keeps in its own Clientes list (POS / counter customers).
/// Belongs to exactly one store; it is not the marketplace login account (<see cref="Customer"/>).
/// </summary>
public class StoreCustomer : ITenantScoped
{
    public const int FullNameMaxLength = 120;
    public const int DocumentMaxLength = 20;
    public const int EmailMaxLength = 254;
    public const int PhoneMaxLength = 40;
    public const int NotesMaxLength = 500;

    public StoreCustomer()
    {
    }

    public StoreCustomer(Guid id, Guid storeId, string fullName, string? documentNumber, string? email, string? phone, string? notes, DateTime? createdAt = null)
    {
        if (storeId == Guid.Empty)
            throw new DomainValidationException("Store id is required.");
        Id = id;
        StoreId = storeId;
        CreatedAt = createdAt ?? DateTime.UtcNow;
        Update(fullName, documentNumber, email, phone, notes, CreatedAt);
    }

    public Guid Id { get; private set; }
    public Guid StoreId { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string? DocumentNumber { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string? Notes { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public void Update(string fullName, string? documentNumber, string? email, string? phone, string? notes, DateTime? utcNow = null)
    {
        var name = fullName?.Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainValidationException("El nombre es obligatorio.");
        if (name.Length > FullNameMaxLength)
            throw new DomainValidationException($"El nombre admite hasta {FullNameMaxLength} caracteres.");

        var doc = Normalize(documentNumber);
        if (doc is not null && (doc.Length > DocumentMaxLength || !doc.All(c => char.IsDigit(c) || c == '-' || c == '.')))
            throw new DomainValidationException("El DNI/CUIT solo admite números, puntos y guiones.");

        var mail = Normalize(email)?.ToLowerInvariant();
        if (mail is not null && (mail.Length > EmailMaxLength || !mail.Contains('@') || mail.StartsWith('@') || mail.EndsWith('@')))
            throw new DomainValidationException("El email no es válido.");

        var tel = Normalize(phone);
        if (tel is not null && tel.Length > PhoneMaxLength)
            throw new DomainValidationException($"El teléfono admite hasta {PhoneMaxLength} caracteres.");

        var note = Normalize(notes);
        if (note is not null && note.Length > NotesMaxLength)
            throw new DomainValidationException($"Las notas admiten hasta {NotesMaxLength} caracteres.");

        FullName = name;
        DocumentNumber = doc;
        Email = mail;
        Phone = tel;
        Notes = note;
        UpdatedAt = utcNow ?? DateTime.UtcNow;
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
