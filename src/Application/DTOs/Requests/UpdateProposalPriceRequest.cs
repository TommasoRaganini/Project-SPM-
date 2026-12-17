namespace Application.DTOs.Requests;

public record UpdateProposalPriceRequest(string? PricingType, decimal? Price);
