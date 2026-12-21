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
        payments.MapPost("/evidence", async (UploadEvidenceRequest request, IReceiptService service, CancellationToken ct) =>
        {
            var evidence = await service.Submit(request.PaymentAttemptId, Infrastructure.ImageFile.FromBase64(request.Base64Image).Bytes, ct);
            return Results.Json(evidence, statusCode: evidence.AlreadyReceived ? 200 : 201);
        }).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(8 * 1024 * 1024));
        payments.MapGet("/{id:guid}", async (Guid id, IPaymentService service, CancellationToken ct) =>
            await service.GetById(id, ct) is { } payment ? Results.Ok(payment) : Results.NotFound());
        api.MapGet("/orders/{orderId:guid}/payments", (Guid orderId, IPaymentService service, CancellationToken ct) =>
            service.GetByOrder(orderId, ct)).WithTags("Payments").RequireAuthorization(Policies.OrdersRead);

        // Asking again is safe: the answer always comes from Paystack, never from the caller.
        payments.MapPost("/{id:guid}/check", async (Guid id, IPaymentService service, CancellationToken ct) =>
            await service.GetById(id, ct) is { } payment ? Results.Ok(payment.Method == "Paystack" ? await service.Verify(payment.Reference, ct) : payment) : Results.NotFound());

        var finance = api.MapGroup("/payments").WithTags("Payment review").RequireAuthorization(Policies.PaymentsReview);
        finance.MapGet("/reviews", (IReceiptService service, int? page, int? pageSize, bool? decided, CancellationToken ct) =>
        {
            var (p, size) = Paging.Check(page, pageSize);
            return service.Reviews(decided != true, p, size, ct);
        });
        finance.MapGet("/reviews/{reviewId:guid}", async (Guid reviewId, IReceiptService service, CancellationToken ct) =>
            await service.Review(reviewId, ct) is { } review ? Results.Ok(review) : Results.NotFound());
        finance.MapPost("/reviews/{reviewId:guid}/decision", (Guid reviewId, ReviewPaymentRequest request, IReceiptService service, CancellationToken ct) =>
            service.Decide(reviewId, request, ct));
        finance.MapGet("/evidence/{id:guid}/access", (Guid id, HttpResponse response, IReceiptService service, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return service.Access(id, ct);
        });
        finance.MapDelete("/evidence/{id:guid}", async (Guid id, IReceiptService service, CancellationToken ct) => { await service.Delete(id, ct); return Results.NoContent(); });
        finance.MapGet("/{id:guid}/transactions", (Guid id, IPaymentService service, CancellationToken ct) => service.Transactions(id, ct));
        finance.MapPost("/{id:guid}/refund", (Guid id, RefundRequest request, IPaymentService service, CancellationToken ct) => service.Refund(id, request, ct));
        finance.MapGet("/reconciliation", (IPaymentService service, CancellationToken ct) => service.Reconciliation(ct));
        finance.MapPost("/reconciliation/{transactionId:guid}/resolve", async (Guid transactionId, ResolveRequest request, IPaymentService service, CancellationToken ct) =>
        {
            await service.Resolve(transactionId, request.Note, ct);
            return Results.NoContent();
        });
    }
}
