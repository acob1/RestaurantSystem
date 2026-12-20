// Mirrors the API contracts. Money is always integer pesewas.
export type Role = 'Owner' | 'Manager' | 'Finance' | 'Kitchen' | 'Support';
export const ROLES: Role[] = ['Owner', 'Manager', 'Finance', 'Kitchen', 'Support'];
export interface Page<T> { items: T[]; pageNumber: number; pageSize: number; total: number; }
export interface Staff { id: string; email: string; displayName: string; roles: Role[]; active: boolean; lastLoginAt: string | null; }
export interface Session { token: string; expiresAt: string; staff: Staff; }
export interface AuditEntry { id: string; occurredAt: string; actorType: string; actorName: string; action: string; resourceType: string; resourceId: string; detail: string | null; }

export interface RestaurantProfile { id: string; name: string; currency: string; timeZone: string; }
export interface Category { id: string; name: string; sortOrder: number; }
export interface MenuOption { id: string; name: string; priceMinor: number; available: boolean; }
export interface MenuItem {
  id: string; categoryId: string; name: string; description: string; priceMinor: number; available: boolean; allergens: string | null;
  preparationMinutes: number | null; imageUrl: string | null; variants: MenuOption[]; addons: MenuOption[]; stockQuantity: number | null;
}
export interface SaveOption { id: string | null; name: string; priceMinor: number; available: boolean; }
export interface SaveMenuItem {
  categoryId: string; name: string; description: string | null; priceMinor: number; available: boolean; allergens: string | null;
  preparationMinutes: number | null; stockQuantity: number | null; variants: SaveOption[]; addons: SaveOption[];
}
export interface SavePromotion { name: string; percentOff: number; minimumSubtotalMinor: number; startsAt: string; endsAt: string; active: boolean; }
export interface Promotion extends SavePromotion { id: string; }

export type OrderStatus = 'Draft' | 'AwaitingConfirmation' | 'AwaitingPayment' | 'PaymentUnderReview' | 'Paid' | 'Accepted' | 'Preparing' | 'Ready'
  | 'OutForDelivery' | 'Completed' | 'Cancelled' | 'Expired' | 'Refunded';
export type Fulfillment = 'Pickup' | 'Delivery';
export interface OrderSummary { id: string; orderNumber: string; status: OrderStatus; totalMinor: number; createdAt: string; itemCount: number; fulfillment: Fulfillment; customer: string; }
export interface OrderItem { id: string; menuItemId: string; name: string; unitPriceMinor: number; quantity: number; instructions: string | null; lineTotalMinor: number; options: string | null; }
export interface Order {
  id: string; customerId: string; orderNumber: string; status: OrderStatus; fulfillment: Fulfillment; deliveryAddress: string | null; deliveryLandmark: string | null;
  subtotalMinor: number; deliveryFeeMinor: number; discountMinor: number; totalMinor: number; items: OrderItem[]; createdAt: string;
  paymentDueAt: string | null; paidAt: string | null; completedAt: string | null; notes: string | null; promotionName: string | null;
}
export interface OrderChange { from: OrderStatus; to: OrderStatus; reason: string | null; changedBy: string | null; changedAt: string; }

export interface Payment {
  id: string; orderId: string; reference: string; method: string; status: string; amountMinor: number; currency: string; checkoutUrl: string | null;
  createdAt: string; expiresAt: string | null; verifiedAt: string | null;
}
export interface Transaction {
  id: string; kind: string; state: string; provider: string; externalId: string; amountMinor: number; currency: string; environment: string;
  detail: string | null; recordedBy: string; createdAt: string; resolvedBy: string | null; resolution: string | null;
}
export interface Receipt { id: string; uploadedAt: string; format: string; bytes: number; duplicateImage: boolean; deleted: boolean; candidateReference: string | null; candidateAmountMinor: number | null; }
export interface Review {
  id: string; paymentAttemptId: string; paymentReference: string; orderId: string; orderNumber: string; orderStatus: OrderStatus; customer: string; amountMinor: number;
  currency: string; paymentMethod: string; paymentStatus: string; approved: boolean | null; reviewedBy: string | null; notes: string | null; createdAt: string;
  reviewedAt: string | null; receipts: Receipt[];
}
export interface Decision { approved: boolean; notes: string | null; transactionReference: string | null; receivedAmountMinor: number | null; simulated: boolean; }
export interface RefundRequest { reason: string; transactionReference: string | null; simulated: boolean; }
export interface ReconciliationItem {
  kind: 'Mismatch' | 'RefundDue' | 'RefundProblem'; paymentAttemptId: string; transactionId: string | null; paymentReference: string; orderNumber: string;
  orderStatus: OrderStatus; method: string; amountMinor: number; detail: string; since: string;
}

export interface Customer { id: string; whatsAppId: string; name: string | null; phone: string | null; createdAt: string; lastActiveAt: string | null; }
export interface Conversation { id: string; customerId: string; state: 'Active' | 'Idle' | 'HandedOff' | 'Closed'; activeOrderId: string | null; startedAt: string; lastMessageAt: string; }
export interface Message { id: string; direction: 'Inbound' | 'Outbound'; content: string; intent: string | null; timestamp: string; }
export interface Handoff { sessionId: string; customerId: string; customer: string; reason: string; lastMessageAt: string; lastMessage: string | null; }

export interface DayHours { day: string; opens: string; closes: string; closed: boolean; }
export interface PaymentDetails { bankName: string; bankAccountNumber: string; bankAccountName: string; moMoNumber: string; moMoName: string; }
export interface SaveSettings {
  restaurantName: string; deliveryFeeMinor: number; deliveryEnabled: boolean; orderingPaused: boolean; pickupAddress: string; paymentWindowMinutes: number; openingHours: DayHours[];
}
export interface Settings extends SaveSettings { paymentDetails: PaymentDetails; openNow: boolean; }

export interface Overview {
  ordersToday: number; awaitingPayment: number; paymentsUnderReview: number; inKitchen: number; completedToday: number; handoffsWaiting: number; needsAttention: number;
  revenueTodayMinor: number | null; recent: { orderId: string; orderNumber: string; from: OrderStatus; to: OrderStatus; changedBy: string | null; at: string }[];
}
export interface ReportDay { day: string; orders: number; completed: number; cancelled: number; paymentsVerified: number; paymentsFailed: number; revenueMinor: number; refundedMinor: number; }
export interface Report { from: string; to: string; testPayments: boolean; days: ReportDay[]; topItems: { name: string; quantity: number; totalMinor: number }[]; pendingReconciliation: number; summary: string; }
export interface EventIssue { id: string; source: string; type: string; state: string; attempts: number; error: string | null; createdAt: string; }
