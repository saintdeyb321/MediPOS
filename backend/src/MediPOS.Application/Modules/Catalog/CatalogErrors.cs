using MediPOS.Application.Errors;

namespace MediPOS.Application.Modules.Catalog;

public static class CatalogErrors
{
    public static readonly ApplicationError CategoryNotFound = new("catalog.category_not_found", ErrorCategory.NotFound, "Category was not found.");
    public static readonly ApplicationError CategoryProductTypeMismatch = new("catalog.category_product_type", ErrorCategory.Validation,
        "The Medicines system category is reserved for medicine products.");
    public static readonly ApplicationError GlobalProductNotFound = new("catalog.global_product_not_found", ErrorCategory.NotFound, "Global product was not found.");
    public static readonly ApplicationError GlobalProductInactive = new("catalog.global_product_inactive", ErrorCategory.Conflict, "An active global product is required.");
    public static readonly ApplicationError BusinessProductNotFound = new("catalog.business_product_not_found", ErrorCategory.NotFound, "Business product was not found for the tenant.");
    public static readonly ApplicationError InternalCodeDuplicate = new("catalog.internal_code_duplicate", ErrorCategory.Conflict, "Internal code already exists for this tenant.");
    public static readonly ApplicationError ProductDuplicate = new("catalog.product_duplicate", ErrorCategory.Conflict,
        "An equivalent product already exists for this tenant, including inactive products.");
    public static readonly ApplicationError PresentationPricingDisabled = new("catalog.presentation_pricing_disabled", ErrorCategory.Validation,
        "Custom presentation prices are unavailable.");
    public static readonly ApplicationError ConcurrentChange = new("catalog.concurrent_change", ErrorCategory.Conflict, "Business product changed concurrently; reload before retrying.");
    public static readonly ApplicationError PricePrecision = new("catalog.price_precision", ErrorCategory.Validation, "New PEN prices support up to two decimal places.");
    public static readonly ApplicationError LegacyUnitsWriteBlocked = new("catalog.units_legacy_write_blocked", ErrorCategory.Conflict, "Use the versioned presentation configuration to make changes.");
    public static readonly ApplicationError PharmaNormalizationRequired = new("catalog.pharma_normalization_required", ErrorCategory.Conflict, "Legacy medicine requires structured component review before copying into a new product.");
}
