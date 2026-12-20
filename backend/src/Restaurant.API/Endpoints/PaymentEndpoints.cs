using Restaurant.API.Security;
using Restaurant.Application;

namespace Restaurant.API.Endpoints;

public static class PaymentEndpoints
{
    public static void MapPayments(this RouteGroupBuilder api)
    {
        var payments = api.MapGroup("/payments").WithTags("Payments").RequireAuthorization(Policies.Ordering);
        payments.MapPost("/initialize", (InitializePaymentRequest request, IPaymentService service, CancellationToken ct) => service.Initialize(request, ct));
        payments.MapGet("/details", (ISettingsService service, CancellationToken ct) => service.PaymentDetails(ct));
        payments.MapPost("/evidence", async (UploadEvidenceRequest request, IPaymentService service, CancellationToken ct) =>
        {
            var evidence = await service.UploadEvidence(request, ct);
            return Results.Created($"/api/v1/payments/evidence/{evidence.Id}", evidence);
        });
        payments.MapGet("/{id:guid}", async (Guid id, IPaymentService service, CancellationToken ct) =>
            await service.GetById(id, ct) is { } payment ? Results.Ok(payment) : Results.NotFound());
        api.MapGet("/orders/{orderId:guid}/payments", (Guid orderId, IPaymentService service, CancellationToken ct) =>
            service.GetByOrder(orderId, ct)).WithTags("Payments").RequireAuthorization(Policies.OrdersRead);

        var reviews = api.MapGroup("/payments/reviews").WithTags("Payment review").RequireAuthorization(Policies.PaymentsReview);
        reviews.MapGet("/", (IPaymentService service, CancellationToken ct) => service.GetPendingReviews(ct));
        reviews.MapGet("/{reviewId:guid}", async (Guid reviewId, IPaymentService service, CancellationToken ct) =>
            await service.GetReviewById(reviewId, ct) is { } review ? Results.Ok(review) : Results.NotFound());
        reviews.MapPost("/{reviewId:guid}/decision", (Guid reviewId, ReviewPaymentRequest request, IPaymentService service, CancellationToken ct) =>
            service.ReviewPayment(reviewId, request, ct));
    }
}
