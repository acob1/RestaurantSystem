namespace Restaurant.Domain;

public enum PaymentMethod { Paystack, MoMo, BankTransfer }
public enum PaymentStatus { Pending, Processing, Verified, Failed, Cancelled, Refunded }

public sealed class PaymentAttempt
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrderId { get; private set; }
    public string Reference { get; private set; } = "";
    public PaymentMethod Method { get; private set; }
    public PaymentStatus Status { get; private set; } = PaymentStatus.Pending;
    public long AmountMinor { get; private set; }
    public string Currency { get; private set; } = "GHS";
    public string? ExternalReference { get; private set; }
    public string? CheckoutUrl { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAt { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }
    public string? FailureReason { get; private set; }
    private PaymentAttempt() { }
    public PaymentAttempt(Guid orderId, string reference, PaymentMethod method, long amountMinor, TimeSpan? expiry = null)
    {
        if (orderId == Guid.Empty) throw new ArgumentException("Order is required.");
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 100) throw new ArgumentException("Reference invalid.");
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor));
        OrderId = orderId; Reference = reference; Method = method; AmountMinor = amountMinor;
        if (expiry.HasValue) ExpiresAt = DateTimeOffset.UtcNow.Add(expiry.Value);
    }
    public void SetCheckoutUrl(string url, string? externalRef = null)
    {
        CheckoutUrl = url; ExternalReference = externalRef; Status = PaymentStatus.Processing; UpdatedAt = DateTimeOffset.UtcNow;
    }
    public void MarkVerified(string externalRef)
    {
        ExternalReference = externalRef; Status = PaymentStatus.Verified; VerifiedAt = DateTimeOffset.UtcNow; UpdatedAt = DateTimeOffset.UtcNow;
    }
    public void MarkFailed(string reason)
    {
        FailureReason = reason; Status = PaymentStatus.Failed; UpdatedAt = DateTimeOffset.UtcNow;
    }
    public void MarkCancelled() { Status = PaymentStatus.Cancelled; UpdatedAt = DateTimeOffset.UtcNow; }
}

public sealed class PaymentEvidence
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PaymentAttemptId { get; private set; }
    public string CloudinaryPublicId { get; private set; } = "";
    public string CloudinaryAssetId { get; private set; } = "";
    public string CloudinaryUrl { get; private set; } = "";
    public string FileHash { get; private set; } = "";
    public string? OcrText { get; private set; }
    public string? OcrTransactionRef { get; private set; }
    public long? OcrAmountMinor { get; private set; }
    public DateTimeOffset UploadedAt { get; private set; } = DateTimeOffset.UtcNow;
    private PaymentEvidence() { }
    public PaymentEvidence(Guid paymentAttemptId, string publicId, string assetId, string url, string hash)
    {
        PaymentAttemptId = paymentAttemptId;
        CloudinaryPublicId = publicId;
        CloudinaryAssetId = assetId;
        CloudinaryUrl = url;
        FileHash = hash;
    }
    public void SetOcrResults(string? text, string? transactionRef, long? amount)
    {
        OcrText = text; OcrTransactionRef = transactionRef; OcrAmountMinor = amount;
    }
}

public sealed class PaymentReview
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PaymentAttemptId { get; private set; }
    public Guid? EvidenceId { get; private set; }
    public string? ReviewedBy { get; private set; }
    public bool? Approved { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; private set; }
    private PaymentReview() { }
    public PaymentReview(Guid paymentAttemptId, Guid? evidenceId = null)
    {
        PaymentAttemptId = paymentAttemptId; EvidenceId = evidenceId;
    }
    public void Approve(string reviewedBy, string? notes = null)
    {
        ReviewedBy = reviewedBy; Approved = true; Notes = notes; ReviewedAt = DateTimeOffset.UtcNow;
    }
    public void Reject(string reviewedBy, string? notes = null)
    {
        ReviewedBy = reviewedBy; Approved = false; Notes = notes; ReviewedAt = DateTimeOffset.UtcNow;
    }
}
