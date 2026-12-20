namespace Restaurant.Application;

public sealed record PaymentAttemptDto(
    Guid Id,
    Guid OrderId,
    string Reference,
    string Method,
    string Status,
    long AmountMinor,
    string Currency,
    string? CheckoutUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? VerifiedAt
);

public sealed record InitializePaymentRequest(Guid OrderId, string Method);
public sealed record PaymentInitializedDto(Guid PaymentAttemptId, string Reference, string? CheckoutUrl);

// Payment details for manual payment (bank transfer / MoMo)
public sealed record PaymentDetailsDto(
    string BankName,
    string BankAccountNumber,
    string BankAccountName,
    string MoMoNumber,
    string MoMoName
);

// Base64 stays supported for the simulated flow; WhatsApp photos are downloaded by the backend instead.
public sealed record UploadEvidenceRequest(Guid PaymentAttemptId, [System.ComponentModel.DataAnnotations.Required] string Base64Image);
public sealed record PaymentEvidenceDto(Guid Id, Guid PaymentAttemptId, DateTimeOffset UploadedAt, bool AlreadyReceived);
/// <summary>No image URL is ever listed. Staff request a short-lived link for one receipt at a time.</summary>
public sealed record ReceiptDto(Guid Id, DateTimeOffset UploadedAt, string Format, long Bytes, bool DuplicateImage, bool Deleted,
    string? CandidateReference, long? CandidateAmountMinor);
public sealed record ReceiptAccessDto(string Url, DateTimeOffset ExpiresAt);

public sealed record PaymentReviewDto(Guid Id, Guid PaymentAttemptId, string PaymentReference, Guid OrderId, string OrderNumber, string OrderStatus,
    string Customer, long AmountMinor, string Currency, string PaymentMethod, string PaymentStatus, bool? Approved, string? ReviewedBy, string? Notes,
    DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt, IReadOnlyList<ReceiptDto> Receipts);

/// <summary>
/// Approval needs either the transfer's reference and amount as seen in the restaurant's own account, or an explicit simulated approval.
/// </summary>
public sealed record ReviewPaymentRequest(bool Approved, string? Notes, string? TransactionReference = null, long? ReceivedAmountMinor = null, bool Simulated = false);
public sealed record RefundRequest([System.ComponentModel.DataAnnotations.Required] string Reason, string? TransactionReference = null, bool Simulated = false);
public sealed record ResolveRequest([System.ComponentModel.DataAnnotations.Required] string Note);

/// <summary>Kind is Mismatch, RefundDue or RefundProblem. Only a mismatch is closed with a note; the others close when the refund succeeds.</summary>
public sealed record ReconciliationItemDto(string Kind, Guid PaymentAttemptId, Guid? TransactionId, string PaymentReference, string OrderNumber,
    string OrderStatus, string Method, long AmountMinor, string Detail, DateTimeOffset Since);
public sealed record TransactionDto(Guid Id, string Kind, string State, string Provider, string ExternalId, long AmountMinor, string Currency,
    string Environment, string? Detail, string RecordedBy, DateTimeOffset CreatedAt, string? ResolvedBy, string? Resolution);

public interface IPaymentService
{
    Task<PaymentInitializedDto> Initialize(InitializePaymentRequest request, CancellationToken ct);
    Task<PaymentAttemptDto?> GetById(Guid id, CancellationToken ct);
    Task<IReadOnlyList<PaymentAttemptDto>> GetByOrder(Guid orderId, CancellationToken ct);
    Task<IReadOnlyList<TransactionDto>> Transactions(Guid attemptId, CancellationToken ct);
    /// <summary>Asks Paystack for the truth about a payment and applies it. Safe to repeat.</summary>
    Task<PaymentAttemptDto> Verify(string reference, CancellationToken ct);
    Task<PaymentAttemptDto> Refund(Guid attemptId, RefundRequest request, CancellationToken ct);
    /// <summary>Brings unfinished refunds for a payment up to date with Paystack.</summary>
    Task RefreshRefunds(string reference, CancellationToken ct);
    Task<IReadOnlyList<ReconciliationItemDto>> Reconciliation(CancellationToken ct);
    Task Resolve(Guid transactionId, string note, CancellationToken ct);
}

public interface IReceiptService
{
    Task<PaymentEvidenceDto> Submit(Guid attemptId, byte[] image, CancellationToken ct);
    Task<Page<PaymentReviewDto>> Reviews(bool pending, int page, int pageSize, CancellationToken ct);
    Task<PaymentReviewDto?> Review(Guid reviewId, CancellationToken ct);
    Task<PaymentReviewDto> Decide(Guid reviewId, ReviewPaymentRequest request, CancellationToken ct);
    Task<ReceiptAccessDto> Access(Guid evidenceId, CancellationToken ct);
    Task Delete(Guid evidenceId, CancellationToken ct);
}

public sealed record GatewayCheckout(string Url);
public sealed record GatewayCharge(string Id, string Status, string Reference, long AmountMinor, string Currency, string Environment);
public sealed record GatewayRefund(string Id, string Status);

/// <summary>The online payment provider. Failures throw GatewayException so callers never mistake silence for an answer.</summary>
public interface IPaymentGateway
{
    bool IsConfigured { get; }
    bool IsAuthentic(byte[] body, string? signature, string? timestampedSignature, DateTimeOffset now);
    Task<GatewayCheckout> Start(string reference, string email, long amountMinor, string currency, CancellationToken ct);
    Task<GatewayCharge?> FindCharge(string reference, CancellationToken ct);
    Task<GatewayRefund> StartRefund(string chargeReference, string refundReference, long amountMinor, CancellationToken ct);
    Task<GatewayRefund?> FindRefund(string refundReference, CancellationToken ct);
}
public sealed class GatewayException(string message) : Exception(message);
