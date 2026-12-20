import { Fulfillment, OrderStatus } from '../../shared/models/models';
/** The next kitchen step, matching the API's rules: pickup orders never go out for delivery, delivery orders always do. */
export function nextStep(order: { status: OrderStatus; fulfillment: Fulfillment }): { to: OrderStatus; text: string } | null {
  switch (order.status) {
    case 'Paid': return { to: 'Accepted', text: 'Accept order' };
    case 'Accepted': return { to: 'Preparing', text: 'Start preparing' };
    case 'Preparing': return { to: 'Ready', text: 'Mark ready' };
    case 'Ready': return order.fulfillment === 'Delivery' ? { to: 'OutForDelivery', text: 'Send out for delivery' } : { to: 'Completed', text: 'Mark collected' };
    case 'OutForDelivery': return { to: 'Completed', text: 'Mark delivered' };
    default: return null;
  }
}
export const cancellable = (status: OrderStatus) => !['Completed', 'Cancelled', 'Expired', 'Refunded'].includes(status);
