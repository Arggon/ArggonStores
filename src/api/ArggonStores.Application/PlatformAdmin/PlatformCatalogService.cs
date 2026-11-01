using System.Text.Json;
using ArggonStores.Application.Common;
using ArggonStores.Application.Products;
using Microsoft.EntityFrameworkCore;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Application.PlatformAdmin;

public sealed class PlatformCatalogService : IPlatformCatalogService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IProductRepository _productRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IPlatformAuditRepository _auditRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDbExceptionInspector _dbExceptionInspector;

    public PlatformCatalogService(
        IProductRepository productRepository,
        ICategoryRepository categoryRepository,
        IPlatformAuditRepository auditRepository,
        IUnitOfWork unitOfWork,
        IDbExceptionInspector dbExceptionInspector)
    {
        _productRepository = productRepository;
        _categoryRepository = categoryRepository;
        _auditRepository = auditRepository;
        _unitOfWork = unitOfWork;
        _dbExceptionInspector = dbExceptionInspector;
    }

    public async Task<PlatformProductDto?> UpdatePlatformProductAsync(
        Guid productId,
        UpdatePlatformProductRequest request,
        PlatformAuditActor actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(actor);

        var errors = ProductValidator.Validate(
            request.Name, request.Description, request.Barcode, request.UnitType, request.TaxRate);
        if (errors.Count > 0)
            throw new DomainValidationException(errors[0].Message);

        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainValidationException("Reason is required.");

        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var product = await _productRepository.GetByIdAsync(productId, ct);
            if (product is null)
                return null;

            if (product.OwnerType != OwnerType.Platform)
                throw new CatalogOwnershipException(nameof(Product), productId);

            var category = await _categoryRepository.GetByIdAsync(request.CategoryId, ct);
            if (category is null)
                throw new DomainValidationException("Category not found.");

            var beforeJson = Snapshot(product);

            product.Update(
                request.Barcode.Trim(),
                request.Name.Trim(),
                request.Description,
                Enum.Parse<UnitType>(ProductValidator.NormalizeUnitType(request.UnitType)),
                request.TaxRate,
                request.CategoryId);

            var afterJson = Snapshot(product);

            var audit = PlatformAudit.Create(
                atUtc: DateTime.UtcNow,
                actorOid: actor.ActorOid,
                actorTid: actor.ActorTid,
                action: PlatformAudit.Actions.CatalogProductUpdate,
                resourceType: PlatformAudit.ResourceTypes.Product,
                resourceId: product.Id.ToString("D"),
                authTime: actor.AuthTime,
                amrSummary: actor.AmrSummary,
                acrsSummary: actor.AcrsSummary,
                reason: request.Reason,
                correlationId: actor.CorrelationId,
                beforeJson: beforeJson,
                afterJson: afterJson);

            await _auditRepository.AddAsync(audit, ct);
            try
            {
                await _unitOfWork.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (_dbExceptionInspector.IsUniqueViolation(ex))
            {
                throw new PlatformCatalogConflictException(
                    "Ya existe un producto con ese código de barras. Intentá con otro.",
                    ex);
            }
            await _productRepository.InvalidateProductCacheAsync(ct);

            return new PlatformProductDto
            {
                Id = product.Id,
                Barcode = product.Barcode,
                Name = product.Name,
                Description = product.Description,
                UnitType = product.UnitType.ToString(),
                TaxRate = product.TaxRate,
                CategoryId = product.CategoryId,
                IsActive = product.IsActive,
                UpdatedAt = product.UpdatedAt,
                AuditId = audit.Id,
            };
        }, cancellationToken);
    }

    private static string Snapshot(Product product) =>
        JsonSerializer.Serialize(
            new
            {
                barcode = product.Barcode,
                name = product.Name,
                description = product.Description,
                unitType = product.UnitType.ToString(),
                taxRate = product.TaxRate,
                categoryId = product.CategoryId,
                isActive = product.IsActive,
            },
            JsonOptions);
}
