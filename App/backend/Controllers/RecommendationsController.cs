using DatSan.Api.DTOs;
using DatSan.Api.Recommendation;
using DatSan.Api.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DatSan.Api.Controllers;

/// <summary>Module AI gợi ý sân (mục 7 tài liệu).</summary>
[ApiController]
[Route("api/recommendations")]
[Authorize(Roles = "player")]
public sealed class RecommendationsController(IRecommendationService recommendations) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ApiResponse<RecommendationResponse>>> Recommend(
        RecommendationRequest request, CancellationToken cancellationToken) =>
        Ok(new ApiResponse<RecommendationResponse>(
            await recommendations.RecommendAsync(User.GetUserId(), request, cancellationToken)));
}
