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
    /// <summary>When Paystack was last asked about this payment, which paces the safety-net polling for missed notifications.</summary>
    public DateTimeOffset? CheckedAt { get; private set; }
    private PaymentAttempt() { }
    public PaymentAttempt(Guid orderId, string reference, PaymentMethod method, long amountMinor, TimeSpan? expiry = null)
    {
        if (orderId == Guid.Empty) throw new ArgumentException("Order is required.");
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 100) throw new ArgumentException("Reference invalid.");
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor));
        OrderId = orderId; Reference = reference; Method = method; AmountMinor = amountMinor;
        if (expiry.HasValue) ExpiresAt = DateTimeOffset.UtcNow.Add(expiry.Value);
    }
    public bool IsOpen => Status is PaymentStatus.Pending or PaymentStatus.Processing;
    public void SetCheckoutUrl(string url)
    {
        Require(PaymentStatus.Pending); CheckoutUrl = url; Status = PaymentStatus.Processing; Touch();
    }
    /// <summary>Failed and cancelled attempts can still verify, because a customer may complete a checkout we had given up on.</summary>
    public void MarkVerified(string externalRef)
    {
        Require(PaymentStatus.Pending, PaymentStatus.Processing, PaymentStatus.Failed, PaymentStatus.Cancelled);
        ExternalReference = externalRef; Status = PaymentStatus.Verified; VerifiedAt = DateTimeOffset.UtcNow; FailureReason = null; Touch();
    }
    public void MarkFailed(string reason)
    {
        Require(PaymentStatus.Pending, PaymentStatus.Processing); FailureReason = reason; Status = PaymentStatus.Failed; Touch();
    }
    public void MarkCancelled() { Require(PaymentStatus.Pending, PaymentStatus.Processing); Status = PaymentStatus.Cancelled; Touch(); }
    public void MarkRefunded() { Require(PaymentStatus.Verified); Status = PaymentStatus.Refunded; Touch(); }
    private void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
    private void Require(params PaymentStatus[] allowed)
    {
        if (!allowed.Contains(Status)) throw new BusinessRuleException($"A {Status} payment cannot be changed this way.");
    }
}

public enum TransactionKind { Charge, Refund }
/// <summary>
/// Pending and Failed apply to refunds. Mismatch is money a provider reported that does not fit the payment, and always needs a person.
/// </summary>
public enum TransactionState { Pending, Applied, Failed, Mismatch }

/// <summary>An append-mostly ledger of money movements reported by a provider or confirmed by staff.</summary>
public sealed class PaymentTransaction
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PaymentAttemptId { get; private set; }
    public TransactionKind Kind { get; private set; }
    public TransactionState State { get; private set; }
    public string Provider { get; private set; } = "";
    /// <summary>Unique per provider and kind, so one real transfer can never settle two payments.</summary>
    public string ExternalId { get; private set; } = "";
    public string? ProviderId { get; private set; }
    public long AmountMinor { get; private set; }
    public string Currency { get; private set; } = "GHS";
    public string Environment { get; private set; } = "test";
    public string? Detail { get; private set; }
    public string RecordedBy { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public string? ResolvedBy { get; private set; }
    public string? Resolution { get; private set; }
    private PaymentTransaction() { }
    public PaymentTransaction(Guid attemptId, TransactionKind kind, TransactionState state, string provider, string externalId, long amountMinor,
        string currency, string environment, string recordedBy, string? detail = null)
    {
        PaymentAttemptId = attemptId; Kind = kind; State = state; Provider = provider; ExternalId = externalId; AmountMinor = amountMinor;
        Currency = currency; Environment = environment; RecordedBy = recordedBy; Detail = detail;
    }
    public void Accepted(string providerId) { ProviderId = providerId; UpdatedAt = DateTimeOffset.UtcNow; }
    public void Finish(TransactionState state, string? detail)
    {
        if (State == TransactionState.Applied) throw new BusinessRuleException("This transaction is already settled.");
        State = state; Detail = detail; UpdatedAt = DateTimeOffset.UtcNow;
    }
    public void Resolve(string by, string note)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Length > 500) throw new BusinessRuleException("Explain how this was resolved in 1–500 characters.");
        if (ResolvedBy is not null) throw new ConflictException("This was already resolved.");
        ResolvedBy = by; Resolution = note.Trim(); UpdatedAt = DateTimeOffset.UtcNow;
    }
}

/// <summary>A verified notification waiting to be acted on. Only routing details are kept, never the provider's customer data.</summary>
public sealed class WebhookEvent
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Source { get; private set; } = "";
    public string EventKey { get; private set; } = "";
    public string Type { get; private set; } = "";
    public string Reference { get; private set; } = "";
    public string State { get; private set; } = "Pending";
    public int Attempts { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset NextAttemptAt { get; private set; } = DateTimeOffset.UtcNow;
    public string? LastError { get; private set; }
    private WebhookEvent() { }
    public WebhookEvent(string source, string eventKey, string type, string reference) { Source = source; EventKey = eventKey; Type = type; Reference = reference; }
}

public sealed class PaymentEvidence
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid PaymentAttemptId { get; private set; }
    public Guid MediaAssetId { get; private set; }
    public string? OcrText { get; private set; }
    public string? OcrTransactionRef { get; private set; }
    public long? OcrAmountMinor { get; private set; }
    public DateTimeOffset UploadedAt { get; private set; } = DateTimeOffset.UtcNow;
    private PaymentEvidence() { }
    public PaymentEvidence(Guid paymentAttemptId, Guid mediaAssetId) { PaymentAttemptId = paymentAttemptId; MediaAssetId = mediaAssetId; }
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
    public void Attach(Guid evidenceId) => EvidenceId = evidenceId;
    public void Approve(string reviewedBy, string? notes = null)
    {
        ReviewedBy = reviewedBy; Approved = true; Notes = notes; ReviewedAt = DateTimeOffset.UtcNow;
    }
    public void Reject(string reviewedBy, string? notes = null)
    {
        ReviewedBy = reviewedBy; Approved = false; Notes = notes; ReviewedAt = DateTimeOffset.UtcNow;
    }
}
