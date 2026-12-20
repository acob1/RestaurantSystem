using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class PaymentService(BusinessDbContext db, IConfiguration config, ICloudinaryService cloudinary, ICurrentActor current) : IPaymentService
{
    public async Task<PaymentInitializedDto> Initialize(InitializePaymentRequest request, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.OrderId, ct)
            ?? throw new NotFoundException("Order not found.");

        if (order.Status != OrderStatus.AwaitingConfirmation && order.Status != OrderStatus.AwaitingPayment)
            throw new BusinessRuleException($"Order cannot accept payment in status {order.Status}.");

        var method = Parse.Name<PaymentMethod>(request.Method, "method");
        var reference = $"PAY-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(10000, 99999)}";

        var payment = new PaymentAttempt(request.OrderId, reference, method, order.TotalMinor, TimeSpan.FromHours(24));

        // For Paystack, we would integrate with Paystack API here and set the checkout URL
        // For now, we'll just create the payment attempt in test mode
        if (method == PaymentMethod.Paystack)
        {
            // In test mode, generate a mock checkout URL
            payment.SetCheckoutUrl($"https://checkout.paystack.com/test/{reference}", null);
        }

        db.PaymentAttempts.Add(payment);

        // Update order status to awaiting payment
        var orderEntity = await db.Orders.SingleAsync(x => x.Id == request.OrderId, ct);
        if (orderEntity.Status == OrderStatus.AwaitingConfirmation)
        {
            orderEntity.TransitionTo(OrderStatus.AwaitingPayment);
            db.OrderStatusHistories.Add(new OrderStatusHistory(order.Id, OrderStatus.AwaitingConfirmation, OrderStatus.AwaitingPayment, null, "System"));
        }

        await db.SaveChangesAsync(ct);

        return new PaymentInitializedDto(payment.Id, payment.Reference, payment.CheckoutUrl);
    }

    public async Task<PaymentAttemptDto?> GetByReference(string reference, CancellationToken ct)
    {
        return await db.PaymentAttempts.AsNoTracking()
            .Where(x => x.Reference == reference)
            .Select(x => ToDto(x))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<PaymentAttemptDto?> GetById(Guid id, CancellationToken ct)
    {
        return await db.PaymentAttempts.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => ToDto(x))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<PaymentAttemptDto>> GetByOrder(Guid orderId, CancellationToken ct)
    {
        return await db.PaymentAttempts.AsNoTracking()
            .Where(x => x.OrderId == orderId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => ToDto(x))
            .ToListAsync(ct);
    }

    public async Task MarkVerified(string reference, string externalReference, CancellationToken ct)
    {
        var payment = await db.PaymentAttempts.SingleOrDefaultAsync(x => x.Reference == reference, ct)
            ?? throw new NotFoundException("Payment not found.");

        payment.MarkVerified(externalReference);

        // Update order status
        var order = await db.Orders.SingleAsync(x => x.Id == payment.OrderId, ct);
        var oldStatus = order.Status;
        order.TransitionTo(OrderStatus.Paid);
        db.OrderStatusHistories.Add(new OrderStatusHistory(order.Id, oldStatus, OrderStatus.Paid, "Payment verified", "System"));

        await db.SaveChangesAsync(ct);
    }

    public async Task MarkFailed(string reference, string reason, CancellationToken ct)
    {
        var payment = await db.PaymentAttempts.SingleOrDefaultAsync(x => x.Reference == reference, ct)
            ?? throw new NotFoundException("Payment not found.");

        payment.MarkFailed(reason);
        await db.SaveChangesAsync(ct);
    }

    private static PaymentAttemptDto ToDto(PaymentAttempt x) => new(
        x.Id, x.OrderId, x.Reference, x.Method.ToString(), x.Status.ToString(),
        x.AmountMinor, x.Currency, x.CheckoutUrl, x.CreatedAt, x.ExpiresAt, x.VerifiedAt
    );

    public PaymentDetailsDto GetPaymentDetails()
    {
        return new PaymentDetailsDto(
            config["Payments:BankName"] ?? "",
            config["Payments:BankAccountNumber"] ?? "",
            config["Payments:BankAccountName"] ?? "",
            config["Payments:MoMoNumber"] ?? "",
            config["Payments:MoMoName"] ?? ""
        );
    }

    public async Task<PaymentEvidenceDto> UploadEvidence(UploadEvidenceRequest request, CancellationToken ct)
    {
        var payment = await db.PaymentAttempts.SingleOrDefaultAsync(x => x.Id == request.PaymentAttemptId, ct)
            ?? throw new NotFoundException("Payment attempt not found.");

        if (payment.Status == PaymentStatus.Verified)
            throw new BusinessRuleException("Payment is already verified.");

        // Upload to Cloudinary
        var uploadResult = await cloudinary.UploadImageAsync(
            request.Base64Image,
            "payment-evidence",
            request.FileName,
            ct
        );

        // Compute hash for duplicate detection
        var base64Data = request.Base64Image.Contains(',')
            ? request.Base64Image.Split(',')[1]
            : request.Base64Image;
        var bytes = Convert.FromBase64String(base64Data);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));

        // Create evidence record
        var evidence = new PaymentEvidence(
            request.PaymentAttemptId,
            uploadResult.PublicId,
            uploadResult.AssetId,
            uploadResult.SecureUrl,
            hash
        );
        db.PaymentEvidences.Add(evidence);

        // Create pending review record
        var review = new PaymentReview(payment.Id, evidence.Id);
        db.PaymentReviews.Add(review);

        // Update order status to PaymentUnderReview
        var order = await db.Orders.SingleAsync(x => x.Id == payment.OrderId, ct);
        if (order.Status == OrderStatus.AwaitingPayment)
        {
            var oldStatus = order.Status;
            order.TransitionTo(OrderStatus.PaymentUnderReview);
            db.OrderStatusHistories.Add(new OrderStatusHistory(order.Id, oldStatus, OrderStatus.PaymentUnderReview, "Evidence uploaded", "System"));
        }

        await db.SaveChangesAsync(ct);

        return new PaymentEvidenceDto(evidence.Id, evidence.PaymentAttemptId, evidence.CloudinaryUrl, evidence.UploadedAt);
    }

    public async Task<IReadOnlyList<PaymentReviewDto>> GetPendingReviews(CancellationToken ct)
    {
        return await db.PaymentReviews.AsNoTracking()
            .Where(x => x.Approved == null)
            .Join(db.PaymentAttempts.AsNoTracking(), r => r.PaymentAttemptId, p => p.Id, (r, p) => new { Review = r, Payment = p })
            .Join(db.Orders.AsNoTracking(), rp => rp.Payment.OrderId, o => o.Id, (rp, o) => new { rp.Review, rp.Payment, Order = o })
            .GroupJoin(db.PaymentEvidences.AsNoTracking(), rpo => rpo.Review.EvidenceId, e => e.Id, (rpo, evidences) => new { rpo.Review, rpo.Payment, rpo.Order, Evidence = evidences.FirstOrDefault() })
            .OrderByDescending(x => x.Review.CreatedAt)
            .Select(x => new PaymentReviewDto(
                x.Review.Id,
                x.Payment.Id,
                x.Payment.Reference,
                x.Order.Id,
                x.Order.OrderNumber,
                x.Payment.AmountMinor,
                x.Payment.Currency,
                x.Payment.Method.ToString(),
                x.Payment.Status.ToString(),
                x.Evidence != null ? x.Evidence.Id : null,
                x.Evidence != null ? x.Evidence.CloudinaryUrl : null,
                x.Review.Approved,
                x.Review.ReviewedBy,
                x.Review.Notes,
                x.Review.CreatedAt,
                x.Review.ReviewedAt
            ))
            .ToListAsync(ct);
    }

    public async Task<PaymentReviewDto?> GetReviewById(Guid reviewId, CancellationToken ct)
    {
        return await db.PaymentReviews.AsNoTracking()
            .Where(x => x.Id == reviewId)
            .Join(db.PaymentAttempts.AsNoTracking(), r => r.PaymentAttemptId, p => p.Id, (r, p) => new { Review = r, Payment = p })
            .Join(db.Orders.AsNoTracking(), rp => rp.Payment.OrderId, o => o.Id, (rp, o) => new { rp.Review, rp.Payment, Order = o })
            .GroupJoin(db.PaymentEvidences.AsNoTracking(), rpo => rpo.Review.EvidenceId, e => e.Id, (rpo, evidences) => new { rpo.Review, rpo.Payment, rpo.Order, Evidence = evidences.FirstOrDefault() })
            .Select(x => new PaymentReviewDto(
                x.Review.Id,
                x.Payment.Id,
                x.Payment.Reference,
                x.Order.Id,
                x.Order.OrderNumber,
                x.Payment.AmountMinor,
                x.Payment.Currency,
                x.Payment.Method.ToString(),
                x.Payment.Status.ToString(),
                x.Evidence != null ? x.Evidence.Id : null,
                x.Evidence != null ? x.Evidence.CloudinaryUrl : null,
                x.Review.Approved,
                x.Review.ReviewedBy,
                x.Review.Notes,
                x.Review.CreatedAt,
                x.Review.ReviewedAt
            ))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<PaymentReviewDto> ReviewPayment(Guid reviewId, ReviewPaymentRequest request, CancellationToken ct)
    {
        var reviewedBy = current.Actor.Name;
        var review = await db.PaymentReviews.SingleOrDefaultAsync(x => x.Id == reviewId, ct)
            ?? throw new NotFoundException("Review not found.");

        if (review.Approved != null)
            throw new BusinessRuleException("Review has already been processed.");

        var payment = await db.PaymentAttempts.SingleAsync(x => x.Id == review.PaymentAttemptId, ct);
        var order = await db.Orders.SingleAsync(x => x.Id == payment.OrderId, ct);

        if (request.Approved)
        {
            review.Approve(reviewedBy, request.Notes);
            payment.MarkVerified($"MANUAL-{reviewId}");

            var oldStatus = order.Status;
            order.TransitionTo(OrderStatus.Paid);
            db.OrderStatusHistories.Add(new OrderStatusHistory(order.Id, oldStatus, OrderStatus.Paid, $"Payment approved by {reviewedBy}", reviewedBy));
        }
        else
        {
            review.Reject(reviewedBy, request.Notes);
            payment.MarkFailed(request.Notes ?? "Payment rejected by admin");

            var oldStatus = order.Status;
            order.TransitionTo(OrderStatus.AwaitingPayment);
            db.OrderStatusHistories.Add(new OrderStatusHistory(order.Id, oldStatus, OrderStatus.AwaitingPayment, $"Payment rejected: {request.Notes}", reviewedBy));
        }

        db.Audit(current.Actor, request.Approved ? "payment.approved" : "payment.rejected", payment.Id, "PaymentAttempt", payment.Reference);
        await db.SaveChangesAsync(ct);

        return (await GetReviewById(reviewId, ct))!;
    }
}
