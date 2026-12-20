using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

/// <summary>
/// Turns an AI-suggested intent into one allowlisted action for the customer who wrote the message.
/// Nothing here can verify a payment, change a price or touch another customer.
/// </summary>
public sealed partial class AssistantService(BusinessDbContext db, ICustomerService customers, IConversationService conversations, ICartService carts,
    IOrderService orders, IPaymentService payments, ISettingsService settings, ILogger<AssistantService> logger) : IAssistantService
{
    private const string Closing = "You can ask for the menu, add dishes, check your cart, or ask for a person at any time.";
    private static readonly OrderStatus[] Unpaid = [OrderStatus.AwaitingConfirmation, OrderStatus.AwaitingPayment];

    public async Task<AssistantContext> Context(AssistantContextRequest request, CancellationToken ct)
    {
        if (request.MessageId.Length > 190 || request.Text.Length > 1000) throw new BusinessRuleException("The message is too long.");
        var customer = await customers.GetOrCreate(request.WhatsAppId, ct);
        var session = await conversations.GetOrCreateSession(customer.Id, ct);

        db.ConversationMessages.Add(new ConversationMessage(session.Id, MessageDirection.Inbound, request.Text, externalId: request.MessageId));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The same WhatsApp message again: repeat the stored answer instead of acting twice.
            db.ChangeTracker.Clear();
            if (!await db.ConversationMessages.AnyAsync(x => x.ExternalMessageId == request.MessageId && x.SessionId == session.Id, ct))
                throw new ConflictException("That message belongs to another conversation.");
            if (await StoredReply(request.MessageId, ct) is { } stored) return new(session.Id, false, stored, [], "", []);
        }
        if (session.State == nameof(ConversationState.HandedOff)) return new(session.Id, true, null, [], "", []);

        var photo = await db.MetaWebhookEvents.AsNoTracking().Where(x => x.MessageId == request.MessageId && x.MediaId != null).Select(x => new { x.MediaOutcome }).SingleOrDefaultAsync(ct);
        if (photo is not null)
        {
            var answer = photo.MediaOutcome switch
            {
                ReceiptInbox.Received => "Thank you. We have your receipt and a member of staff will check it. We will message you when your payment is confirmed.",
                ReceiptInbox.AlreadyReceived => "We already have this receipt and staff are checking it.",
                ReceiptInbox.NoPendingPayment => "Thank you for the photo. You have no Mobile Money or bank payment waiting for a receipt right now.",
                ReceiptInbox.Rejected => "We could not use that photo. Please send a clear JPEG or PNG screenshot of your receipt, up to 5 MB.",
                _ => "We could not open that photo. Please send it again, or ask for a person."
            };
            await SaveReply(session.Id, request.MessageId, answer, "payment_receipt", ct);
            return new(session.Id, false, answer, [], "", []);
        }

        var history = await db.ConversationMessages.AsNoTracking().Where(x => x.SessionId == session.Id && x.ExternalMessageId != request.MessageId)
            .OrderByDescending(x => x.Timestamp).Take(8).ToListAsync(ct);
        var menu = await Menu(ct);
        return new(session.Id, false, null,
            history.AsEnumerable().Reverse().Select(x => new AssistantLine(x.Direction == MessageDirection.Inbound ? "user" : "assistant", x.Content.Length <= 300 ? x.Content : x.Content[..300])).ToList(),
            await Situation(customer.Id, ct), menu.Where(CanOrder).Select(Describe).ToList());
    }

    public async Task<AssistantReply> Turn(AssistantTurnRequest request, CancellationToken ct)
    {
        var intent = (request.Intent ?? "").Trim().ToLowerInvariant();
        var session = await db.ConversationSessions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.SessionId, ct) ?? throw new NotFoundException("Conversation not found.");
        if (session.State == ConversationState.HandedOff) return new(true, intent, null);

        // Claiming the stored message first means a lost answer can never make the same action run twice.
        var label = intent.Length is > 0 and <= 50 ? intent : "fallback";
        if (await db.ConversationMessages.Where(x => x.SessionId == session.Id && x.ExternalMessageId == request.MessageId && x.Direction == MessageDirection.Inbound && x.Intent == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Intent, label), ct) != 1)
        {
            if (!await db.ConversationMessages.AnyAsync(x => x.SessionId == session.Id && x.ExternalMessageId == request.MessageId, ct)) throw new NotFoundException("Message not found.");
            return new(false, label, await StoredReply(request.MessageId, ct) ?? "Sorry, I lost track of that message. Please check your cart or order before trying again.");
        }

        string reply;
        try { reply = await Act(intent, session, request, ct); }
        catch (Exception ex) when (ex is BusinessRuleException or NotFoundException or ConflictException) { reply = ex.Message; }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError("Assistant action {Intent} failed ({Type}).", label, ex.GetType().Name);
            reply = "Sorry, something went wrong on our side. Please try again or ask for a person.";
        }
        db.ChangeTracker.Clear(); // Never save leftovers of a refused action with the reply.
        await SaveReply(session.Id, request.MessageId, reply, label, ct);
        return new(false, label, reply);
    }

    /// <summary>The complete list of things the assistant can do.</summary>
    private Task<string> Act(string intent, ConversationSession s, AssistantTurnRequest r, CancellationToken ct) => intent switch
    {
        "greeting" => Greeting(r.Reply, ct),
        "menu" => MenuText(ct),
        "order" => Order(s.CustomerId, r.Items ?? [], ct),
        "cart_remove" => ChangeCart(s.CustomerId, r.Items ?? [], remove: true, ct),
        "cart_update" => ChangeCart(s.CustomerId, r.Items ?? [], remove: false, ct),
        "cart_view" => CartText(s.CustomerId, "Your cart", ct),
        "cart_clear" => ClearCart(s.CustomerId, ct),
        "checkout" => AskFulfillment(s.CustomerId, ct),
        "confirm_pickup" => Checkout(s, new CheckoutRequest("Pickup", null, null, null), ct),
        "confirm_delivery" => string.IsNullOrWhiteSpace(r.Address) ? Task.FromResult("Please send your delivery address and a nearby landmark.")
            : Checkout(s, new CheckoutRequest("Delivery", r.Address, r.Landmark, null), ct),
        "payment_method" => StartPayment(s.CustomerId, r.PaymentMethod, ct),
        "payment_sent" => PaymentText(s.CustomerId, ct),
        "order_status" => StatusText(s.CustomerId, ct),
        "hours" => Hours(ct),
        "delivery_info" => Delivery(ct),
        "cancel_order" => Cancel(s, ct),
        "handoff" => HandOff(s.Id, "The customer asked for a person.", ct),
        _ => Task.FromResult(SmallTalk(r.Reply) ?? "Sorry, I did not understand that. " + Closing)
    };

    private async Task<string> Greeting(string? suggestion, CancellationToken ct)
    {
        var info = await settings.Get(ct);
        var hello = SmallTalk(suggestion) ?? $"Akwaaba! Welcome to {info.RestaurantName}.";
        return info.OrderingPaused || !info.OpenNow ? $"{hello} We are not taking orders right now. Ask for our hours to see when we open." : $"{hello} {Closing}";
    }

    private async Task<string> MenuText(CancellationToken ct)
    {
        var menu = (await Menu(ct)).Where(CanOrder).ToList();
        if (menu.Count == 0) return "Nothing on the menu is available right now. Please try again later.";
        var categories = await db.MenuCategories.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync(ct);
        var text = new StringBuilder("Our menu:");
        foreach (var category in categories)
        {
            var dishes = menu.Where(x => x.CategoryId == category.Id).ToList();
            if (dishes.Count == 0) continue;
            text.Append($"\n\n*{category.Name}*");
            foreach (var dish in dishes)
            {
                var line = "\n• " + Describe(dish);
                if (text.Length + line.Length > 3400) return text.Append("\n\nAsk me about a dish to hear more.").ToString();
                text.Append(line);
            }
        }
        return text.Append("\n\nTell me what you would like and how many.").ToString();
    }

    private async Task<string> Order(Guid customerId, AssistantItem[] items, CancellationToken ct)
    {
        if (items.Length == 0) return "Which dish would you like, and how many?";
        var menu = await Menu(ct);
        var problems = new List<string>();
        foreach (var wanted in items.Take(10))
        {
            try
            {
                var dish = Match(wanted.Name, menu, x => x.Name, "dish");
                var size = string.IsNullOrWhiteSpace(wanted.Size) ? null : Match(wanted.Size, dish.Variants, x => x.Name, $"size of {dish.Name}");
                var extras = (wanted.Extras ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Take(10).Select(x => Match(x, dish.Addons, a => a.Name, $"extra for {dish.Name}").Id).ToArray();
                await carts.AddItem(customerId, new AddToCartRequest(dish.Id, wanted.Quantity ?? 1, wanted.Instructions, size?.Id, extras), ct);
            }
            catch (Exception ex) when (ex is BusinessRuleException or ArgumentException) { problems.Add(Plain(ex)); db.ChangeTracker.Clear(); }
        }
        var cart = await CartText(customerId, problems.Count == items.Length ? "Your cart" : "Added. Your cart", ct);
        return problems.Count == 0 ? cart : string.Join("\n", problems.Distinct()) + "\n\n" + cart;
    }

    private async Task<string> ChangeCart(Guid customerId, AssistantItem[] items, bool remove, CancellationToken ct)
    {
        var cart = await carts.GetCartByCustomerId(customerId, ct);
        if (cart is null || cart.Items.Count == 0) return "Your cart is empty.";
        if (items.Length == 0) return remove ? "Which dish should I remove?" : "Which dish should I change, and to how many?";
        var problems = new List<string>();
        foreach (var wanted in items.Take(10))
            try
            {
                var line = Match(wanted.Name, cart.Items, x => x.Options is null ? x.Name : $"{x.Name} {x.Options}", "dish in your cart");
                if (remove || wanted.Quantity == 0) await carts.RemoveItem(customerId, line.Id, ct);
                else if (wanted.Quantity is null) problems.Add($"How many {line.Name} would you like?");
                else await carts.UpdateItemQuantity(customerId, line.Id, wanted.Quantity.Value, ct);
            }
            catch (Exception ex) when (ex is BusinessRuleException or ArgumentException) { problems.Add(Plain(ex)); db.ChangeTracker.Clear(); }
        return string.Join("\n\n", problems.Distinct().Append(await CartText(customerId, "Your cart", ct)));
    }

    private async Task<string> ClearCart(Guid customerId, CancellationToken ct) { await carts.ClearCart(customerId, ct); return "Your cart is now empty."; }

    private async Task<string> CartText(Guid customerId, string title, CancellationToken ct)
    {
        var cart = await carts.GetCartByCustomerId(customerId, ct);
        return cart is null || cart.Items.Count == 0 ? "Your cart is empty. Ask for the menu to see our dishes."
            : $"{title}:\n{Lines(cart.Items.Select(x => (x.Quantity, x.Name, x.Options, x.Instructions, x.LineTotalMinor)))}\nSubtotal: {Money(cart.SubtotalMinor)}\n\nSay checkout when you are ready.";
    }

    private async Task<string> AskFulfillment(Guid customerId, CancellationToken ct)
    {
        var cart = await carts.GetCartByCustomerId(customerId, ct);
        if (cart is null || cart.Items.Count == 0)
            return await LatestOrder(customerId, Unpaid, ct) is { } open ? $"{Summary(open)}\n\n{PaymentChoices}" : "Your cart is empty. Ask for the menu to see our dishes.";
        var info = await settings.Get(ct);
        return $"Subtotal: {Money(cart.SubtotalMinor)}.\n" + (info.DeliveryEnabled
            ? $"Would you like pickup at {info.PickupAddress}, or delivery for {Money(info.DeliveryFeeMinor)}? For delivery, send your address and a landmark."
            : $"Delivery is not available right now. Shall I prepare this for pickup at {info.PickupAddress}?");
    }

    private const string PaymentChoices = "To confirm, choose how to pay: Paystack (card or Mobile Money online), Mobile Money transfer, or bank transfer. To stop, say cancel my order.";

    private async Task<string> Checkout(ConversationSession session, CheckoutRequest request, CancellationToken ct)
    {
        var order = await orders.Checkout(session.CustomerId, request, ct);
        await db.ConversationSessions.Where(x => x.Id == session.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.ActiveOrderId, order.Id), ct);
        return $"{Summary(order)}\n\n{PaymentChoices}";
    }

    private async Task<string> StartPayment(Guid customerId, string? method, CancellationToken ct)
    {
        if (await LatestOrder(customerId, Unpaid, ct) is not { } order) return "You have no order waiting for payment. Say checkout when your cart is ready.";
        var words = Normalize(method);
        var choice = words.Contains("paystack") || words.Contains("card") || words.Contains("online") ? nameof(PaymentMethod.Paystack)
            : words.Contains("bank") ? nameof(PaymentMethod.BankTransfer) : words.Contains("momo") || words.Contains("mobile") || words.Contains("telecel") || words.Contains("mtn") || words.Contains("airteltigo") ? nameof(PaymentMethod.MoMo) : null;
        if (choice is null) return PaymentChoices;
        var started = await payments.Initialize(new(order.Id, choice), ct);
        if (started.CheckoutUrl is not null) return $"TEST PAYMENT. Pay {Money(order.TotalMinor)} for {order.OrderNumber} here:\n{started.CheckoutUrl}\n\nWe will message you once Paystack confirms it.";
        var to = await settings.PaymentDetails(ct);
        var (label, number, name) = choice == nameof(PaymentMethod.MoMo) ? ("Mobile Money", to.MoMoNumber, to.MoMoName) : (to.BankName, to.BankAccountNumber, to.BankAccountName);
        return number.Length == 0 ? "Transfer details are not set up yet. Please choose Paystack or ask for a person."
            : $"TEST ONLY: please do not send real money.\n{label}: {number}\nName: {name}\nAmount: {Money(order.TotalMinor)}\nReference: {order.OrderNumber}\n\nThen send a screenshot of the receipt here. Staff confirm every transfer before cooking starts.";
    }

    private async Task<string> PaymentText(Guid customerId, CancellationToken ct)
    {
        if (await LatestOrder(customerId, null, ct) is not { } order) return "You have no orders yet.";
        return order.Status switch
        {
            nameof(OrderStatus.AwaitingConfirmation) => $"{order.OrderNumber} has no payment yet. {PaymentChoices}",
            nameof(OrderStatus.AwaitingPayment) => await CheckOnline(order, ct),
            nameof(OrderStatus.PaymentUnderReview) => $"We have your receipt for {order.OrderNumber}. Staff are checking it and we will message you.",
            _ => StatusOf(order)
        };
    }

    private async Task<string> CheckOnline(OrderDto order, CancellationToken ct)
    {
        var open = (await payments.GetByOrder(order.Id, ct)).FirstOrDefault(x => x.Method == nameof(PaymentMethod.Paystack) && x.Status == nameof(PaymentStatus.Processing));
        if (open is null) return $"We have not received a payment for {order.OrderNumber} yet. If you made a transfer, please send a screenshot of the receipt here.";
        try { await payments.Verify(open.Reference, ct); }
        catch (GatewayException) { return "We cannot reach Paystack right now. We will message you as soon as your payment is confirmed."; }
        var now = (await orders.GetById(order.Id, ct))!;
        return now.Status == nameof(OrderStatus.AwaitingPayment) ? $"Paystack has not confirmed a payment for {order.OrderNumber} yet. We will message you when it does." : StatusOf(now);
    }

    private async Task<string> StatusText(Guid customerId, CancellationToken ct) =>
        await LatestOrder(customerId, null, ct) is { } order ? StatusOf(order) : "You have no orders yet. Ask for the menu to get started.";

    private static string StatusOf(OrderDto order) => $"{order.OrderNumber}: " + order.Status switch
    {
        nameof(OrderStatus.AwaitingConfirmation) or nameof(OrderStatus.AwaitingPayment) => "waiting for your payment.",
        nameof(OrderStatus.PaymentUnderReview) => "staff are checking your payment.",
        nameof(OrderStatus.Paid) => "paid. The kitchen will start soon.",
        nameof(OrderStatus.Accepted) => "accepted by the kitchen.",
        nameof(OrderStatus.Preparing) => "being prepared.",
        nameof(OrderStatus.Ready) => order.Fulfillment == nameof(FulfillmentType.Pickup) ? "ready for you to collect." : "ready and waiting for the rider.",
        nameof(OrderStatus.OutForDelivery) => "on its way to you.",
        nameof(OrderStatus.Completed) => "completed. Thank you!",
        nameof(OrderStatus.Cancelled) => "cancelled.",
        nameof(OrderStatus.Expired) => "expired because it was not paid in time.",
        nameof(OrderStatus.Refunded) => "refunded.",
        _ => order.Status + "."
    };

    private async Task<string> Hours(CancellationToken ct)
    {
        var info = await settings.Get(ct);
        return (info.OrderingPaused ? "Ordering is paused right now." : info.OpenNow ? "We are open now." : "We are closed right now.") + "\n" +
            string.Join("\n", info.OpeningHours.Select(x => $"{x.Day}: {(x.Closed ? "closed" : x.Opens == x.Closes ? "open all day" : $"{x.Opens}–{x.Closes}")}"));
    }

    private async Task<string> Delivery(CancellationToken ct)
    {
        var info = await settings.Get(ct);
        return info.DeliveryEnabled ? $"Yes, we deliver for {Money(info.DeliveryFeeMinor)}. Staff will contact you if your address is too far. You can also collect at {info.PickupAddress}."
            : $"We are not delivering right now. You can collect at {info.PickupAddress}.";
    }

    private async Task<string> Cancel(ConversationSession session, CancellationToken ct)
    {
        if (await LatestOrder(session.CustomerId, null, ct) is not { } order) return "You have no order to cancel.";
        if (Unpaid.Any(x => x.ToString() == order.Status)) { await orders.Cancel(order.Id, "Cancelled by the customer in chat", ct); return $"{order.OrderNumber} is cancelled."; }
        return order.Status is nameof(OrderStatus.Cancelled) or nameof(OrderStatus.Expired) or nameof(OrderStatus.Refunded) or nameof(OrderStatus.Completed)
            ? StatusOf(order) : await HandOff(session.Id, $"Wants to cancel {order.OrderNumber}, which is {order.Status}.", ct);
    }

    private async Task<string> HandOff(Guid sessionId, string reason, CancellationToken ct)
    {
        await conversations.HandOff(sessionId, reason, ct);
        return "I have asked a member of staff to help. They will reply here.";
    }

    // ---- Helpers ----
    private async Task<OrderDto?> LatestOrder(Guid customerId, OrderStatus[]? statuses, CancellationToken ct)
    {
        var id = await db.Orders.AsNoTracking().Where(x => x.CustomerId == customerId && (statuses == null || statuses.Contains(x.Status)))
            .OrderByDescending(x => x.CreatedAt).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        return id is null ? null : await orders.GetById(id.Value, ct);
    }

    private async Task<string> Situation(Guid customerId, CancellationToken ct)
    {
        var cart = await carts.GetCartByCustomerId(customerId, ct);
        var order = await LatestOrder(customerId, null, ct);
        return $"Cart: {(cart is null || cart.Items.Count == 0 ? "empty" : string.Join("; ", cart.Items.Select(x => $"{x.Quantity} x {x.Name}{(x.Options is null ? "" : $" ({x.Options})")}")))}. " +
            $"Latest order: {(order is null ? "none" : $"{order.OrderNumber}, {order.Status}, {order.Fulfillment}")}.";
    }

    private Task<List<MenuItem>> Menu(CancellationToken ct) => db.MenuItems.AsNoTracking().Include(x => x.Variants).Include(x => x.Addons)
        .Where(x => !x.Archived).OrderBy(x => x.Name).Take(200).ToListAsync(ct);
    private static bool CanOrder(MenuItem x) => x.Available && x.StockQuantity != 0;
    private static string Describe(MenuItem x)
    {
        var sizes = x.Variants.Where(v => v.Available).OrderBy(v => v.PriceMinor).ToList();
        var extras = x.Addons.Where(a => a.Available).OrderBy(a => a.Name).ToList();
        return x.Name + " — " + (sizes.Count == 0 ? Money(x.PriceMinor) : string.Join(", ", sizes.Select(v => $"{v.Name} {Money(v.PriceMinor)}"))) +
            (extras.Count == 0 ? "" : $" (extras: {string.Join(", ", extras.Select(a => $"{a.Name} {Money(a.PriceMinor)}"))})");
    }
    private static string Summary(OrderDto x) => $"Order {x.OrderNumber} ({x.Fulfillment.ToLowerInvariant()}):\n{Lines(x.Items.Select(i => (i.Quantity, i.Name, i.Options, i.Instructions, i.LineTotalMinor)))}" +
        (x.DeliveryFeeMinor > 0 ? $"\nDelivery: {Money(x.DeliveryFeeMinor)}" : "") + (x.DiscountMinor > 0 ? $"\n{x.PromotionName}: -{Money(x.DiscountMinor)}" : "") + $"\nTotal: {Money(x.TotalMinor)}";
    private static string Lines(IEnumerable<(int Quantity, string Name, string? Options, string? Instructions, long Total)> lines)
    {
        var all = lines.ToList();
        return string.Join("\n", all.Take(20).Select(x => $"{x.Quantity} × {x.Name}{(x.Options is null ? "" : $" ({x.Options})")} — {Money(x.Total)}")) + (all.Count > 20 ? $"\n…and {all.Count - 20} more" : "");
    }
    private static string Money(long minor) => "GHS " + (minor / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    private static string Plain(Exception ex) => ex is ArgumentException ? ex.Message.Split(" (Parameter", 2)[0] : ex.Message;

    /// <summary>The AI may be friendly in its own words, but never state numbers, prices, links or promises we did not check.</summary>
    private static string? SmallTalk(string? text) =>
        text?.Trim() is { Length: > 0 and <= 300 } value && !Unchecked().IsMatch(value) ? value : null;
    [GeneratedRegex(@"\d|://|www\.|\bGHS\b|cedi|₵|\$|\bfree\b|discount|refund|\bpaid\b|payment|confirmed|deliver|ready", RegexOptions.IgnoreCase)]
    private static partial Regex Unchecked();

    private static HashSet<string> Normalize(string? text) => WordPattern().Matches((text ?? "").ToLowerInvariant()).Select(x => x.Value).Where(x => x is not ("with" or "and" or "the" or "a" or "of" or "some"))
        .Select(x => x.Length > 3 && x.EndsWith('s') ? x[..^1] : x).ToHashSet();
    [GeneratedRegex("[a-z0-9]+")]
    private static partial Regex WordPattern();

    /// <summary>Finds exactly one candidate, or explains what is unclear. Guessing between dishes would put the wrong food in the cart.</summary>
    internal static T Match<T>(string? wanted, IReadOnlyCollection<T> candidates, Func<T, string> name, string kind)
    {
        var words = Normalize(wanted);
        var label = wanted?.Trim() is { Length: > 0 } text ? (text.Length <= 60 ? text : text[..60]) : "that";
        if (words.Count == 0) throw new BusinessRuleException($"Which {kind} would you like?");
        var scored = candidates.Select(x => (Item: x, Words: Normalize(name(x)))).ToList();
        var found = scored.Where(x => x.Words.SetEquals(words)).ToList();
        if (found.Count == 0) found = scored.Where(x => words.IsSubsetOf(x.Words)).ToList();
        if (found.Count == 0) found = scored.Where(x => x.Words.Count > 0 && x.Words.IsSubsetOf(words)).ToList();
        return found.Count switch
        {
            1 => found[0].Item,
            0 => throw new BusinessRuleException($"I could not find \"{label}\" as a {kind}."),
            _ => throw new BusinessRuleException($"Which one do you mean: {string.Join(", ", found.Take(6).Select(x => name(x.Item)))}?")
        };
    }

    private static string ReplyKey(string messageId) => "reply:" + messageId;
    private Task<string?> StoredReply(string messageId, CancellationToken ct) =>
        db.ConversationMessages.AsNoTracking().Where(x => x.ExternalMessageId == ReplyKey(messageId)).Select(x => x.Content).SingleOrDefaultAsync(ct);
    private async Task SaveReply(Guid sessionId, string messageId, string reply, string intent, CancellationToken ct)
    {
        db.ConversationMessages.Add(new ConversationMessage(sessionId, MessageDirection.Outbound, reply, intent, ReplyKey(messageId)));
        await db.SaveChangesAsync(ct);
    }
}
